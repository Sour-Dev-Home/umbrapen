#if DEBUG
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Where the sign belongs at any moment: at its place, under the mouse that drags it, or on its way to the nearer edge.
/// All in Windows' pixels. Whether it was the mouse, <see cref="MirrorSign"/> asks before it calls this.
/// </summary>
/// <param name="place">Where it stands at first.</param>
internal sealed class SignMove(SignPlace place)
{
    private (int X, int Y) _pressedAt;
    private (int X, int Y) _dragDistance;

    // From the sign's corner to the pointer, when the mouse was pressed.
    private (int X, int Y) _grip;

    // The corner under the mouse, while it is dragged.
    private (int X, int Y)? _dragged;
    private (int X, int Y) _glidesFrom;
    private long _glidesSinceUs;
    private long _glideUs;

    /// <summary>Where it stands, or stood before the drag.</summary>
    public SignPlace Place { get; private set; } = place;

    /// <summary>Whether the mouse was pressed on it and not let go.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>Whether it is on its way to its place.</summary>
    public bool IsGliding { get; private set; }

    /// <param name="pointer">Where the mouse was pressed.</param>
    /// <param name="corner">The sign's upper left corner then.</param>
    /// <param name="dragDistance">How far the mouse may move in a click.</param>
    public void Press((int X, int Y) pointer, (int X, int Y) corner, (int X, int Y) dragDistance)
    {
        (IsHeld, _dragged, _pressedAt, _dragDistance) = (true, null, pointer, dragDistance);
        _grip = (pointer.X - corner.X, pointer.Y - corner.Y);
    }

    /// <summary>The mouse moved. True when the sign goes with it.</summary>
    public bool Follow((int X, int Y) pointer)
    {
        var isDrag = _dragged is not null || Math.Abs(pointer.X - _pressedAt.X) > _dragDistance.X
            || Math.Abs(pointer.Y - _pressedAt.Y) > _dragDistance.Y;
        if (!IsHeld || !isDrag)
            return false;
        _dragged = (pointer.X - _grip.X, pointer.Y - _grip.Y);
        IsGliding = false;
        return true;
    }

    /// <summary>The mouse was let go, or taken away. True when that gave the sign a new place.</summary>
    /// <param name="room">Null when Windows doesn't say: then it goes back.</param>
    /// <param name="size">The sign's size now.</param>
    /// <param name="nowUs">The time now, in microseconds.</param>
    /// <param name="glideUs">How long the way to its place takes, or 0.</param>
    public bool LetGo(PenRegion? room, SignSize size, long nowUs, long glideUs)
    {
        var dragged = _dragged;
        (IsHeld, _dragged) = (false, null);
        if (dragged is not { } corner || room is not { } all)
            return false;
        _glidesFrom = SignPlace.Inside(all, size, corner);
        Place = SignPlace.Nearest(all, _glidesFrom, size);
        (_glidesSinceUs, _glideUs, IsGliding) = (nowUs, glideUs, glideUs > 0);
        return true;
    }

    /// <summary>The sign's upper left corner now, with all of it inside whenever it fits.</summary>
    public (int X, int Y) CornerIn(PenRegion room, SignSize size, long nowUs)
    {
        if (_dragged is { } corner)
            return SignPlace.Inside(room, size, corner);
        var end = Place.CornerIn(room, size);
        IsGliding &= nowUs - _glidesSinceUs < _glideUs;
        if (!IsGliding)
            return end;
        var part = Eased((double)(nowUs - _glidesSinceUs) / _glideUs);
        return SignPlace.Inside(room, size, (Between(_glidesFrom.X, end.X), Between(_glidesFrom.Y, end.Y)));

        int Between(int from, int to) => (int)Math.Round(from + (part * (to - from)));
    }

    // As WPF's CubicEase in and out, which the windows use.
    private static double Eased(double part) => part < 0.5 ? 4 * part * part * part : 1 - (4 * Math.Pow(1 - part, 3));
}
#endif
