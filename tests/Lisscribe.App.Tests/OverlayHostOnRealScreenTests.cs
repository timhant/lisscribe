using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Lisscribe.App.ViewModels;
using Lisscribe.App.Views;
using Lisscribe.Core.Session;
using Lisscribe.Core.Tests.Fakes;
using Lisscribe.Platform;
using Xunit;

namespace Lisscribe.App.Tests;

/// <summary>
/// 悬浮条核对与自愈在真屏幕上的那一半：取样点对不对、盖住时认不认得出、换窗之后样式还在不在。
/// 先后与次数由 <see cref="OverlayHostTests"/> 守着。
/// </summary>
[Collection(DesktopCollection.Name)]
[Trait("Category", "RequiresDesktop")]
public sealed class OverlayHostOnRealScreenTests
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(600);

    [Theory]
    [InlineData(SessionState.Recording)]
    [InlineData(SessionState.Recognizing)]
    [InlineData(SessionState.Transcribing)]
    [InlineData(SessionState.Failed)]
    public void AVisibleOverlay_IsSeenInEveryState(SessionState state)
    {
        using var scenario = OverlayScenario.Create(show: false);
        Apply(scenario.ViewModel, state);
        Thread.Sleep(Settle);

        Assert.Equal(OverlayVerdict.Seen, Judge(scenario));
    }

    [Fact]
    public void AHiddenOverlay_GivesNoSample()
    {
        using var scenario = OverlayScenario.Create(show: false);

        Assert.Null(AvaloniaTestHost.Run(scenario.Overlay.Sample));
    }

    [Fact]
    public void AWindowOnTop_IsNoticed_AndRedrawPutsTheOverlayBackOnTop()
    {
        using var scenario = OverlayScenario.Create(show: false);
        Apply(scenario.ViewModel, SessionState.Recording);
        Thread.Sleep(Settle);

        var cover = AvaloniaTestHost.Run(() =>
        {
            var window = new Window
            {
                Width = 400,
                Height = 200,
                SystemDecorations = SystemDecorations.None,
                Background = Brushes.Blue,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
            };
            window.Show();
            window.Position = scenario.Overlay.Position - new PixelPoint(20, 20);
            return window;
        });

        try
        {
            Thread.Sleep(Settle);
            Assert.Equal(OverlayVerdict.Missing, Judge(scenario));

            AvaloniaTestHost.Run(() =>
            {
                scenario.Overlay.Redraw();
                return 0;
            });
            Thread.Sleep(Settle);

            Assert.Equal(OverlayVerdict.Seen, Judge(scenario));
        }
        finally
        {
            AvaloniaTestHost.Run(() =>
            {
                cover.Close();
                return 0;
            });
        }
    }

    [Fact]
    public void ARebuiltOverlay_IsANewClickThroughWindow_AndTakesNoFocus()
    {
        const nint clickThrough = NativeProbe.WS_EX_TRANSPARENT | NativeProbe.WS_EX_LAYERED
            | NativeProbe.WS_EX_NOACTIVATE | NativeProbe.WS_EX_TOOLWINDOW;

        var viewModel = new OverlayViewModel();
        var windows = new List<OverlayWindow>();
        var logger = new RecordingLogger<OverlayHost>();

        // 第一扇窗取样时一律报没画出来，换上的新窗才照实取样，借此走完两级自愈。
        var host = AvaloniaTestHost.Run(() => new OverlayHost(
            viewModel,
            () =>
            {
                var window = new OverlayWindow(viewModel, new OverlayWindowStyler());
                windows.Add(window);

                return windows.Count == 1 ? new BlankSurface(window) : window;
            },
            (delay, run) => DispatcherTimer.RunOnce(run, delay),
            () => "测试",
            logger));

        try
        {
            var before = host.Handle;
            var foreground = NativeProbe.GetForegroundWindow();

            Apply(viewModel, SessionState.Recording);
            Thread.Sleep(TimeSpan.FromSeconds(3));

            Assert.Equal(2, windows.Count);
            Assert.NotEqual(before, host.Handle);

            var style = NativeProbe.GetWindowLongPtr(host.Handle, NativeProbe.GWL_EXSTYLE);
            Assert.Equal(clickThrough, style & clickThrough);

            Assert.True(NativeProbe.IsWindowVisible(host.Handle));
            Assert.False(NativeProbe.IsWindowVisible(before));
            Assert.Equal(foreground, NativeProbe.GetForegroundWindow());
            Assert.Contains(logger.Entries, e => e.Message.Contains("二级重建成功", StringComparison.Ordinal));
        }
        finally
        {
            host.Dispose();
            AvaloniaTestHost.Run(() =>
            {
                windows.ForEach(w => w.Close());
                return 0;
            });
        }
    }

    private static void Apply(OverlayViewModel viewModel, SessionState state) => AvaloniaTestHost.Run(() =>
    {
        viewModel.ApplyState(state, null);
        return 0;
    });

    private static OverlayVerdict Judge(OverlayScenario scenario)
    {
        var sample = AvaloniaTestHost.Run(scenario.Overlay.Sample);

        Assert.NotNull(sample);

        return OverlayPixelJudge.Judge(sample.Value);
    }

    /// <summary>真窗口，只有取样结果被换成「屏幕上是白的」。</summary>
    private sealed class BlankSurface(OverlayWindow window) : IOverlaySurface
    {
        public nint Handle => window.Handle;

        public void Show() => window.Show();

        public void Hide() => window.Hide();

        public void Redraw() => window.Redraw();

        public OverlaySample? Sample() =>
            window.Sample() is { } real ? real with { Actual = Colors.White } : null;

        public void Retire() => window.Retire();

        public void Close() => window.Close();
    }
}
