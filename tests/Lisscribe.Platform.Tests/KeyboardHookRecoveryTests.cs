using System.Diagnostics;
using Lisscribe.Core.Hotkey;
using Lisscribe.Platform.Native;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Lisscribe.Platform.Tests;

/// <summary>
/// 钩子的自愈：修饰键粘住、会话恢复、静默摘除。系统调用换成 <see cref="FakeHookApi"/>，不装真钩子也不发按键，
/// 故不需要桌面。泵线程、派发线程、自检计时器与判定跑的都是真代码，按键经泵线程送进真回调。
/// </summary>
public sealed class KeyboardHookRecoveryTests : IDisposable
{
    private const ushort VK_OEM_2 = 0xBF;

    private const ushort VK_A = 0x41;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>跑不到自检的间隔，供只看「会话恢复」那条路的测试用。</summary>
    private static readonly TimeSpan Never = TimeSpan.FromHours(1);

    private readonly FakeHookApi _api = new();

    private readonly RecordingLogger<KeyboardHook> _logger = new();

    private readonly List<string> _events = [];

    private KeyboardHook? _hook;

    public void Dispose() => _hook?.Dispose();

    // ---------- 主键到来时自愈 ----------

    [Fact]
    public void AStuckWin_DoesNotKillTheHotkey_AndTheCorrectionIsLogged()
    {
        var hook = StartHook(Never);
        KeyDown(VirtualKey.VK_LWIN);

        // Win 的 KEYUP 丢了：物理上早松开，钩子没看见。
        _api.ReleaseSilently(VirtualKey.VK_LWIN);

        KeyDown(VirtualKey.VK_LMENU);
        KeyDown(VK_OEM_2);

        Assert.True(WaitFor(() => Events().Contains("Pressed")), $"热键没触发，日志 {_logger.Describe()}");
        Assert.True(WaitFor(() => _logger.Describe().Contains("Information:修饰键表与物理状态不符", StringComparison.Ordinal)),
            _logger.Describe());
        Assert.True(hook.IsMainKeyPhysicallyDown);
    }

    [Fact]
    public void ForgetModifiers_ClearsTheTable_EvenIfTheKeyStillReadsAsDown()
    {
        // Win+L 的那一刻 Win 还按着，照物理状态校正会把它留下。
        var hook = StartHook(Never);
        KeyDown(VirtualKey.VK_LMENU);

        hook.ForgetModifiers();
        _api.ReleaseSilently(VirtualKey.VK_LMENU);

        // 表里若还留着 Alt，单按主键就会误触发热键。
        KeyDown(VK_OEM_2);
        Thread.Sleep(100);

        Assert.Empty(Events());
    }

    [Fact]
    public void ResyncModifiers_NeverAddsAKey_SoAltTabCannotArmTheHotkey()
    {
        // Alt+Tab 的前台变化恰在 Alt 松开前后到来：读时还按着，落账时已松开，补上去就永久粘住，单按主键便开始录音。
        var hook = StartHook(Never);
        _api.HoldSilently(VirtualKey.VK_LMENU);

        hook.ResyncModifiers();
        _api.ReleaseSilently(VirtualKey.VK_LMENU);

        KeyDown(VK_OEM_2);
        Thread.Sleep(100);

        Assert.Empty(Events());
    }

    // ---------- 会话恢复 ----------

    [Fact]
    public void WhenTheUserReturns_TheHookIsReinstalledOnThePumpThread()
    {
        var hook = StartHook(Never);
        var before = hook.CurrentHookHandle;

        hook.RecoverAfterUserReturned();

        Assert.True(WaitFor(() => hook.CurrentHookHandle != before), "没有重装");

        // 在别的线程上重装，句柄有效而回调再不触发。
        Assert.Equal(2, _api.InstallThreads.Count);
        Assert.Equal(_api.InstallThreads[0], _api.InstallThreads[1]);
        Assert.NotEqual(Environment.CurrentManagedThreadId, _api.InstallThreads[1]);

        Assert.True(WaitFor(() => _logger.Describe().Contains("会话恢复", StringComparison.Ordinal)), _logger.Describe());
    }

    [Fact]
    public void WhenTheUserReturns_AStuckModifierIsDropped()
    {
        var hook = StartHook(Never);
        KeyDown(VirtualKey.VK_LMENU);
        _api.ReleaseSilently(VirtualKey.VK_LMENU);

        hook.RecoverAfterUserReturned();
        KeyDown(VK_OEM_2);
        Thread.Sleep(100);

        Assert.Empty(Events());
    }

    [Fact]
    public void WhileTheMainKeyIsHeld_TheReinstallWaits_AndTheRecordingEndsNormally()
    {
        var hook = StartHook(TimeSpan.FromMilliseconds(50));
        var before = hook.CurrentHookHandle;
        PressHotkey();
        Assert.True(WaitFor(() => Events().Contains("Pressed")));

        hook.RecoverAfterUserReturned();
        Thread.Sleep(300);

        Assert.Equal(before, hook.CurrentHookHandle);
        Assert.True(hook.IsMainKeyPhysicallyDown);

        KeyUp(VK_OEM_2);

        Assert.True(WaitFor(() => Events().Contains("Released")));
        Assert.True(WaitFor(() => hook.CurrentHookHandle != before), "松开之后欠着的重装没有补上");
    }

    [Fact]
    public void AFailedReinstall_IsRetriedAndEventuallyReported()
    {
        var hook = StartHook(TimeSpan.FromMilliseconds(50));
        hook.PendingForcedInstallFailures = 3;

        hook.RecoverAfterUserReturned();

        Assert.True(WaitFor(() => Events().Contains("HookLost")), _logger.Describe());
    }

    [Fact]
    public void AfterStop_ReturningIsANoOp()
    {
        var hook = StartHook(Never);
        hook.Stop();

        hook.RecoverAfterUserReturned();
        hook.ForgetModifiers();
        hook.ForgetHeldMainKey();

        Assert.Single(_api.InstallThreads);

        // 没留下待办，再启动时不会无故拆装一次。
        Assert.False(hook.ReinstallPending);
    }

    // ---------- 静默摘除 ----------

    [Fact]
    public void KeysThatNeverReachTheCallback_GetTheHookReinstalled()
    {
        var hook = StartHook(TimeSpan.FromMilliseconds(50));
        var before = hook.CurrentHookHandle;
        WaitForBaseline();

        _api.HookIsGone = true;
        _api.PressSilently(VK_A);

        Assert.True(WaitFor(() => hook.CurrentHookHandle != before), "钩子死了而自检没有发现");
        Assert.True(WaitFor(() => _logger.Describe().Contains("疑似静默摘除", StringComparison.Ordinal)), _logger.Describe());
        Assert.Equal(1, _logger.CountOf(LogLevel.Warning));
    }

    [Fact]
    public void KeysThatDoReachTheCallback_LeaveTheHookAlone()
    {
        var hook = StartHook(TimeSpan.FromMilliseconds(50));
        var before = hook.CurrentHookHandle;

        for (var i = 0; i < 20; i++)
        {
            KeyDown(VK_A);
            KeyUp(VK_A);
            Thread.Sleep(20);
        }

        Assert.Equal(before, hook.CurrentHookHandle);

        // 阳性对照：同一个钩子，键不再经过回调就会被发现。要接着按，与末次回调同落一轮的那一下不算证据。
        Assert.True(WaitFor(() =>
        {
            _api.PressSilently(VK_A);

            return hook.CurrentHookHandle != before;
        }));
    }

    [Fact]
    public void KeysPressedBeforeTheHookStarted_AreNotEvidence()
    {
        _api.PressSilently(VK_A);
        var hook = StartHook(TimeSpan.FromMilliseconds(50));
        var before = hook.CurrentHookHandle;

        Thread.Sleep(300);

        Assert.Equal(before, hook.CurrentHookHandle);
    }

    [Fact]
    public void EveryKeyIsScanned_SoAnOldPressCannotResurfaceLater()
    {
        // 扫到第一个就停的话，其余键的「按过」会留到下一轮，一次打字能误报好几轮。
        var hook = StartHook(TimeSpan.FromMilliseconds(50));
        WaitForBaseline();

        _api.PressSilently(VK_A);
        _api.PressSilently(VK_OEM_2);
        _api.PressSilently(0x20);

        Assert.True(WaitFor(() => _api.InstallThreads.Count > 1));
        Assert.True(WaitFor(() => _api.UnreadPresses == 0));
        Assert.NotNull(hook);
    }

    [Fact]
    public void TheScan_NeverAsksAboutMouseButtons()
    {
        // 鼠标按键也有「按过」那一位，却从不经过键盘钩子，扫它们就是每点一次鼠标重装一次。
        StartHook(TimeSpan.FromMilliseconds(50));

        Assert.True(WaitFor(() => _api.Queried.Contains(VK_A)), "一次扫描也没发生，本条断言无效");
        Assert.DoesNotContain(_api.Queried, code => code is 0x01 or 0x02 or 0x04 or 0x05 or 0x06);
    }

    // ---------- 场景搭子 ----------

    private KeyboardHook StartHook(TimeSpan healthCheckInterval)
    {
        // 回调超时阈值取一小时：满载时一次 GC 就能拖过 200ms，那条路不归本类测。
        _hook = new KeyboardHook(_logger, healthCheckInterval, Never, pumpStartTimeout: null, _api);
        _hook.Pressed += (_, _) => Record("Pressed");
        _hook.Released += (_, _) => Record("Released");
        _hook.HookLost += (_, _) => Record("HookLost");
        _hook.Start(new HotkeyCombination(ModifierKeys.Alt, "/"));

        return _hook;
    }

    private void Record(string name)
    {
        lock (_events)
        {
            _events.Add(name);
        }
    }

    private string[] Events()
    {
        lock (_events)
        {
            return [.. _events];
        }
    }

    private void PressHotkey()
    {
        KeyDown(VirtualKey.VK_LMENU);
        KeyDown(VK_OEM_2);
    }

    private void KeyDown(ushort code) => _api.Deliver(_hook!, code, isKeyDown: true);

    private void KeyUp(ushort code) => _api.Deliver(_hook!, code, isKeyDown: false);

    /// <summary>首轮扫描只取基线，此前按的键不算证据。各轮不重叠，故第二轮一开始，基线必已取好。</summary>
    private void WaitForBaseline() =>
        Assert.True(WaitFor(() => _api.ScansStarted >= 2), "自检没有跑起来");

    private static bool WaitFor(Func<bool> condition)
    {
        var elapsed = Stopwatch.StartNew();

        while (elapsed.Elapsed < Patience)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return condition();
    }
}

/// <summary>假的系统：记下谁在哪条线程上装钩子，并照 win32k 的规矩维护一张异步键状态表。</summary>
internal sealed class FakeHookApi : IKeyboardHookApi
{
    private const nint Swallowed = 1;

    private readonly Lock _gate = new();

    private readonly HashSet<ushort> _down = [];

    private readonly HashSet<ushort> _pressedSinceRead = [];

    private readonly HashSet<ushort> _queried = [];

    private readonly List<int> _installThreads = [];

    private int _scansStarted;

    private User32.HookProc? _callback;

    private nint _nextHandle = 0x1000;

    /// <summary>置真后摘旧钩子会失败，与系统静默摘除之后的表现一致。</summary>
    public volatile bool HookIsGone;

    public IReadOnlyList<int> InstallThreads
    {
        get { lock (_gate) { return [.. _installThreads]; } }
    }

    public IReadOnlyCollection<ushort> Queried
    {
        get { lock (_gate) { return [.. _queried]; } }
    }

    /// <summary>扫描开始过几轮。A 键不是修饰键，只有扫描会问它，每轮恰好一次。</summary>
    public int ScansStarted
    {
        get { lock (_gate) { return _scansStarted; } }
    }

    public int UnreadPresses
    {
        get { lock (_gate) { return _pressedSinceRead.Count; } }
    }

    public nint Install(User32.HookProc callback, out int error)
    {
        lock (_gate)
        {
            _callback = callback;
            _installThreads.Add(Environment.CurrentManagedThreadId);
            error = 0;

            return ++_nextHandle;
        }
    }

    public bool Uninstall(nint handle) => !HookIsGone;

    public nint CallNext(int nCode, nint wParam, nint lParam) => 0;

    public uint SendInput(INPUT[] inputs, out int error)
    {
        error = 0;

        return (uint)inputs.Length;
    }

    public short GetAsyncKeyState(ushort virtualKey)
    {
        lock (_gate)
        {
            _queried.Add(virtualKey);

            if (virtualKey == 0x41)
            {
                _scansStarted++;
            }

            var state = _down.Contains(virtualKey) ? 0x8000 : 0;

            // 「按过」那一位读一次即清。
            if (_pressedSinceRead.Remove(virtualKey))
            {
                state |= 1;
            }

            return unchecked((short)state);
        }
    }

    /// <summary>键按下了，而回调没被叫到。</summary>
    public void PressSilently(ushort code)
    {
        lock (_gate)
        {
            _pressedSinceRead.Add(code);
        }
    }

    /// <summary>键按着，而回调没被叫到。</summary>
    public void HoldSilently(ushort code)
    {
        lock (_gate)
        {
            _down.Add(code);
        }
    }

    /// <summary>键松开了，而回调没被叫到。</summary>
    public void ReleaseSilently(ushort code)
    {
        lock (_gate)
        {
            _down.Remove(code);
        }
    }

    /// <summary>一次正常投递：在泵线程上先跑回调，没被吞才更新异步键状态表，与真系统同序。</summary>
    public unsafe void Deliver(KeyboardHook hook, ushort code, bool isKeyDown)
    {
        using var done = new ManualResetEventSlim();

        Assert.True(hook.PumpForTest!.Post(() =>
        {
            var data = new KBDLLHOOKSTRUCT { vkCode = code };
            var message = isKeyDown ? User32.WM_KEYDOWN : User32.WM_KEYUP;

            if (_callback!(0, message, (nint)(&data)) != Swallowed)
            {
                lock (_gate)
                {
                    if (!isKeyDown)
                    {
                        _down.Remove(code);
                    }
                    else if (_down.Add(code))
                    {
                        _pressedSinceRead.Add(code);
                    }
                }
            }

            done.Set();
        }));

        Assert.True(done.Wait(TimeSpan.FromSeconds(5)), "泵线程没有处理这次按键");
    }
}
