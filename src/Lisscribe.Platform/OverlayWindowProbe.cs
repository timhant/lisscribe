using Lisscribe.Platform.Native;

namespace Lisscribe.Platform;

/// <summary>窗口此刻的现状，物理像素。<see cref="LayeredAlpha"/> 只在 <see cref="LayeredAttributesSet"/> 为真时有意义。</summary>
public readonly record struct OverlayWindowState(
    nint ExtendedStyle,
    bool Visible,
    int Left,
    int Top,
    int Right,
    int Bottom,
    bool LayeredAttributesSet,
    byte LayeredAlpha);

/// <summary>
/// 「窗口摆好了，可屏幕上没有」这类故障的取样口。
/// </summary>
/// <remarks>
/// 它只问系统、不听被测代码自述。最要紧的一项是分层属性：
/// <c>WS_EX_LAYERED</c> 置了位而 <c>SetLayeredWindowAttributes</c> 没设上时窗口整个不可见，
/// 而 <see cref="OverlayWindowStyler"/> 刻意丢掉了那次调用的返回值（抛出会把异常送回状态机的线程）。
/// </remarks>
public static class OverlayWindowProbe
{
    /// <summary>句柄已失效或读不出矩形时返回 <c>null</c>——宁可日志里缺一行，也不留一份看着正常的假现场。</summary>
    public static OverlayWindowState? Describe(nint window)
    {
        if (window == nint.Zero || !User32.IsWindow(window))
        {
            return null;
        }

        var rect = default(RECT);

        if (!User32.GetWindowRect(window, ref rect))
        {
            return null;
        }

        var layeredSet = User32.GetLayeredWindowAttributes(window, out _, out var alpha, out _);

        return new OverlayWindowState(
            User32.GetWindowLongPtr(window, User32.GWL_EXSTYLE),
            User32.IsWindowVisible(window),
            rect.Left,
            rect.Top,
            rect.Right,
            rect.Bottom,
            layeredSet,
            layeredSet ? alpha : (byte)0);
    }

    /// <summary>屏幕上那一点此刻真正的颜色（COLORREF，0x00BBGGRR），取不到时返回 null。坐标是物理像素。</summary>
    public static uint? ReadScreenPixel(int x, int y)
    {
        var screen = User32.GetDC(nint.Zero);

        if (screen == nint.Zero)
        {
            return null;
        }

        try
        {
            var color = Gdi32.GetPixel(screen, x, y);

            return color == Gdi32.CLR_INVALID ? null : color;
        }
        finally
        {
            _ = User32.ReleaseDC(nint.Zero, screen);
        }
    }

    /// <summary>窗口被 DWM 藏起的原因码，0 即没被藏，问不出来时返回 null。</summary>
    public static int? ReadCloaked(nint window) =>
        Dwmapi.DwmGetWindowAttribute(window, Dwmapi.DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0
            ? cloaked
            : null;
}
