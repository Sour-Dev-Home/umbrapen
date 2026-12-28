namespace Umbrapen.Core.Pen;

/// <summary>
/// Which touches must hover first: those that may come from a panel of the program, which the agent can't know (ADR
/// 0014, "The hover before a touch").
/// </summary>
public sealed partial class StrokeFollower
{
    // From one lift to the next touch: no hand gets from a panel to the canvas in this time, and quick taps do.
    private const long QuickUs = 200_000;

    // Up to this a touch near the last one is the same writing. Later it may be a panel right beside the drawing.
    private const long PauseUs = 1_000_000;

    // Near is this part of the longer side that the iPad covers, so about a centimetre on the iPad at any zoom.
    private const int NearPart = 20;

    // How far a hover may be from the touch: tried with one that came from 40 px beside it.
    private const int HoverNearPx = 40;

    // On the monitor. They outlive the session, as the program that was touched does.
    private (int X, int Y) _touchBegan;
    private ((int X, int Y) Began, (int X, int Y) Ended, long EndedUs)? _lastTouch;

    // Where the pen began to hover, and since when it hasn't gone far from there.
    private (int X, int Y, long SinceUs)? _hover;

    /// <summary>
    /// Whether a touch belongs to what the hand was doing. The first one of all does too: only a touch of this pen on a
    /// panel can cost the next stroke.
    /// </summary>
    private bool GoesOn((int X, int Y) place, long nowUs)
    {
        if (_lastTouch is not { } last)
            return true;
        var sinceUs = nowUs - last.EndedUs;
        if (sinceUs < QuickUs)
            return true;
        if (sinceUs >= PauseUs || _view is not { } view)
            return false;
        // The beginning too: in hatching the next line begins beside it.
        var near = Math.Max(view.Shown.Width, view.Shown.Height) / NearPart;
        return IsWithin(near, place, last.Ended) || IsWithin(near, place, last.Began);
    }

    /// <summary>Since when the pen has hovered near this place, or null when it doesn't.</summary>
    private long? HoversNearSince((int X, int Y) place) =>
        _hover is { } hover
        && (IsWithin(HoverNearPx, place, (hover.X, hover.Y)) || IsWithin(HoverNearPx, place, (_pen.X, _pen.Y)))
            ? hover.SinceUs
            : null;

    private static bool IsWithin(int distance, (int X, int Y) a, (int X, int Y) b)
    {
        var (x, y) = ((long)a.X - b.X, (long)a.Y - b.Y);
        return (x * x) + (y * y) <= (long)distance * distance;
    }

    /// <summary>Remembers where the pen last touched and hovers. Called after each change that the sink took.</summary>
    private void NotePlace(in PenState before, in PenState now)
    {
        if (clock is null)
            return;
        var touches = now.Contact == PenContact.Contact;
        if (!touches)
            _sentTouch = null;
        if (before.Contact == PenContact.Contact && !touches)
            _lastTouch = (_touchBegan, (before.X, before.Y), clock.NowMicros);
        else if (before.Contact != PenContact.Contact && touches)
            _touchBegan = (now.X, now.Y);

        // Only from where it began, so that a pen on its way never counts as resting.
        if (now.Contact != PenContact.Hover)
            _hover = null;
        else if (_hover is not { } hover || !IsWithin(HoverNearPx, (hover.X, hover.Y), (now.X, now.Y)))
            _hover = (now.X, now.Y, clock.NowMicros);
    }
}
