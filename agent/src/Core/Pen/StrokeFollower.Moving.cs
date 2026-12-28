using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>Turns a sample into a state of the pen, and gives it to the sink.</summary>
public sealed partial class StrokeFollower
{
    // What a change of tool costs on top: the sink replaces the pen's device for it. Charged once it happens, so later
    // frames wait for it.
    private const long ToolChangeCostUs = 20 * SampleCostUs;

    // The tool the sink was last given. It outlives the session, as the sink's device does.
    private PenButtons? _shownTool;

    // What the sink last took. It changes only after the sink accepted it.
    private PenState _pen;

    // A raise or lift that failed, done before anything else.
    private PenContact? _owed;

    // The client's own feel is already in the pressure (ADR 0017).
    private PressureCurve Curve => _hasOwnFeel ? PressureCurve.Normal : _inUse.Curve;

    // A client with its own feel says "too light to draw" with 0. Without it, 0 is a touch whose pressure is unknown.
    private bool Draws(float pressure01) => _hasOwnFeel ? pressure01 > 0 : _inUse.Curve.Draws(pressure01);

    private static uint Pressure(float pressure01, in PressureCurve curve)
    {
        var units = (uint)MathF.Round(curve.Apply(pressure01) * PenState.MaxPressure);
        // A touch that has pressure never rounds to none: programs would draw nothing for it.
        return units == 0 && pressure01 > 0 ? 1 : units;
    }

    private static PenState At(in PenSample sample, PenContact contact, AreaMapper mapper, in PressureCurve curve)
    {
        var (x, y) = mapper.Map(sample.X, sample.Y);
        var (tiltX, tiltY) = PenTilt.FromAngles(sample.AltitudeRad, sample.AzimuthRad);
        var pressure = contact == PenContact.Contact ? Pressure(sample.Pressure01, curve) : 0;
        // Not HasFlag, which allocates on every sample in a build without optimisation.
        var buttons = ((sample.Traits & SampleTraits.Barrel) != 0 ? PenButtons.Barrel : PenButtons.None)
            | ((sample.Traits & SampleTraits.Eraser) != 0 ? PenButtons.Eraser : PenButtons.None);
        return new PenState(x, y, pressure, tiltX, tiltY, contact, buttons);
    }

    // A stroke keeps the tool it began with (ADR 0014). The barrel stays as each sample says.
    private PenState WithTool(in PenState state)
    {
        _tool ??= state.Buttons & PenButtons.Eraser;
        return state with { Buttons = (state.Buttons & ~PenButtons.Eraser) | _tool.Value };
    }

    private void Settle()
    {
        if (_owed == PenContact.OutOfRange)
            Leave();
        else if (_owed == PenContact.Hover)
            Raise();
    }

    /// <summary>Ends a contact where it is. The pen stays in range.</summary>
    private bool Raise()
    {
        if (_pen.Contact != PenContact.Contact)
            return false;
        _owed = PenContact.Hover;
        var taken = Move(_pen with { Contact = PenContact.Hover, Pressure = 0 });
        _owed = null;
        return taken;
    }

    private bool Leave()
    {
        if (_pen.Contact == PenContact.OutOfRange)
            return false;
        _owed = PenContact.OutOfRange;
        var taken = sink.Lift();
        NotePlace(_pen, default);
        _pen = default;
        _owed = null;
        return taken;
    }

    /// <summary>A refusal changes nothing here: the sink ends a contact it can't move by itself.</summary>
    private bool Move(in PenState state)
    {
        // The pen leaves before the other tool appears: whether programs need that is unverified (ADR 0014). A lift
        // that throws is owed, so the other tool never touches before it.
        if (_pen.Contact != PenContact.OutOfRange && ((state.Buttons ^ _pen.Buttons) & PenButtons.Eraser) != 0)
            Leave();
        var tool = state.Buttons & PenButtons.Eraser;
        if (_shownTool is { } shown && shown != tool)
            _paidUntilUs += ToolChangeCostUs;
        _shownTool = tool;
        var taken = sink.Apply(state);
        NotePlace(_pen, state);
        _pen = state;
        return taken;
    }
}
