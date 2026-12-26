using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Umbrapen.App;

/// <summary>What the report says about a monitor: three numbers, and never its name.</summary>
/// <param name="Width">In pixels.</param>
/// <param name="Height">In pixels.</param>
/// <param name="ScalePercent">Windows' scaling, or 0 when it doesn't say.</param>
internal readonly partial record struct MonitorSize(int Width, int Height, int ScalePercent)
{
    private const uint Nearest = 2; // MONITOR_DEFAULTTONEAREST, winuser.h
    private const int EffectiveDpi = 0; // MDT_EFFECTIVE_DPI, shellscalingapi.h
    private const uint FullSizeDpi = 96; // USER_DEFAULT_SCREEN_DPI, winuser.h

    /// <summary>The monitors as Windows has them now, the main one first.</summary>
    public static IReadOnlyList<MonitorSize> ReadAll() =>
    [
        .. Screen.AllScreens.OrderByDescending(screen => screen.Primary)
            .Select(screen => new MonitorSize(screen.Bounds.Width, screen.Bounds.Height, ScaleOf(screen))),
    ];

    /// <summary>The scaling of the main monitor now, or 0. Cheap enough for every tick.</summary>
    public static int MainScalePercent() => ScaleAt(default); // The main monitor begins at 0, 0.

    private static int ScaleOf(Screen screen) => ScaleAt(new(screen.Bounds.Left, screen.Bounds.Top));

    private static int ScaleAt(PixelPoint place)
    {
        return GetDpiForMonitor(MonitorFromPoint(place, Nearest), EffectiveDpi, out var dpi, out _) == 0
            ? (int)Math.Round(dpi * 100.0 / FullSizeDpi)
            : 0;
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint MonitorFromPoint(PixelPoint point, uint otherwise);

    /// <summary>From <c>shellscalingapi.h</c>. 0 is success.</summary>
    [LibraryImport("shcore.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetDpiForMonitor(nint monitor, int kind, out uint dpiX, out uint dpiY);

    /// <summary>POINT, windef.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PixelPoint(int X, int Y);
}
