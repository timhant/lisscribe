using Lisscribe.Core.Hotkey;
using Xunit;

namespace Lisscribe.Core.Tests.Hotkey;

/// <summary>「系统有键按下而回调一次没来」的判定。</summary>
public sealed class SilentRemovalDetectorTests
{
    private readonly SilentRemovalDetector _detector = new();

    private long _callbacks = 100;

    private bool Observe(bool pressed) => _detector.Observe(() => _callbacks, () => pressed);

    [Fact]
    public void KeysPressedWhileTheCallbackStaysSilent_IsSuspicious()
    {
        Observe(pressed: false);

        Assert.True(Observe(pressed: true));
    }

    [Fact]
    public void TheFirstRound_OnlyTakesABaseline()
    {
        // 首轮扫到的是装钩子之前的旧账，不作数。
        Assert.False(Observe(pressed: true));
        Assert.True(Observe(pressed: true));
    }

    [Fact]
    public void KeysPressedWithTheCallbackRunning_IsHealthy()
    {
        Observe(pressed: false);
        _callbacks++;

        Assert.False(Observe(pressed: true));

        // 阳性对照：同一个探测器，下一轮回调不动即报。
        Assert.True(Observe(pressed: true));
    }

    [Fact]
    public void NoKeysPressed_IsHealthyHoweverLongItLasts()
    {
        for (var round = 0; round < 50; round++)
        {
            Assert.False(Observe(pressed: false));
        }

        Assert.True(Observe(pressed: true));
    }

    [Fact]
    public void ACallbackArrivingDuringTheScan_ClearsTheSuspicion()
    {
        // 键在扫描途中按下：扫描看见了它，而回调计数在扫描之后才读，故不误报。
        Observe(pressed: false);

        Assert.False(_detector.Observe(() => _callbacks, () =>
        {
            _callbacks++;

            return true;
        }));
    }

    [Fact]
    public void TheBaseline_IsTheCountTakenBeforeTheScan()
    {
        // 上一轮扫描途中来过的回调算在下一轮头上。拿扫描之后的计数当基线，那个键就会被误判。
        _detector.Observe(() => _callbacks, () =>
        {
            _callbacks++;

            return false;
        });

        Assert.False(Observe(pressed: true));
        Assert.True(Observe(pressed: true));
    }

    [Fact]
    public void AfterOneSuspicion_ItStaysQuietUntilTheCallbackIsSeenAgain()
    {
        // 重装过而回调仍没来，再装一次也不会更好，每 5 秒拆装一次反倒扰动别的程序。
        Observe(pressed: false);
        Assert.True(Observe(pressed: true));
        Assert.False(Observe(pressed: true));
        Assert.False(Observe(pressed: true));

        _callbacks++;
        Assert.False(Observe(pressed: true));
        Assert.True(Observe(pressed: true));
    }

}
