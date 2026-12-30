using System.Runtime.InteropServices;

namespace Lisscribe.Platform.Native;

internal static partial class Dwmapi
{
    /// <summary>窗口被 DWM 藏起的原因，0 即没被藏。此时 <c>IsWindowVisible</c> 仍答 true。</summary>
    public const uint DWMWA_CLOAKED = 14;

    /// <summary>返回 HRESULT，0 即成功。</summary>
    [LibraryImport("dwmapi.dll")]
    public static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, uint size);
}