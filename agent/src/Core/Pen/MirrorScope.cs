#if DEBUG
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// What the user agrees to when an iPad may see the screen: one drawing area on one monitor, as it is at that moment
/// (ADR 0016, "The picture and the pen stay together"). In development builds only, as mirroring is.
/// </summary>
/// <param name="Monitor">The monitor.</param>
/// <param name="Area">The pixels of the drawing area, counted as the monitor's edges are.</param>
public readonly record struct MirrorScope(MonitorPlace Monitor, PenRegion Area)
{
    /// <summary>
    /// What the pen can reach now, or null when that can't be shown: a rotated monitor, or one that isn't where the
    /// pen's own monitor was when Umbrapen started.
    /// </summary>
    public static MirrorScope? Of(MonitorPlace monitor, PenRegion penMonitor, DrawingArea area) =>
        monitor.RotationDeg == 0 && monitor.Edges == penMonitor
            ? new MirrorScope(monitor, area.Within(penMonitor))
            : null;

    /// <summary>
    /// Whether this agreement still covers what the pen can reach now: the same monitor in the same place, size and
    /// rotation, and the same area. Not a smaller one inside it either: the pictures would go on showing the agreed one,
    /// until they carry a view's number (ADR 0016, step 5). Null, when nobody knows, is a no.
    /// </summary>
    public bool Covers(MirrorScope? now) => now == this;

    /// <summary>The area in a picture of the monitor, whose pixels count from the monitor's own corner.</summary>
    public PenRegion Cut =>
        new(Area.Left - Monitor.Edges.Left, Area.Top - Monitor.Edges.Top, Area.Width, Area.Height);

    /// <summary>The header of a picture of this area.</summary>
    public PictureHeader Header(byte view, ushort width, ushort height)
    {
        var (all, area) = (Monitor.Edges, Area);
        return new PictureHeader(
            view, width, height,
            Fraction(area.Left - all.Left, all.Width), Fraction(area.Top - all.Top, all.Height),
            Fraction(area.Left - all.Left + area.Width, all.Width),
            Fraction(area.Top - all.Top + area.Height, all.Height));
    }

    /// <summary>Whether a picture shows nothing from outside the area, by its header. False for NaN.</summary>
    public bool Holds(in PictureHeader picture)
    {
        var (all, area) = (Monitor.Edges, Area);
        // To the nearest pixel: a fraction of 32 bits isn't exact.
        return Math.Round((double)picture.Left * all.Width) >= area.Left - all.Left
            && Math.Round((double)picture.Top * all.Height) >= area.Top - all.Top
            && Math.Round((double)picture.Right * all.Width) <= area.Left - all.Left + area.Width
            && Math.Round((double)picture.Bottom * all.Height) <= area.Top - all.Top + area.Height;
    }

    private static float Fraction(int pixels, int of) => (float)((double)pixels / of);
}
#endif
