using Umbrapen.Core.Pen;

namespace Umbrapen.Injection;

/// <summary>
/// Turns pen states into the order of inputs Windows accepts. Pure, so it is tested without injecting. Microsoft
/// documents the order for touch only (raw-sources/ms-pointer-flags-and-injection-sequence.md); PenTest showed that it
/// works for a pen (docs/reference/target-apps.md).
/// </summary>
internal sealed class PenSequence(PenRegion region)
{
    private PenContact _contact = PenContact.OutOfRange;
    private PenFrame _last;

    /// <summary>
    /// The input that brings the pen to this state, or false when there is nothing to send. Call
    /// <see cref="Accept"/> once Windows has taken it.
    /// </summary>
    public bool TryNext(in PenState state, out PenFrame frame)
    {
        frame = default;
        if (_contact == PenContact.OutOfRange && state.Contact == PenContact.OutOfRange)
            return false;

        frame = state.Contact == PenContact.Contact ? Touching(state) : NotTouching(state);
        return true;
    }

    /// <summary>Whether this state puts the eraser down, rather than moving or lifting it.</summary>
    public bool StartsErasing(in PenState state) =>
        state.Contact == PenContact.Contact && _contact != PenContact.Contact
        && (state.Buttons & PenButtons.Eraser) != 0;

    /// <summary>Records what Windows took, so that the pen is only ever raised from where it really is.</summary>
    public void Accept(in PenFrame frame)
    {
        _last = frame;
        _contact = frame.Flags.HasFlag(PointerFlags.InContact) ? PenContact.Contact
            : frame.Flags.HasFlag(PointerFlags.InRange) ? PenContact.Hover
            : PenContact.OutOfRange;
    }

    /// <summary>Forgets the pen, once its device is gone.</summary>
    public void Reset() => _contact = PenContact.OutOfRange;

    private PenFrame Touching(in PenState state)
    {
        var step = _contact == PenContact.Contact ? PointerFlags.Update : PointerFlags.Down;
        var flags = PointerFlags.InRange | PointerFlags.InContact | step;
        return At(state, flags) with { Pressure = Math.Min(state.Pressure, PenState.MaxPressure) };
    }

    private PenFrame NotTouching(in PenState state)
    {
        var inRange = state.Contact == PenContact.Hover ? PointerFlags.InRange : PointerFlags.None;
        // Windows refuses to end a contact, and cancels it, anywhere but where the contact last was.
        if (_contact == PenContact.Contact)
            return _last with { Flags = inRange | PointerFlags.Up, Pressure = 0 };
        // A pen that leaves has no position of its own.
        return state.Contact == PenContact.OutOfRange
            ? _last with { Flags = PointerFlags.Update }
            : At(state, inRange | PointerFlags.Update);
    }

    private PenFrame At(in PenState state, PointerFlags flags)
    {
        var (x, y) = region.Limit(state.X, state.Y);
        return new PenFrame(
            flags, x, y, 0, LimitTilt(state.TiltXDeg), LimitTilt(state.TiltYDeg), Buttons(state));
    }

    private static int LimitTilt(int tiltDeg) => Math.Clamp(tiltDeg, -PenState.MaxTiltDeg, PenState.MaxTiltDeg);

    private static PenFlags Buttons(in PenState state)
    {
        var flags = (state.Buttons & PenButtons.Barrel) != 0 ? PenFlags.Barrel : PenFlags.None;
        if ((state.Buttons & PenButtons.Eraser) != 0)
        {
            // Microsoft doesn't say when each applies. Measured: docs/reference/target-apps.md.
            flags |= state.Contact == PenContact.Contact ? PenFlags.Eraser : PenFlags.Inverted;
        }

        return flags;
    }
}
