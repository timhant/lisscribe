using Avalonia.Media;

namespace Lisscribe.App;

/// <summary>一次屏幕取样。<paramref name="Actual"/> 为 null 即没取到，<paramref name="Cloaked"/> 为 null 即没问出来。</summary>
public readonly record struct OverlaySample(Color Expected, Color? Actual, int? Cloaked);

public enum OverlayVerdict
{
    /// <summary>屏幕上确实画着。</summary>
    Seen,

    /// <summary>屏幕上没有。</summary>
    Missing,

    /// <summary>没取到颜色，不下结论。</summary>
    Unknown,
}

/// <summary>拿状态点的应有颜色与屏幕实际颜色比，判断悬浮条是不是真画出来了。</summary>
public static class OverlayPixelJudge
{
    /// <summary>
    /// 每个通道容许差这么多。色彩管理会让读回的值偏上几档，而各状态色之间至少有一个通道差 70 以上，不会混淆。
    /// </summary>
    private const int ChannelTolerance = 40;

    public static OverlayVerdict Judge(OverlaySample sample)
    {
        // 被 DWM 藏起时屏幕上取到的是别人的颜色，碰巧相同也不算数。
        if (sample.Cloaked is not (null or 0))
        {
            return OverlayVerdict.Missing;
        }

        if (sample.Actual is not { } actual)
        {
            return OverlayVerdict.Unknown;
        }

        return IsClose(sample.Expected.R, actual.R)
            && IsClose(sample.Expected.G, actual.G)
            && IsClose(sample.Expected.B, actual.B)
            ? OverlayVerdict.Seen
            : OverlayVerdict.Missing;
    }

    /// <summary>COLORREF 是 0x00BBGGRR，红在低位。</summary>
    public static Color FromColorRef(uint colorRef) =>
        Color.FromRgb((byte)colorRef, (byte)(colorRef >> 8), (byte)(colorRef >> 16));

    private static bool IsClose(byte expected, byte actual) => Math.Abs(expected - actual) <= ChannelTolerance;
}
