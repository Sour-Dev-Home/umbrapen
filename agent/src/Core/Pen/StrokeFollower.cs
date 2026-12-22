using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// Follows one session's pen frames and moves the pen (spec-v0 §4). Frames can be lost, late or repeated; the pen is
/// raised when they stop. Not safe to use from several threads: its owner takes turns.
/// </summary>
public sealed class StrokeFollower(IPenSink sink, PenRegion region)
{
    private const long ContactTimeoutUs = 100_000;
    private const long RangeTimeoutUs = 250_000;

    // 1000 samples a second, four times the rate the client is told. The burst is what a network pause may hold back.
    private const long SampleCostUs = 1_000;
    private const long BurstUs = 250_000;

    private AreaMapper? _mapper;
    private (uint Seq, float Width, float Height)? _surface;
    private uint? _lastSeq;
    private ushort? _stroke;
    private bool _strokeEnded;
    private long _lastFrameUs;

    // Until when the samples so far have used up the allowed rate. It outlives the session, so reconnecting gains
    // nothing.
    private long _paidUntilUs = long.MinValue;

    // What the sink last took. It changes only after the sink accepted it.
    private PenState _pen;

    // A raise or lift that failed, done before anything else.
    private PenContact? _owed;

    /// <summary>
    /// The client's surface size, unless a newer one was set before. Nothing moves before it is known, because it
    /// decides the scale.
    /// </summary>
    public void SetSurface(uint seq, float width, float height)
    {
        Settle();
        if (_surface is { } last && !SequenceNumber.IsNewer(seq, last.Seq))
            return;
        var isSame = _surface is { } old && old.Width == width && old.Height == height;
        _surface = (seq, width, height);
        if (isSame)
            return;
        _mapper = new AreaMapper(region, width, height);
        // The same place on the surface is another pixel now, so a contact would draw a jump.
        Raise();
    }

    /// <summary>Applies a frame, unless a newer one was applied before or the samples come too fast.</summary>
    public void Apply(Message.PenFrame frame, long nowUs)
    {
        Settle();
        if (_mapper is null || (_lastSeq is { } last && !SequenceNumber.IsNewer(frame.Seq, last)))
            return;
        if (!TryPay(frame.Real.Length, nowUs))
            return;
        _lastSeq = frame.Seq;
        _lastFrameUs = nowUs;

        if (frame.Stroke != _stroke)
        {
            // The end of the stroke before may have been lost.
            Raise();
            _stroke = frame.Stroke;
            _strokeEnded = false;
        }

        foreach (var sample in frame.Real.Span)
            Follow(sample, _mapper);
    }

    /// <summary>
    /// Raises a pen whose frames stopped coming, and tries again when raising or lifting it failed. Called often,
    /// whatever arrives.
    /// </summary>
    public void Tick(long nowUs)
    {
        var silentUs = nowUs - _lastFrameUs;
        if (silentUs >= RangeTimeoutUs)
        {
            // Before a raise that is still owed: when that keeps failing, this may work.
            Leave();
            return;
        }

        Settle();
        if (silentUs >= ContactTimeoutUs)
            Raise();
    }

    /// <summary>Lifts the pen, then forgets the session.</summary>
    public void End()
    {
        // Forgotten first, so that a lift that fails is tried again at the next tick and no frame gets in between.
        _mapper = null;
        _surface = null;
        _lastSeq = null;
        _stroke = null;
        Leave();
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

    private void Follow(in PenSample sample, AreaMapper mapper)
    {
        switch (sample.Phase)
        {
            case PenPhase.Down or PenPhase.Move:
                // A Move can come first, when the Down was lost or the network paused.
                if (!_strokeEnded)
                    Move(At(sample, PenContact.Contact, mapper));
                break;
            case PenPhase.Up or PenPhase.Cancel:
                _strokeEnded = true;
                Raise();
                break;
            case PenPhase.Hover:
                Move(At(sample, PenContact.Hover, mapper));
                break;
            case PenPhase.Leave:
                Leave();
                break;
        }
    }

    private static PenState At(in PenSample sample, PenContact contact, AreaMapper mapper)
    {
        var (x, y) = mapper.Map(sample.X, sample.Y);
        var (tiltX, tiltY) = PenTilt.FromAngles(sample.AltitudeRad, sample.AzimuthRad);
        var pressure = contact == PenContact.Contact ? (uint)MathF.Round(sample.Pressure01 * PenState.MaxPressure) : 0;
        var buttons = (sample.Traits.HasFlag(SampleTraits.Barrel) ? PenButtons.Barrel : PenButtons.None)
            | (sample.Traits.HasFlag(SampleTraits.Eraser) ? PenButtons.Eraser : PenButtons.None);
        return new PenState(x, y, pressure, tiltX, tiltY, contact, buttons);
    }

    /// <summary>Ends a contact where it is. The pen stays in range.</summary>
    private void Raise()
    {
        if (_pen.Contact != PenContact.Contact)
            return;
        _owed = PenContact.Hover;
        Move(_pen with { Contact = PenContact.Hover, Pressure = 0 });
        _owed = null;
    }

    private void Leave()
    {
        if (_pen.Contact == PenContact.OutOfRange)
            return;
        _owed = PenContact.OutOfRange;
        sink.Lift();
        _pen = default;
        _owed = null;
    }

    private void Move(in PenState state)
    {
        sink.Apply(state);
        _pen = state;
    }
}
