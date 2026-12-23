namespace Umbrapen.Core.Pen;

/// <summary>
/// The part of the monitor that the iPad covers, as fractions of the monitor's width and height, so that it stays the
/// same part at another resolution.
/// </summary>
public readonly record struct DrawingArea(double Left, double Top, double Width, double Height)
{
    /// <summary>A quarter of the monitor's width and of its height. Smaller, and a shaking hand shows.</summary>
    public const double MinSize = 0.25;

    // Sums of fractions are off by a few millionths of a millionth.
    private const double Slack = 1e-9;

    // Keeps the numbers in the settings file and on the screen short.
    private const int Decimals = 6;

    public static DrawingArea Whole { get; } = new(0, 0, 1, 1);

    /// <summary>Whether it is large enough and lies on the monitor. False for NaN and infinity.</summary>
    public bool IsValid =>
        Left >= 0 && Top >= 0 && Width >= MinSize - Slack && Height >= MinSize - Slack
        && Left + Width <= 1 + Slack && Top + Height <= 1 + Slack;

    /// <summary>A part in the middle, with this fraction of the monitor's width and of its height.</summary>
    public static DrawingArea Centred(double size)
    {
        var side = Math.Clamp(size, MinSize, 1);
        return new DrawingArea((1 - side) / 2, (1 - side) / 2, side, side);
    }

    /// <summary>
    /// The largest part in the middle with the surface's shape on a monitor of this size, so that
    /// <see cref="AreaMapper"/> uses the whole surface. A shape so long that a side would be under
    /// <see cref="MinSize"/> gets that side at the least size, and leaves strips of the surface unused.
    /// </summary>
    /// <param name="surfaceWidth">Above 0 and finite, in any unit.</param>
    /// <param name="surfaceHeight">Above 0 and finite, in the same unit.</param>
    /// <param name="monitorWidth">In pixels, above 0.</param>
    /// <param name="monitorHeight">In pixels, above 0.</param>
    public static DrawingArea Filling(
        double surfaceWidth, double surfaceHeight, int monitorWidth, int monitorHeight)
    {
        // How many times wider than the monitor's shape the surface's shape is.
        var shape = surfaceWidth / surfaceHeight / ((double)monitorWidth / monitorHeight);
        var width = Round(Math.Clamp(shape, MinSize, 1));
        var height = Round(Math.Clamp(1 / shape, MinSize, 1));
        return new DrawingArea(Round((1 - width) / 2), Round((1 - height) / 2), width, height);
    }

    /// <summary>The pixels of this part of the monitor. Meant for a valid area.</summary>
    public PenRegion Within(PenRegion monitor)
    {
        var (left, width) = Pixels(Left, Width, monitor.Width);
        var (top, height) = Pixels(Top, Height, monitor.Height);
        return new PenRegion(monitor.Left + left, monitor.Top + top, width, height);
    }

    /// <summary>The same size somewhere else, as far as the monitor's edges allow.</summary>
    public DrawingArea Moved(double right, double down) => this with
    {
        Left = Round(Math.Clamp(Left + right, 0, Math.Max(0, 1 - Width))),
        Top = Round(Math.Clamp(Top + down, 0, Math.Max(0, 1 - Height))),
    };

    /// <summary>
    /// The same proportions, this many times as wide and as high, with the edges named here staying where they are. It
    /// stops at the monitor's edges, and where it would get too small.
    /// </summary>
    public DrawingArea Scaled(double factor, bool keepsRight, bool keepsBottom)
    {
        var (roomX, roomY) = (keepsRight ? Left + Width : 1 - Left, keepsBottom ? Top + Height : 1 - Top);
        var largest = Math.Min(roomX / Width, roomY / Height);
        var scale = Math.Clamp(factor, Math.Min(MinSize / Math.Min(Width, Height), largest), largest);
        var width = Math.Min(Round(Width * scale), roomX);
        var height = Math.Min(Round(Height * scale), roomY);
        return new DrawingArea(
            keepsRight ? Math.Clamp(Round(Left + Width - width), 0, 1 - width) : Left,
            keepsBottom ? Math.Clamp(Round(Top + Height - height), 0, 1 - height) : Top,
            width,
            height);
    }

    /// <summary>
    /// One corner pulled by this much, positive to the right and down, with the opposite corner staying. The
    /// proportions stay, so the corner goes to the point on its diagonal nearest to where it was pulled.
    /// </summary>
    public DrawingArea CornerPulled(bool isLeft, bool isTop, double right, double down)
    {
        var (outX, outY) = (isLeft ? -right : right, isTop ? -down : down);
        var factor = 1 + (((outX * Width) + (outY * Height)) / ((Width * Width) + (Height * Height)));
        return Scaled(factor, keepsRight: isLeft, keepsBottom: isTop);
    }

    private static double Round(double value) => Math.Round(value, Decimals);

    // Both edges are rounded and then subtracted, so an area that ends at the monitor's edge reaches its last pixel.
    private static (int From, int Size) Pixels(double from, double size, int of)
    {
        var start = Math.Clamp((int)Math.Round(from * of), 0, of - 1);
        var end = Math.Clamp((int)Math.Round((from + size) * of), start + 1, of);
        return (start, end - start);
    }
}
