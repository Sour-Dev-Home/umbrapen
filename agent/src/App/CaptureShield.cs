#if DEBUG
using System.Runtime.InteropServices;

namespace Umbrapen.App;

/// <summary>
/// Keeps a window of ours out of pictures of the screen: mirroring's, and everyone else's too, such as screenshots and
/// screen sharing (ADR 0016). Windows gives "no guarantee", so it is never the only protection
/// (docs/raw-sources/ms-window-visibility.md).
/// </summary>
internal static partial class CaptureShield
{
    // WDA_EXCLUDEFROMCAPTURE, winuser.h. Before Windows 10 version 2004 it acts as WDA_MONITOR: the window's place is
    // in the picture, without its content.
    private const uint ExcludeFromCapture = 0x11;

    /// <summary>False when Windows refused. The window must be a top-level one of this process.</summary>
    public static bool TryKeepOut(nint window) => SetWindowDisplayAffinity(window, ExcludeFromCapture);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(nint window, uint affinity);
}
#endif
