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
    /// rotation, and the same area. Not a smaller one inside it either, which is chosen on the PC like any other. The
    /// view that two fingers move is no part of this: it never leaves the area. Null, when nobody knows, is a no.
    /// </summary>
    public bool Covers(MirrorScope? now) => now == this;

    /// <summary>The area in a picture of the monitor, whose pixels count from the monitor's own corner.</summary>
    public PenRegion Cut =>
        new(Area.Left - Monitor.Edges.Left, Area.Top - Monitor.Edges.Top, Area.Width, Area.Height);

    /// <summary>What a picture may show now: the view, or all of the area when the view isn't known or isn't in it.</summary>
    public (byte Number, PenRegion Part) Shown(PenView? view) =>
        view is not null && Area.Contains(view.Shown) ? (view.Number, view.Shown) : ((byte)0, Area);

    /// <summary>The header of a picture of this part of the monitor.</summary>
    public PictureHeader Header(byte view, PenRegion part, ushort width, ushort height)
    {
        var all = Monitor.Edges;
        return new PictureHeader(
            view, width, height,
            Fraction(part.Left - all.Left, all.Width), Fraction(part.Top - all.Top, all.Height),
            Fraction(part.Left - all.Left + part.Width, all.Width),
            Fraction(part.Top - all.Top + part.Height, all.Height));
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
