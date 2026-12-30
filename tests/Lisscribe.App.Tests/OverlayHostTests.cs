using Avalonia.Media;
using Lisscribe.App.ViewModels;
using Lisscribe.Core.Session;
using Lisscribe.Core.Tests.Fakes;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Lisscribe.App.Tests;

/// <summary>
/// 悬浮条的两级自愈：先重画，不行再换一扇新窗口。窗口与计时器都是假件，先后与次数跑的是真代码。
/// 真窗口那半由 <see cref="OverlayHostOnRealScreenTests"/> 守着。
/// </summary>
public sealed class OverlayHostTests : IDisposable
{
    private readonly OverlayViewModel _viewModel = new();

    private readonly RecordingLogger<OverlayHost> _logger = new();

    private readonly List<FakeSurface> _surfaces = [];

    private readonly List<(TimeSpan Due, Action Run)> _scheduled = [];

    private readonly OverlayHost _host;

    private TimeSpan _now;

    /// <summary>第几扇窗（从 0 起）画得出来。默认都画得出来。</summary>
    private Func<FakeSurface, bool> _draws = _ => true;

    public OverlayHostTests() => _host = new OverlayHost(
        _viewModel,
        () =>
        {
            var surface = new FakeSurface(_viewModel, _surfaces.Count, s => _draws(s));
            _surfaces.Add(surface);

            return surface;
        },
        (delay, run) => _scheduled.Add((_now + delay, run)),
        () => "game/FullScreen",
        _logger);

    public void Dispose() => _host.Dispose();

    [Fact]
    public void AHealthyDisplay_IsLeftAlone()
    {
        Show();
        Advance(TimeSpan.FromSeconds(5));

        // 真取过样才算「查过没事」。
        Assert.True(_surfaces[0].Samples > 0);
        Assert.Equal(0, _surfaces[0].Redraws);
        Assert.Single(_surfaces);
        Assert.Equal(0, _logger.CountOf(LogLevel.Warning));
    }

    [Fact]
    public void AMissingDisplay_IsRedrawnOnce_AndTheRecoveryIsLogged()
    {
        _draws = surface => surface.Redraws > 0;

        Show();
        Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(1, _surfaces[0].Redraws);
        Assert.Single(_surfaces);
        AssertLogged("一级自愈成功");
        AssertNotLogged("二级重建成功", "仍不可见");
    }

    [Fact]
    public void TheWarning_CarriesWhatIsNeededToDiagnoseIt()
    {
        _draws = surface => surface.Redraws > 0;

        Show();
        Advance(TimeSpan.FromSeconds(5));

        var warning = Assert.Single(_logger.Entries, e => e.Level == LogLevel.Warning).Message;
        Assert.Contains(Colors.LimeGreen.ToString(), warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(FakeSurface.Behind.ToString(), warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cloaked", warning);
        Assert.Contains("game/FullScreen", warning);
    }

    [Fact]
    public void WhenRedrawingDoesNotHelp_ANewWindowTakesOver()
    {
        _draws = surface => surface.Index == 1;
        var firstHandle = _host.Handle;

        Show();
        Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(2, _surfaces.Count);
        Assert.Equal(1, _surfaces[0].Redraws);
        Assert.True(_surfaces[1].IsShown);
        Assert.False(_surfaces[0].IsShown);
        Assert.True(_surfaces[0].IsRetired);

        // 剪贴板注入器拿的就是它，换窗之后必须指向新窗。
        Assert.NotEqual(firstHandle, _host.Handle);
        Assert.Equal(_surfaces[1].Handle, _host.Handle);

        AssertLogged("二级重建成功");
        AssertNotLogged("一级自愈成功", "仍不可见");
    }

    [Fact]
    public void WhenNothingHelps_OneDisplayCostsOneRedrawAndOneRebuild()
    {
        _draws = _ => false;

        Show();
        Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(2, _surfaces.Count);
        Assert.Equal(1, _surfaces.Sum(s => s.Redraws));
        AssertLogged("仍不可见");
        AssertNotLogged("一级自愈成功", "二级重建成功");
    }

    [Fact]
    public void AfterThreeUselessRebuilds_ItOnlyLogs_UntilADisplayIsSeenAgain()
    {
        _draws = _ => false;

        for (var i = 0; i < 3; i++)
        {
            ShowThenHide();
        }

        Assert.Equal(4, _surfaces.Count);
        var redraws = _surfaces.Sum(s => s.Redraws);
        var warnings = _logger.CountOf(LogLevel.Warning);

        ShowThenHide();

        // 停手：不再换窗也不再闪，但照样留痕。
        Assert.Equal(4, _surfaces.Count);
        Assert.Equal(redraws, _surfaces.Sum(s => s.Redraws));
        Assert.True(_logger.CountOf(LogLevel.Warning) > warnings);

        // 有一次核对通过，账就清了，再坏时重新动手。
        _draws = _ => true;
        ShowThenHide();
        _draws = _ => false;
        ShowThenHide();

        Assert.Equal(5, _surfaces.Count);
    }

    [Fact]
    public void AMomentaryMismatch_IsConfirmedFirst()
    {
        // 状态刚换色、屏幕还差一帧时取到的是旧色，照它动手就是平白闪一下。
        _draws = surface => surface.Samples > 1;

        Show();
        Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(0, _surfaces[0].Redraws);
        Assert.Equal(0, _logger.CountOf(LogLevel.Warning));
        Assert.Equal(2, _surfaces[0].Samples);
    }

    [Fact]
    public void AfterItIsHidden_ThePendingCheckDoesNothing()
    {
        _draws = _ => false;

        Show();
        Hide();
        Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(0, _surfaces[0].Samples);
        Assert.Single(_surfaces);

        // 阳性对照：上一次显示欠下的检查作废，这一次的照做。
        Show();
        Advance(TimeSpan.FromSeconds(5));
        Assert.True(_surfaces[0].Samples > 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(450)]
    public void AfterDispose_NothingTouchesTheWindow(int disposeAfterMs)
    {
        // 450 毫秒时已重画过，复核在途，复核的下一步就是重建。
        _draws = _ => false;
        Show();
        Advance(TimeSpan.FromMilliseconds(disposeAfterMs));
        Assert.Equal(disposeAfterMs == 0 ? 0 : 1, _surfaces[0].Redraws);

        var calls = _surfaces[0].Calls;
        _host.Dispose();
        Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(calls, _surfaces[0].Calls);
        Assert.Single(_surfaces);
    }

    [Fact]
    public void ARetiredWindow_OutlivesAnyClipboardWriteThatMayStillOwnIt()
    {
        _draws = surface => surface.Index == 1;
        Show();
        Advance(TimeSpan.FromSeconds(2));
        Assert.True(_surfaces[0].IsRetired);

        // 一次剪贴板操作最长不到两秒，旧窗至少再留十秒，且只在悬浮条静止时才关。
        Assert.False(_surfaces[0].IsClosed);
        Advance(TimeSpan.FromSeconds(60));
        Assert.False(_surfaces[0].IsClosed);

        Hide();
        Advance(TimeSpan.FromSeconds(11));

        Assert.True(_surfaces[0].IsClosed);
        Assert.False(_surfaces[1].IsClosed);
    }

    [Fact]
    public void WhenTheNewWindowCannotBeBuilt_TheOldOneStays()
    {
        _draws = _ => false;
        var surfacesBefore = _surfaces.Count;
        FakeSurface.FailToShowFrom(_surfaces, surfacesBefore);

        Show();
        var handle = _host.Handle;
        Advance(TimeSpan.FromSeconds(5));

        Assert.Equal(handle, _host.Handle);
        Assert.False(_surfaces[0].IsRetired);
        Assert.Equal(1, _logger.CountOf(LogLevel.Error));
    }

    [Fact]
    public void Prime_ShowsAndHidesWithoutArmingACheck()
    {
        _host.Prime();

        Assert.Equal(["Show", "Hide"], _surfaces[0].Log);
        Assert.Empty(_scheduled);
    }

    private void Show() => _viewModel.ApplyState(SessionState.Recording, null);

    private void Hide() => _viewModel.ApplyState(SessionState.Idle, null);

    private void ShowThenHide()
    {
        Show();
        Advance(TimeSpan.FromSeconds(2));
        Hide();
        Advance(TimeSpan.FromMilliseconds(1));
    }

    /// <summary>把时间往前推，到点的活儿按先后跑，跑的途中新排的也算。</summary>
    private void Advance(TimeSpan by)
    {
        var until = _now + by;

        while (_scheduled.Where(s => s.Due <= until).OrderBy(s => s.Due).ToArray() is [var next, ..])
        {
            _scheduled.Remove(next);
            _now = next.Due;
            next.Run();
        }

        _now = until;
    }

    private void AssertLogged(string phrase) =>
        Assert.Contains(_logger.Entries, e => e.Message.Contains(phrase, StringComparison.Ordinal));

    private void AssertNotLogged(params string[] phrases) =>
        Assert.DoesNotContain(
            _logger.Entries, e => phrases.Any(p => e.Message.Contains(p, StringComparison.Ordinal)));

    /// <summary>假窗口。与真窗口一样自己跟着 ViewModel 显隐，退役后不再跟。</summary>
    private sealed class FakeSurface : IOverlaySurface
    {
        /// <summary>没画出来时屏幕上露出的底色。</summary>
        public static readonly Color Behind = Colors.White;

        private readonly OverlayViewModel _viewModel;

        private readonly Func<FakeSurface, bool> _draws;

        private readonly bool _failToShow;

        [ThreadStatic]
        private static (List<FakeSurface> Owner, int From)? s_failing;

        public FakeSurface(OverlayViewModel viewModel, int index, Func<FakeSurface, bool> draws)
        {
            _viewModel = viewModel;
            _draws = draws;
            Index = index;
            _failToShow = s_failing is { } failing && index >= failing.From;
            viewModel.PropertyChanged += OnChanged;
        }

        public static void FailToShowFrom(List<FakeSurface> owner, int index) => s_failing = (owner, index);

        public int Index { get; }

        public List<string> Log { get; } = [];

        public int Calls => Log.Count + Samples;

        public int Samples { get; private set; }

        public int Redraws => Log.Count(c => c == "Redraw");

        public bool IsShown { get; private set; }

        public bool IsRetired => Log.Contains("Retire");

        public bool IsClosed => Log.Contains("Close");

        public nint Handle => 0x100 + Index;

        public void Show()
        {
            if (_failToShow)
            {
                s_failing = null;

                throw new InvalidOperationException("新窗口建不起来");
            }

            Log.Add("Show");
            IsShown = true;
        }

        public void Hide()
        {
            Log.Add("Hide");
            IsShown = false;
        }

        public void Redraw() => Log.Add("Redraw");

        public OverlaySample? Sample()
        {
            if (!IsShown)
            {
                return null;
            }

            Samples++;
            var expected = ((ISolidColorBrush)_viewModel.BarBrush).Color;

            return new OverlaySample(expected, _draws(this) ? expected : Behind, 0);
        }

        public void Retire()
        {
            Log.Add("Retire");
            _viewModel.PropertyChanged -= OnChanged;
            IsShown = false;
        }

        public void Close() => Log.Add("Close");

        private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(OverlayViewModel.IsVisible))
            {
                return;
            }

            if (_viewModel.IsVisible)
            {
                Show();
            }
            else
            {
                Hide();
            }
        }
    }
}
