namespace Umbrapen.Core.Pen;

/// <summary>The part of the virtual screen the pen may touch, in pixels. Right and bottom are outside it.</summary>
public readonly record struct PenRegion
{
    public PenRegion(int left, int top, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        (Left, Top, Width, Height) = (left, top, width, height);
    }

    public int Left { get; }

    public int Top { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Whether every pixel of the other region is also one of this.</summary>
    public bool Contains(PenRegion other) =>
        other.Left >= Left && other.Top >= Top
        && (long)other.Left + other.Width <= (long)Left + Width
        && (long)other.Top + other.Height <= (long)Top + Height;

    /// <summary>The nearest pixel inside the region.</summary>
    public (int X, int Y) Limit(int x, int y) =>
        (Math.Clamp(x, Left, Left + Width - 1), Math.Clamp(y, Top, Top + Height - 1));
}
