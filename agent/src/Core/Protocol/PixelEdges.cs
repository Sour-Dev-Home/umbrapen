namespace Umbrapen.Core.Protocol;

/// <summary>A part of the monitor by its edges, in the monitor's pixels. Right and bottom are outside it.</summary>
public readonly record struct PixelEdges(ushort Left, ushort Top, ushort Right, ushort Bottom)
{
    /// <summary>Whether it holds at least one pixel and none from outside the other.</summary>
    public bool IsWithin(in PixelEdges other) =>
        Left >= other.Left && Left < Right && Right <= other.Right
        && Top >= other.Top && Top < Bottom && Bottom <= other.Bottom;
}
