using System.Runtime.InteropServices;

namespace Umbrapen.App;

/// <summary>
/// Keeps a window of ours out of pictures of the screen: screenshots, recordings, screen sharing and mirroring's (ADR
/// 0016). When, <see cref="CaptureRule"/> says. Windows gives "no guarantee", so it is never the only protection
/// (docs/raw-sources/ms-window-visibility.md).
/// </summary>
internal static partial class CaptureShield
{
    // winuser.h. Before Windows 10 version 2004 the second acts as WDA_MONITOR: the window's place is in the picture,
    // without its content.
    private const uint NoAffinity = 0x0;
    private const uint ExcludeFromCapture = 0x11;

    /// <summary>False when Windows refused. The window must be a top-level one of this process.</summary>
    public static bool TrySet(nint window, bool keepOut) =>
        SetWindowDisplayAffinity(window, keepOut ? ExcludeFromCapture : NoAffinity);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(nint window, uint affinity);
}
