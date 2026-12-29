using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// The part of the monitor that the iPad covers now (ADR 0014, "The view"). A class, so that one reference hands all of
/// it to another thread at once.
/// </summary>
/// <param name="Number">1 to 255. Another view has another number, and a pen frame names the one it was drawn on.</param>
/// <param name="Monitor">The monitor, in pixels of the virtual screen, like the next one.</param>
/// <param name="Shown">What the iPad covers of it.</param>
public sealed record PenView(byte Number, PenRegion Monitor, PenRegion Shown)
{
    // Nothing on the PC forbids any since its switches are gone (ADR 0014). The iPad has its own.
    private const ViewFingers Allowed = ViewFingers.One | ViewFingers.Two;

    /// <summary>A tenth of the monitor's width and of its height.</summary>
    public const double MinSize = 0.1;

    /// <summary>
    /// Where a session begins: the largest part in the middle with the surface's shape, so that no strip of the surface
    /// stays empty. A shape so long that a side would be under <see cref="MinSize"/> gets that side at the least size.
    /// </summary>
    /// <param name="monitor">The monitor.</param>
    /// <param name="surface">The iPad's surface: both above 0 and finite, in any unit.</param>
    public static PenRegion Start(PenRegion monitor, (float Width, float Height) surface)
    {
        var shape = Shape(monitor, surface);
        return Centred(monitor, shape, Math.Min(shape, 1 / shape), 0.5, 0.5);
    }

    /// <summary>
    /// The part of the monitor that comes nearest to what the iPad asked for: inside it, and in the surface's shape as
    /// far as the monitor's edges allow. As good as the start is the start.
    /// </summary>
    public static PenRegion Nearest(PenRegion monitor, (float Width, float Height) surface, Message.WantedView wanted)
    {
        var (width, height) = Sides(Shape(monitor, surface), wanted.Size);
        var nearest = Part(monitor, wanted.Left, wanted.Top, width, height);
        // The iPad works the start out for itself, and 32 bits can round it to the next pixel.
        var start = Start(monitor, surface);
        return Math.Abs(nearest.Left - start.Left) <= 1 && Math.Abs(nearest.Top - start.Top) <= 1
            && Math.Abs(nearest.Width - start.Width) <= 1 && Math.Abs(nearest.Height - start.Height) <= 1
                ? start
                : nearest;
    }

    /// <summary>
    /// What a view becomes on a surface of another size. The start stays the start and the whole monitor stays whole;
    /// any other keeps its middle and its scale, as far as the monitor's edges allow.
    /// </summary>
    public static PenRegion Turned(
        PenRegion shown, PenRegion monitor, (float Width, float Height) from, (float Width, float Height) to)
    {
        if (shown == Start(monitor, from))
            return Start(monitor, to);
        if (shown == monitor)
            return monitor;
        // Pixels for one unit of the surface, now and in a view of size 1.
        var scale = Math.Max((double)shown.Width / from.Width, (double)shown.Height / from.Height);
        var most = Math.Max((double)monitor.Width / to.Width, (double)monitor.Height / to.Height);
        return Centred(
            monitor, Shape(monitor, to), scale / most,
            (shown.Left - monitor.Left + (shown.Width / 2.0)) / monitor.Width,
            (shown.Top - monitor.Top + (shown.Height / 2.0)) / monitor.Height);
    }

    /// <summary>What tells the iPad about it, in pixels from the monitor's corner.</summary>
    /// <param name="seq">The message's own number.</param>
    /// <param name="answers">The number of the last wish that was looked at, 0 for none.</param>
    public Message.ShownView ToMessage(uint seq, uint answers) => new(
        seq, Number, answers, (ushort)Monitor.Width, (ushort)Monitor.Height, Edges(Monitor), Edges(Shown), Allowed);

    private PixelEdges Edges(PenRegion part)
    {
        var (left, top) = (part.Left - Monitor.Left, part.Top - Monitor.Top);
        return new PixelEdges((ushort)left, (ushort)top, (ushort)(left + part.Width), (ushort)(top + part.Height));
    }

    // How many times wider than the monitor's shape the surface's shape is.
    private static double Shape(PenRegion monitor, (float Width, float Height) surface) =>
        (double)surface.Width / surface.Height / ((double)monitor.Width / monitor.Height);

    // A view of size 1 is the smallest one in the surface's shape that holds the whole monitor. What of it lies outside
    // the monitor isn't shown, so there it leaves strips of the surface empty.
    private static (double Width, double Height) Sides(double shape, double size)
    {
        // The size first, so that moving a view past an edge doesn't make it smaller.
        var within = Math.Clamp(size, MinSize, 1);
        return (Math.Min(1, within * Math.Max(1, shape)), Math.Min(1, within * Math.Max(1, 1 / shape)));
    }

    private static PenRegion Centred(PenRegion monitor, double shape, double size, double middleX, double middleY)
    {
        var (width, height) = Sides(shape, size);
        return Part(monitor, middleX - (width / 2), middleY - (height / 2), width, height);
    }

    // All in fractions of the monitor, inside which it is moved.
    private static PenRegion Part(PenRegion monitor, double left, double top, double width, double height)
    {
        var (fromX, wide) = Along(left, width, monitor.Width);
        var (fromY, high) = Along(top, height, monitor.Height);
        return new PenRegion(monitor.Left + fromX, monitor.Top + fromY, wide, high);

        // Kept inside as a double: a wish can be far outside what an int holds.
        static (int From, int Pixels) Along(double from, double size, int of)
        {
            var pixels = Math.Max(1, (int)Math.Round(of * size));
            return ((int)Math.Clamp(Math.Round(from * of), 0, of - pixels), pixels);
        }
    }
}
