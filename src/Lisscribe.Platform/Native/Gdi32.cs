using System.Runtime.InteropServices;

namespace Lisscribe.Platform.Native;

internal static partial class Gdi32
{
    /// <summary><see cref="GetPixel"/> 取不到颜色时的返回值。</summary>
    public const uint CLR_INVALID = 0xFFFFFFFF;

    /// <summary>返回 COLORREF，即 0x00BBGGRR，低位是红。</summary>
    [LibraryImport("gdi32.dll")]
    public static partial uint GetPixel(nint deviceContext, int x, int y);
}