#if DEBUG
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// What DXGI_OUTPUT_DESC, dxgi.h, says about one output of a graphics card. Its edges are desktop coordinates, which
/// count from the main monitor's corner, and may be negative.
/// </summary>
/// <param name="Device">Windows' name for the monitor, as in <see cref="MonitorPlace"/>.</param>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">Just outside it.</param>
/// <param name="Bottom">Just outside it.</param>
/// <param name="IsAttached">Whether the desktop reaches onto it.</param>
/// <param name="Rotation">DXGI_MODE_ROTATION, dxgitype.h.</param>
internal readonly record struct OutputPlace(
    string Device, int Left, int Top, int Right, int Bottom, bool IsAttached, uint Rotation)
{
    private const uint NotRotated = 1; // DXGI_MODE_ROTATION_IDENTITY; 0 says that Windows doesn't know.

    /// <summary>
    /// Whether this is the agreed monitor, in the same place, not rotated. Its edges count from the corner of all
    /// monitors together, so that corner is taken off first.
    /// </summary>
    /// <param name="monitor">The agreed monitor.</param>
    /// <param name="cornerLeft">Where the corner of all monitors is, in desktop coordinates.</param>
    /// <param name="cornerTop">The same, from the top.</param>
    public bool Is(MonitorPlace monitor, int cornerLeft, int cornerTop) =>
        IsAttached && Rotation == NotRotated && monitor.RotationDeg == 0
        && string.Equals(Device, monitor.Device, StringComparison.Ordinal)
        && (Left - cornerLeft, Top - cornerTop, Right - Left, Bottom - Top)
            == (monitor.Edges.Left, monitor.Edges.Top, monitor.Edges.Width, monitor.Edges.Height);
}
#endif
