using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// Follows one session's pen frames and moves the pen (spec-v0 §4). Frames can be lost, late or repeated; the pen is
/// raised when they stop. Not safe to use from several threads, except <see cref="Choose"/>: its owner takes turns.
/// </summary>
public sealed partial class StrokeFollower(IPenSink sink, PenRegion screen)
{
    private const long ContactTimeoutUs = 100_000;
    private const long RangeTimeoutUs = 250_000;

    // 1000 samples a second, four times the rate the client is told. The burst is what a network pause may hold back.
    // Samples, not inputs to Windows: one that begins a stroke while another is open costs three (up, hover, down).
    private const long SampleCostUs = 1_000;
    private const long BurstUs = 250_000;

    // What a change of tool costs on top: the sink replaces the pen's device for it. Charged once it happens, so later
    // frames wait for it.
    private const long ToolChangeCostUs = 20 * SampleCostUs;

    // What the user chose last, and what the stroke under way was begun with.
    private PenSettings _chosen = PenSettings.Default;
    private PenSettings _inUse = PenSettings.Default;

    private AreaMapper? _mapper;

    // Volatile, so that the pictures and the window read it without a lock. Its last number outlives the session, so that
    // nothing from an earlier one passes for this one's.
    private volatile PenView? _view;
    private byte _lastViewNumber;

    // Whether this session's client changes the pressure itself. Volatile, so that the session reads it without a lock.
    private volatile bool _hasOwnFeel;

    private (uint Seq, float Width, float Height)? _surface;
    private uint? _lastSeq;
    private ushort? _stroke;
    private bool _strokeEnded;
    private bool _isOpenForTaps;

    // When the last frame that says so arrived. Not the watchdog's, which only counts frames that are followed.
    private long _tapFrameUs;

    // The pressure as it was sent while the Pencil touches, else NaN. Volatile, so that the window reads it without a lock.
    private volatile float _pressing01 = float.NaN;

    // The tip or the eraser, as the first contact sample of the stroke under way had it.
    private PenButtons? _tool;

    // After an interruption. It outlives the session, so reconnecting doesn't continue a stroke either.
    private bool _awaitsDown;
    private long _lastFrameUs;

    // Until when the samples so far have used up the allowed rate. It outlives the session, so reconnecting gains
    // nothing.
    private long _paidUntilUs = long.MinValue;

    // The tool the sink was last given. It outlives the session, as the sink's device does.
    private PenButtons? _shownTool;

    // What the sink last took. It changes only after the sink accepted it.
    private PenState _pen;

    // A raise or lift that failed, done before anything else.
    private PenContact? _owed;

    /// <summary>
    /// When the frame was taken whose touch Windows took last, or null. A touch that isn't followed doesn't count, such
    /// as the rest of an interrupted stroke.
    /// </summary>
    public long? LastContactUs { get; private set; }

    /// <summary>
    /// What the user chose, for the strokes from the next one on. The one member that may be called from any thread
    /// at any time: it only leaves a reference, which the follower picks up between strokes.
    /// </summary>
    public void Choose(PenSettings settings) => Volatile.Write(ref _chosen, settings);

    /// <summary>
    /// How hard the Pencil presses now, 0..1 as it sends it, or null when it doesn't touch. From any thread. It
    /// is shown, and mirroring's pictures of the whole monitor wait while it isn't null.
    /// </summary>
    public float? Pressing01 => _pressing01 is var pressing && float.IsNaN(pressing) ? null : pressing;

    /// <summary>What the iPad covers now, or null before its surface is known. From any thread.</summary>
    public PenView? View => _view;

    /// <summary>
    /// The curve the user chose, for a client that applies its own pen feel, or null when the pressure goes through it
    /// here. From any thread.
    /// </summary>
    public PressureCurve? CurveForClient => _hasOwnFeel ? Volatile.Read(ref _chosen).Curve : null;

    /// <summary>Moves the view, as near to the wish as the monitor allows.</summary>
    public void ShowView(Message.WantedView wanted, long nowUs)
    {
        Settle();
        if (_surface is { } surface && _inUse.Fingers != ViewFingers.None && !IsStrokeOpen(nowUs))
            Show(PenView.Nearest(screen, (surface.Width, surface.Height), wanted));
    }

    /// <summary>
    /// Whether a finger tap must be ignored (spec-v0 §4.7): the pen touches, a raise is owed, or a contact was last
    /// heard of less than 250 ms ago, followed or not yet followable. When a stroke can go on is decided elsewhere.
    /// </summary>
    public bool IsStrokeOpen(long nowUs) => _pen.Contact == PenContact.Contact || _owed == PenContact.Hover
        || (_isOpenForTaps && nowUs - _tapFrameUs < RangeTimeoutUs);

    /// <summary>
    /// The client's surface size, unless a newer one was set before. Nothing moves before it is known, because it
    /// decides the scale.
    /// </summary>
    /// <param name="seq">The number of the message that says so.</param>
    /// <param name="width">The width, in the client's own unit.</param>
    /// <param name="height">The height, in the same unit.</param>
    /// <param name="hasOwnFeel">
    /// Whether the client changes the pressure itself (ADR 0017). The first call of a session decides it.
    /// </param>
    public void SetSurface(uint seq, float width, float height, bool hasOwnFeel = false)
    {
        Settle();
        if (_surface is { } last && !SequenceNumber.IsNewer(seq, last.Seq))
            return;
        var before = _surface;
        if (before is null)
            _hasOwnFeel = hasOwnFeel;
        _surface = (seq, width, height);
        if (before is { } old && _view is { } view)
        {
            if (old.Width != width || old.Height != height)
                Show(PenView.Turned(view.Shown, screen, (old.Width, old.Height), (width, height)), isNewSurface: true);
        }
        else
        {
            Show(PenView.Start(screen, (width, height)), isNewSurface: true);
        }
    }

    /// <summary>
    /// Applies a frame, unless a newer one was applied before, it was drawn on another view or the samples come too fast.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="nowUs">When the agent took it.</param>
    /// <param name="injected">
    /// Told the time of each sample that Windows took, right after it did, and whether the pen already was as the
    /// sample says.
    /// </param>
    public void Apply(Message.PenFrame frame, long nowUs, Action<ulong, bool>? injected = null)
    {
        Settle();
        if (_lastSeq is { } last && !SequenceNumber.IsNewer(frame.Seq, last))
            return;
        // Its places are other pixels than the page showed there. The watchdog raises a pen that was left touching.
        if (_mapper is null || frame.View != _lastViewNumber)
        {
            NoteForTaps(frame, nowUs);
            NoteOtherView(frame, nowUs);
            return;
        }

        if (!TryPay(frame.Real.Length, nowUs))
        {
            NoteTooFast(frame, nowUs);
            return;
        }

        _lastSeq = frame.Seq;
        _lastFrameUs = _tapFrameUs = nowUs;

        if (frame.Stroke != _stroke)
        {
            // The end of the stroke before may have been lost.
            Raise();
            _stroke = frame.Stroke;
            _strokeEnded = false;
            _tool = null;
            Adopt();
            if (frame.View != _lastViewNumber)
            {
                NoteForTaps(frame, nowUs);
                NoteOtherView(frame, nowUs);
                return;
            }
        }

        foreach (var sample in frame.Real.Span)
        {
            var taken = Follow(sample, _mapper, out var unchanged);
            if (taken)
                injected?.Invoke(sample.TimeUs, unchanged);
            NoteSample(frame, sample, taken, nowUs);
        }
    }

    /// <summary>
    /// Raises a pen whose frames stopped coming, and tries again when raising or lifting it failed. Called often,
    /// whatever arrives.
    /// </summary>
    public void Tick(long nowUs)
    {
        try
        {
            FollowSilence(nowUs);
        }
        finally
        {
            // Last, so that nothing it does keeps the pen down.
            NoteTick(nowUs);
        }
    }

    private void FollowSilence(long nowUs)
    {
        var silentUs = nowUs - _lastFrameUs;
        if (silentUs >= ContactTimeoutUs)
            _pressing01 = float.NaN;
        if (silentUs >= RangeTimeoutUs)
        {
            // Before a raise that is still owed: when that keeps failing, this may work.
            Leave();
        }
        else
        {
            Settle();
            if (silentUs >= ContactTimeoutUs)
                Raise();
        }

        // Here too, so that the page learns which fingers may move the view before the next stroke.
        if (_stroke is null || _strokeEnded || _awaitsDown)
            Adopt();
    }

    /// <summary>
    /// Takes the pen away while its session goes on. Only a new Down touches again, so that no stroke continues from
    /// halfway, not even one whose start was never seen here.
    /// </summary>
    public void Interrupt()
    {
        // First, so that it holds even when the lift fails.
        _awaitsDown = true;
        _pressing01 = float.NaN;
        Leave();
    }

    /// <summary>Lifts the pen, then forgets the session.</summary>
    public void End()
    {
        // Forgotten first, so that a lift that fails is tried again at the next tick and no frame gets in between.
        _mapper = null;
        _view = null;
        _surface = null;
        _hasOwnFeel = false;
        _lastSeq = null;
        _stroke = null;
        _pressing01 = float.NaN;
        try
        {
            Leave();
        }
        finally
        {
            NoteEnd();
        }
    }

    // For the record of lost strokes (StrokeFollower.Watching.cs).
    partial void NoteOtherView(Message.PenFrame frame, long nowUs);

    partial void NoteTooFast(Message.PenFrame frame, long nowUs);

    partial void NoteSample(Message.PenFrame frame, in PenSample sample, bool taken, long nowUs);

    partial void NoteTick(long nowUs);

    partial void NoteEnd();

    // Without the surface's size nothing moves, and the Pencil may be on the glass all the same.
    private void NoteForTaps(Message.PenFrame frame, long nowUs)
    {
        if (frame.Real.IsEmpty)
            return;
        _isOpenForTaps = frame.Real.Span[^1].Phase is PenPhase.Down or PenPhase.Move;
        _tapFrameUs = nowUs;
    }

    private bool TryPay(int samples, long nowUs)
    {
        // An empty frame costs something too.
        var paidUntilUs = Math.Max(_paidUntilUs, nowUs - BurstUs) + (Math.Max(samples, 1) * SampleCostUs);
        if (paidUntilUs > nowUs)
            return false;
        _paidUntilUs = paidUntilUs;
        return true;
    }

    private void Settle()
    {
        if (_owed == PenContact.OutOfRange)
            Leave();
        else if (_owed == PenContact.Hover)
            Raise();
    }

    /// <returns>Whether Windows took something for this sample.</returns>
    private bool Follow(in PenSample sample, AreaMapper mapper, out bool unchanged)
    {
        unchanged = false;
        if (sample.Phase is not (PenPhase.Down or PenPhase.Move))
            _pressing01 = float.NaN;
        switch (sample.Phase)
        {
            case PenPhase.Down or PenPhase.Move:
                // A Move can come first, when the Down was lost or the network paused.
                if (_strokeEnded)
                    return false;
                // Before the next return: an interrupted stroke still counts for taps.
                _isOpenForTaps = true;
                if (_awaitsDown && sample.Phase != PenPhase.Down)
                    return false;
                _awaitsDown = false;
                _pressing01 = sample.Pressure01;
                var draws = Draws(sample.Pressure01);
                var state = At(sample, draws ? PenContact.Contact : PenContact.Hover, mapper, Curve);
                // A stroke keeps the tool it began with (ADR 0014). The barrel stays as each sample says.
                _tool ??= state.Buttons & PenButtons.Eraser;
                state = state with { Buttons = (state.Buttons & ~PenButtons.Eraser) | _tool.Value };
                // Too light to draw: the pen hovers, and the stroke stays open. A contact ends where it last was, and
                // the next sample moves the pen on.
                var ends = !draws && _pen.Contact == PenContact.Contact;
                unchanged = !ends && state == _pen;
                var taken = ends ? Raise() : Move(state);
                // Also when it is too light to draw: the Pencil touches the glass.
                if (taken)
                    LastContactUs = _lastFrameUs;
                return taken;
            case PenPhase.Up or PenPhase.Cancel:
                _strokeEnded = true;
                _isOpenForTaps = false;
                return Raise();
            case PenPhase.Hover:
                _isOpenForTaps = false;
                return Move(At(sample, PenContact.Hover, mapper, Curve));
            case PenPhase.Leave:
                _isOpenForTaps = false;
                return Leave();
            default:
                return false;
        }
    }

    /// <summary>Lets the iPad cover this part of the monitor from now on. The same as before changes nothing.</summary>
    private void Show(PenRegion part, bool isNewSurface = false)
    {
        if (_surface is not { } surface || (!isNewSurface && _view?.Shown == part))
            return;
        // 0 means none on the wire.
        _lastViewNumber = _lastViewNumber == byte.MaxValue ? (byte)1 : (byte)(_lastViewNumber + 1);
        _mapper = new AreaMapper(part, surface.Width, surface.Height);
        _view = new PenView(_lastViewNumber, screen, part, _inUse.Fingers);
        // The same place on the surface is another pixel now, so a contact would draw a jump.
        Raise();
    }

    /// <summary>Takes up what the user chose. Only ever between strokes.</summary>
    private void Adopt()
    {
        var chosen = Volatile.Read(ref _chosen);
        if (ReferenceEquals(chosen, _inUse))
            return;
        _inUse = chosen;
        // With no finger that could move it, the view would stay where it is for good.
        if (chosen.Fingers == ViewFingers.None && _surface is { } surface)
            Show(PenView.Start(screen, (surface.Width, surface.Height)));
        // The number stays: the places on the iPad are the same.
        if (_view is { } view && view.Fingers != chosen.Fingers)
            _view = view with { Fingers = chosen.Fingers };
    }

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
        _pen = state;
        return taken;
    }
}
