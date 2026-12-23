using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// The part of the drawing area that the iPad covers now (ADR 0014, "Two fingers: the view"). A class, so that one
/// reference hands all of it to another thread at once.
/// </summary>
/// <param name="Number">1 to 255. Another view has another number, and a pen frame names the one it was drawn on.</param>
/// <param name="Monitor">The monitor, in pixels of the virtual screen, like the two below.</param>
/// <param name="Area">The drawing area that the user chose on the PC.</param>
/// <param name="Shown">What the iPad covers of it: all of it, unless two fingers moved the view.</param>
public sealed record PenView(byte Number, PenRegion Monitor, PenRegion Area, PenRegion Shown)
{
    /// <summary>A tenth of the drawing area's width and of its height.</summary>
    public const double MinSize = 0.1;

    /// <summary>The part of the area that comes nearest to what the iPad asked for: inside it, and in its shape.</summary>
    public static PenRegion Nearest(PenRegion area, Message.WantedView wanted)
    {
        // The size first, so that moving a view past an edge doesn't make it smaller.
        var size = Math.Clamp(wanted.Size, MinSize, 1);
        var (left, width) = Along(wanted.Left, size, area.Width);
        var (top, height) = Along(wanted.Top, size, area.Height);
        return new PenRegion(area.Left + left, area.Top + top, width, height);
    }

    /// <summary>What tells the iPad about it, in pixels from the monitor's corner.</summary>
    /// <param name="seq">The message's own number.</param>
    /// <param name="answers">The number of the last wish that was looked at, 0 for none.</param>
    public Message.ShownView ToMessage(uint seq, uint answers) =>
        new(seq, Number, answers, (ushort)Monitor.Width, (ushort)Monitor.Height, Edges(Area), Edges(Shown));

    private PixelEdges Edges(PenRegion part)
    {
        var (left, top) = (part.Left - Monitor.Left, part.Top - Monitor.Top);
        return new PixelEdges((ushort)left, (ushort)top, (ushort)(left + part.Width), (ushort)(top + part.Height));
    }

    // Kept inside as a double: a wish can be far outside what an int holds.
    private static (int From, int Pixels) Along(double from, double size, int of)
    {
        var pixels = Math.Max(1, (int)Math.Round(of * size));
        return ((int)Math.Clamp(Math.Round(from * of), 0, of - pixels), pixels);
    }
}
