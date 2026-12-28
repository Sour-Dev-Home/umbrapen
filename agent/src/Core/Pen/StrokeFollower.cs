using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// Follows one session's pen frames and moves the pen (spec-v0 §4). Frames can be lost, late or repeated; the pen is
/// raised when they stop. Not safe to use from several threads, except <see cref="Choose"/>: its owner takes turns.
/// </summary>
/// <param name="sink">Where the pen's states go.</param>
/// <param name="screen">The monitor that the pen has.</param>
/// <param name="clock">
/// For the hover before a touch (StrokeFollower.Holding.cs), or null: then every touch goes out at once.
/// </param>
/// <param name="mayTouch">Asked right before a touch that waited goes out, or null for always.</param>
public sealed partial class StrokeFollower(
    IPenSink sink, PenRegion screen, IClock? clock = null, Func<bool>? mayTouch = null)
{
    private const long ContactTimeoutUs = 100_000;
    private const long RangeTimeoutUs = 250_000;

    // 1000 samples a second, four times the rate the client is told. The burst is what a network pause may hold back.
    // Samples, not inputs to Windows: one that begins a stroke while another is open costs three (up, hover, down).
    private const long SampleCostUs = 1_000;
    private const long BurstUs = 250_000;

    // What the user chose last, and what the stroke under way was begun with.
    private PenSettings _chosen = PenSettings.Default;
    private PenSettings _inUse = PenSettings.Default;

    // Whether this session's client changes the pressure itself. Volatile, so that the session reads it without a lock.
    private volatile bool _hasOwnFeel;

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

    /// <summary>
    /// The curve the user chose, for a client that applies its own pen feel, or null when the pressure goes through it
    /// here. From any thread.
    /// </summary>
    public PressureCurve? CurveForClient => _hasOwnFeel ? Volatile.Read(ref _chosen).Curve : null;

    /// <summary>
    /// Whether a finger tap must be ignored (spec-v0 §4.7): the pen touches, a raise is owed, or a contact was last
    /// heard of less than 250 ms ago, followed or not yet followable. When a stroke can go on is decided elsewhere.
    /// </summary>
    public bool IsStrokeOpen(long nowUs) => _pen.Contact == PenContact.Contact || _owed == PenContact.Hover
        || _held.Count > 0 || (_isOpenForTaps && nowUs - _tapFrameUs < RangeTimeoutUs);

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
        SendHeldWhenDue();

        if (frame.Stroke != _stroke)
        {
            // The one before still waits, or its lift does: it goes first, whole, a little early.
            SendHeld(isPushed: true);
            // Its end may have been lost.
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
            var next = new Held(frame, sample, Draws(sample.Pressure01), nowUs, injected);
            if (MustWait(next, _mapper))
            {
                _held.Add(next);
                NoteWaiting(next);
            }
            else
            {
                Take(next, _mapper);
            }
        }
    }

    private void Take(in Held next, AreaMapper mapper)
    {
        var taken = Follow(next.Sample, mapper, out var unchanged);
        if (taken)
            next.Injected?.Invoke(next.Sample.TimeUs, unchanged);
        NoteSample(next.Frame, next.Sample, taken, next.NowUs);
    }

    /// <summary>
    /// Sends a touch that has waited long enough, raises a pen whose frames stopped coming, and tries again when raising
    /// or lifting it failed. Called often, whatever arrives.
    /// </summary>
    public void Tick(long nowUs)
    {
        try
        {
            SendHeldWhenDue();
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
    public void Interrupt() => Interrupt(StrokeLoss.AfterInterruption);

    /// <param name="why">For a touch that waits, which is dropped.</param>
    private void Interrupt(StrokeLoss why)
    {
        // First, so that it holds even when the lift fails.
        var dropped = TakeHeld();
        _awaitsDown = true;
        _pressing01 = float.NaN;
        try
        {
            Leave();
        }
        finally
        {
            NoteDropped(dropped, why);
        }
    }

    /// <summary>Lifts the pen, then forgets the session.</summary>
    public void End()
    {
        // Forgotten first, so that a lift that fails is tried again at the next tick and no frame gets in between.
        var dropped = TakeHeld();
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
            try
            {
                NoteDropped(dropped, StrokeLoss.AfterInterruption);
            }
            finally
            {
                NoteEnd();
            }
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
                var state = WithTool(At(sample, draws ? PenContact.Contact : PenContact.Hover, mapper, Curve));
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
}
