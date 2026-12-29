#if DEBUG
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>Where the user wants the sign.</summary>
/// <param name="IsAtBottom">At the bottom edge of the room, or at the top one.</param>
/// <param name="Along">
/// How much of the width that the open sign leaves free is on its left, 0 to 1. So every place is inside on any monitor.
/// </param>
internal readonly record struct SignPlace(bool IsAtBottom, double Along)
{
    private const double Half = 0.5;

    /// <summary>For who never moved it.</summary>
    public static readonly SignPlace Middle = new(false, Half);

    /// <summary>
    /// Which end stays where it is when the size changes, and has "Stop": the right one here, otherwise the left one. So
    /// the button never leaves a pointer that is on it, and the sign has room to grow.
    /// </summary>
    public bool KeepsRightEnd => Along >= Half;

    /// <summary>The sign's upper left corner, with all of it inside whenever it fits.</summary>
    public (int X, int Y) CornerIn(PenRegion room, SignSize size)
    {
        var open = Math.Max(size.OpenWidth, size.Width);
        var x = room.Left + (int)Math.Round(Along * Math.Max(0, room.Width - open));
        return Inside(
            room, size, (KeepsRightEnd ? x + open - size.Width : x, IsAtBottom ? room.Top + room.Height : room.Top));
    }

    /// <summary>The place at the nearer of the two edges for a sign that was let go of here.</summary>
    public static SignPlace Nearest(PenRegion room, (int X, int Y) corner, SignSize size)
    {
        var isAtBottom = (2L * (corner.Y - room.Top)) + size.Height > room.Height;
        var open = Math.Max(size.OpenWidth, size.Width);
        double free = room.Width - open;
        if (free <= 0)
            return new(isAtBottom, Half);
        // The small one is either the left or the right end of the open one.
        var left = Math.Clamp((corner.X - room.Left) / free, 0, 1);
        var right = Math.Clamp((corner.X + size.Width - open - room.Left) / free, Half, 1);
        return new(isAtBottom, left < Half ? left : right);
    }

    /// <summary>The nearest corner to this one that leaves all of the sign inside, or its beginning if it doesn't fit.</summary>
    public static (int X, int Y) Inside(PenRegion room, SignSize size, (int X, int Y) corner) => (
        Math.Clamp(corner.X, room.Left, Math.Max(room.Left, room.Left + room.Width - size.Width)),
        Math.Clamp(corner.Y, room.Top, Math.Max(room.Top, room.Top + room.Height - size.Height)));
}
#endif
