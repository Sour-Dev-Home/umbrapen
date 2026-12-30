using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// Lets the pen hover for a moment before some touches. Krita loses a stroke that begins on its canvas after a tap on one
/// of its panels, unless the pen hovered there first (ADR 0014, "The hover before a touch"). What comes meanwhile waits
/// in order, and only the owner's lock guards it: nobody sleeps.
/// </summary>
public sealed partial class StrokeFollower
{
    // The shortest hover that worked was 8 ms, tried once; 16 ms worked once too. This is measured from after the hover,
    // and the touch can only come later than this, never sooner.
    private const long LeadUs = 16_000;

    // A touch that waited lasts as long as on the glass, but no longer than this for a lift that came early: nobody knows
    // whether programs take a touch that lifts in the same instant.
    private const long ShortestTouchUs = 16_000;

    // A touch that waits and all that came after it, or, once that touch is out, its lift and what came after that.
    private readonly List<Held> _held = [];
    private long _heldUntilUs;

    // The touch that waited and is still down: when it began on the client's clock, and when it went out on ours.
    private (ulong SampleUs, long OutUs)? _sentTouch;

    private bool _isLetGo;

    /// <summary>
    /// When the touch that waits, or its lift, may go out, on the agent's clock, or null when nothing waits.
    /// </summary>
    public long? HeldUntilUs => _held.Count > 0 ? _heldUntilUs : null;

    /// <summary>Takes the pen away for good, with its sink. Nothing that waits goes out.</summary>
    public void LetGo()
    {
        var dropped = TakeHeld();
        (_awaitsDown, _isLetGo) = (true, true);
        try
        {
            sink.Dispose();
        }
        finally
        {
            NoteDropped(dropped, StrokeLoss.AfterInterruption);
        }
    }

    /// <summary>Whether this sample can't go out now. Then <see cref="HeldUntilUs"/> says when.</summary>
    private bool MustWait(in Held next, AreaMapper mapper) =>
        _held.Count > 0 || BeginsToWait(next, mapper) || LiftsTooSoon(next);

    /// <summary>
    /// Whether this sample begins a touch that must wait. Then the pen hovers at its place now, and the stroke counts as
    /// open.
    /// </summary>
    private bool BeginsToWait(in Held next, AreaMapper mapper)
    {
        if (clock is null || !BeginsTouch(next))
            return false;
        var place = mapper.Map(next.Sample.X, next.Sample.Y);
        var nowUs = clock.NowMicros;
        var hoversSinceUs = HoversNearSince(place);
        if (GoesOn(place, nowUs) || nowUs - hoversSinceUs >= LeadUs)
            return false;

        _awaitsDown = false;
        _isOpenForTaps = true;
        var hover = WithTool(At(next.Sample, PenContact.Hover, mapper));
        // The other tool gets a pen of its own, which hasn't hovered yet.
        if (((hover.Buttons ^ _pen.Buttons) & PenButtons.Eraser) != 0)
            hoversSinceUs = null;
        // Windows took something for this touch, as for one that is too light to draw.
        if (Move(hover))
            LastContactUs = _lastFrameUs;
        _heldUntilUs = (hoversSinceUs ?? clock.NowMicros) + LeadUs;
        return true;
    }

    private bool BeginsTouch(in Held next) =>
        _pen.Contact != PenContact.Contact && next.Draws && !_strokeEnded
        && (next.Sample.Phase == PenPhase.Down || (next.Sample.Phase == PenPhase.Move && !_awaitsDown));

    /// <summary>Whether this sample would end a touch that waited before it lasted long enough.</summary>
    private bool LiftsTooSoon(in Held next)
    {
        if (_sentTouch is not { } touch || (next.Draws && next.Sample.Phase is PenPhase.Down or PenPhase.Move))
            return false;
        // The client chooses its clock: only the difference counts, within limits.
        var lengthUs = Math.Clamp(unchecked((long)(next.Sample.TimeUs - touch.SampleUs)), 0, ShortestTouchUs);
        if (clock!.NowMicros >= touch.OutUs + lengthUs)
            return false;
        _heldUntilUs = touch.OutUs + lengthUs;
        return true;
    }

    private void SendHeldWhenDue()
    {
        if (_held.Count > 0 && clock!.NowMicros >= _heldUntilUs)
            SendHeld();
    }

    /// <summary>
    /// Sends the touch that waits and all that came after it, unless it may not touch any more. A lift that would come
    /// too soon stays, with what follows it.
    /// </summary>
    /// <param name="isPushed">Whether a new stroke needs the pen, so that nothing may stay.</param>
    private void SendHeld(bool isPushed = false)
    {
        var sent = 0;
        try
        {
            for (; sent < _held.Count; sent++)
            {
                var next = _held[sent];
                var begins = BeginsTouch(next);
                if (begins && !MayStillTouch(next, sent))
                    return;
                if (!isPushed && LiftsTooSoon(next))
                    break;
                Take(next, _mapper!);
                if (begins && _pen.Contact == PenContact.Contact)
                    _sentTouch = (next.Sample.TimeUs, clock!.NowMicros);
            }
        }
        catch
        {
            // The list is empty already when it was the record that failed.
            _held.RemoveRange(0, Math.Min(sent, _held.Count));
            var dropped = TakeHeld();
            // Its end may have been among them.
            if (_pen.Contact == PenContact.Contact)
                _owed ??= PenContact.Hover;
            NoteDropped(dropped, StrokeLoss.WindowsRefused);
            throw;
        }

        _held.RemoveRange(0, sent);
    }

    /// <summary>Asked right before a touch that waited goes out. If not, it and what follows are dropped.</summary>
    private bool MayStillTouch(in Held next, int sent)
    {
        // Nobody came in time, as after a sleep. A pen whose frames stopped for so long is raised too.
        if (clock!.NowMicros - next.NowUs >= ContactTimeoutUs)
        {
            _held.RemoveRange(0, sent);
            NoteDropped(TakeHeld(), StrokeLoss.TooOld);
            return false;
        }

        if (mayTouch?.Invoke() != false)
            return true;
        _held.RemoveRange(0, sent);
        Interrupt(StrokeLoss.PenWaits);
        return false;
    }

    /// <summary>Empties the list, so that nothing of it can go out. The caller says afterwards that it was dropped.</summary>
    private Held[] TakeHeld()
    {
        if (_held.Count == 0)
            return [];
        Held[] dropped = [.. _held];
        _held.Clear();
        if (dropped.Any(held => held.Sample.Phase is PenPhase.Up or PenPhase.Cancel))
            (_strokeEnded, _isOpenForTaps) = (true, false);
        return dropped;
    }

    private void NoteDropped(Held[] dropped, StrokeLoss why)
    {
        foreach (var held in dropped)
            NoteDropped(held, why);
    }

    // For the record of lost strokes (StrokeFollower.Watching.cs).
    partial void NoteWaiting(in Held held);

    partial void NoteDropped(in Held held, StrokeLoss why);

    /// <summary>A sample that arrived, whether it is hard enough to draw, and what its owner wants to hear about it.</summary>
    private readonly record struct Held(
        Message.PenFrame Frame, PenSample Sample, bool Draws, long NowUs, Action<ulong, bool>? Injected);
}
