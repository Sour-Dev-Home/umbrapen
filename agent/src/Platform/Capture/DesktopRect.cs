#if DEBUG
using System.Runtime.InteropServices;

namespace Umbrapen.Platform.Capture;

/// <summary>RECT, windef.h: an area that changed. Its place says only where to look, and is forgotten after it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DesktopRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly long Pixels => (long)(Right - Left) * (Bottom - Top);
}

/// <summary>DXGI_OUTDUPL_MOVE_RECT, dxgi1_2.h: an area whose content came from elsewhere on the monitor.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DesktopMove
{
    public int FromX;
    public int FromY;
    public DesktopRect To;
}
#endif
