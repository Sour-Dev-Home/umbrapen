#if DEBUG
namespace Umbrapen.Core.Pen;

/// <summary>
/// A monitor as Windows has it at one moment: its name for the screen, where it lies among the monitors, how large and
/// how it is turned. Two that are equal are the same monitor in the same mode, as far as mirroring can tell (ADR 0016).
/// </summary>
/// <param name="Device">Windows' name for it, such as <c>\\.\DISPLAY1</c>.</param>
/// <param name="Edges">In pixels, counted as the pen's are: from the corner of all monitors together.</param>
/// <param name="RotationDeg">0, 90, 180 or 270.</param>
public readonly record struct MonitorPlace(string Device, PenRegion Edges, int RotationDeg);
#endif
