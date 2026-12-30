using Lisscribe.App.Composition;
using Lisscribe.Core.Hotkey;
using Lisscribe.Core.Session;
using Lisscribe.Core.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Lisscribe.App.Tests;

/// <summary>会话事件接到钩子的哪个动作上。接错或漏接都没有报错，症状只是热键某天起不灵了。</summary>
public sealed class HookRecoveryWiringTests
{
    private readonly FakeSessionMonitor _monitor = new();

    private readonly List<string> _calls = [];

    private HookRecoveryWiring NewWiring(Action? forgetHeldMainKey = null) => new(
        _monitor,
        forgetHeldMainKey: forgetHeldMainKey ?? (() => _calls.Add("forget-main")),
        forgetModifiers: () => _calls.Add("forget-modifiers"),
        resyncModifiers: () => _calls.Add("resync"),
        recoverAfterUserReturned: () => _calls.Add("recover"));

    [Fact]
    public void LockingAndSuspending_ForgetTheMainKeyAndTheModifiers()
    {
        using var wiring = NewWiring();
        wiring.Connect();

        _monitor.RaiseSessionLocked();
        Assert.Equal(["forget-main", "forget-modifiers"], _calls);

        _calls.Clear();
        _monitor.RaiseSystemSuspending();
        Assert.Equal(["forget-main", "forget-modifiers"], _calls);
    }

    [Fact]
    public void AForegroundChange_OnlyResyncsTheModifiers()
    {
        // 接到「忘掉主键」上，用户说到一半弹个通知就会被截断。
        using var wiring = NewWiring();
        wiring.Connect();

        _monitor.RaiseForegroundWindowChanged();

        Assert.Equal(["resync"], _calls);
    }

    [Fact]
    public void ComingBack_AsksForRecovery()
    {
        using var wiring = NewWiring();
        wiring.Connect();

        _monitor.RaiseUserReturned();

        Assert.Equal(["recover"], _calls);
    }

    [Fact]
    public void ConnectingTwice_DoesNotDoubleUp_AndDisposeLetsGo()
    {
        var wiring = NewWiring();
        wiring.Connect();
        wiring.Connect();

        _monitor.RaiseUserReturned();
        Assert.Equal(["recover"], _calls);

        wiring.Dispose();
        _calls.Clear();

        _monitor.RaiseSessionLocked();
        _monitor.RaiseSystemSuspending();
        _monitor.RaiseForegroundWindowChanged();
        _monitor.RaiseUserReturned();

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task ConnectedAfterTheController_TheRecordingIsCancelledBeforeTheKeyIsForgotten()
    {
        // 反过来的话，看门狗会先看见「主键松了」，把录音当正常说完送去识别，文字便落进解锁后的陌生窗口。
        var engine = new FakeAsrEngine();
        await engine.LoadAsync(CancellationToken.None);
        var hook = new FakeHotkeyHook();
        await using var controller = new SessionController(
            hook, new FakeAudioCapture(), engine, new FakeTextInjector(), new FakeWindowProbe(), _monitor,
            SessionOptions.CreateDefault(), new FakeTimeProvider(), NullLogger<SessionController>.Instance);
        controller.Start(new HotkeyCombination(ModifierKeys.Alt, "/"));

        SessionState? seen = null;
        using var wiring = NewWiring(forgetHeldMainKey: () => seen = controller.State);
        wiring.Connect();

        hook.RaisePressed();
        Assert.Equal(SessionState.Recording, controller.State);

        _monitor.RaiseSessionLocked();

        Assert.Equal(SessionState.Idle, seen);
    }
}
