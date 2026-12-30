using Lisscribe.Core.Abstractions;
using Lisscribe.Core.Hotkey;
using Lisscribe.Core.Session;
using Lisscribe.Core.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Lisscribe.Core.Tests.Session;

/// <summary>识别结果来得太晚时说的话要如实：焦点没变就不许说焦点变了。</summary>
public sealed class SessionControllerStaleResultTests : IAsyncDisposable
{
    private readonly FakeHotkeyHook _hook = new();
    private readonly FakeAudioCapture _capture = new();
    private readonly FakeAsrEngine _engine = new() { Gate = new TaskCompletionSource() };
    private readonly FakeTextInjector _injector = new();
    private readonly FakeWindowProbe _probe = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingLogger<SessionController> _logger = new();
    private readonly SessionController _controller;

    public SessionControllerStaleResultTests()
    {
        _engine.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

        _controller = new SessionController(
            _hook, _capture, _engine, _injector, _probe, new FakeSessionMonitor(),
            SessionOptions.CreateDefault(), _time, _logger);
        _controller.Start(new HotkeyCombination(ModifierKeys.Alt, "/"));
    }

    public async ValueTask DisposeAsync() => await _controller.ShutdownAsync(TimeSpan.FromSeconds(1));

    [Fact]
    public async Task ALateResultInTheSameWindow_SaysItWasSlow_NotThatFocusMoved()
    {
        var message = await RecognizeAsync(TimeSpan.FromSeconds(6), switchWindow: false);

        Assert.Equal("识别耗时过长，结果已复制到剪贴板", message);

        var log = Assert.Single(_logger.Entries, e => e.Message.Contains("结果转剪贴板", StringComparison.Ordinal));
        Assert.DoesNotContain("焦点已从", log.Message);
        Assert.Contains("识别耗时过长", log.Message);
    }

    [Fact]
    public async Task ALateResultWhoseCopyFails_SaysTheTextIsLost()
    {
        _injector.NextResult = InjectResult.Failed;

        var message = await RecognizeAsync(TimeSpan.FromSeconds(6), switchWindow: false);

        Assert.Equal("识别耗时过长，且复制到剪贴板也失败（Failed），结果已丢失", message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    public async Task AWindowThatReallyChanged_StillSaysSo_LateOrNot(int seconds)
    {
        var message = await RecognizeAsync(TimeSpan.FromSeconds(seconds), switchWindow: true);

        Assert.Equal("焦点已切换，结果已复制到剪贴板", message);
        Assert.Contains(_logger.Entries, e => e.Message.Contains("焦点已从", StringComparison.Ordinal));
    }

    /// <summary>走完一次录音与识别，识别耗时由假时钟给定，返回落地时的提示。</summary>
    private async Task<string?> RecognizeAsync(TimeSpan elapsed, bool switchWindow)
    {
        // 在状态机的线程上当场取走提示：假时钟不走，红条不会自己消失，但也不必靠它。
        var landed = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _controller.StatusChanged += (_, e) =>
        {
            if (e.State == SessionState.Failed)
            {
                landed.TrySetResult(e.Message);
            }
        };

        _hook.RaisePressed();
        _capture.PushSeconds(1.0);
        _hook.RaiseReleased(TimeSpan.FromMilliseconds(800));

        _time.Advance(elapsed);

        if (switchWindow)
        {
            _probe.ForegroundWindow = 42;
        }

        _engine.Gate!.SetResult();

        return await landed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }
}
