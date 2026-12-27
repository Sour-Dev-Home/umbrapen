using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The pen behind the session server. A timer of its own calls <see cref="Tick"/>, so that the pen is raised even when
/// the server is stuck, unless it is stuck in the sink. Its lock is taken inside the server's, never the other way
/// round.
/// </summary>
#pragma warning disable CA1001 // The sink belongs to the caller, who disposes it after the last use.
internal sealed partial class PenInput : IPenInput
#pragma warning restore CA1001
{
    private readonly Lock _turn = new();
    private readonly IClock _clock;
    private readonly DelayStats? _delay;
    private readonly TimedSink _sink;
    private readonly StrokeFollower _follower;

    // The figures of the session before stay readable until the next one says something. Server calls only.
    private bool _isOver;

    // The frame being measured.
    private Action<ulong, bool>? _report;
    private ulong _sentUs;
    private long _receivedUs;
    private long? _ageUs;
    private long _checksUs;
    private long _lockUs;
    private long _clockErrorUs;
    private int _injected;
    private int _repeats;
    private ulong _lastSampleUs;
    private long _lastInjectedUs;
    private bool _mayBeRepeat;

    public PenInput(IPenSink sink, PenRegion region, IClock clock, DelayStats? delay = null)
    {
        (_clock, _delay) = (clock, delay);
        _sink = new TimedSink(sink, clock);
        _follower = new StrokeFollower(_sink, region);
    }

    // Without the pen's lock, so that a sink that is stuck doesn't hold up the window, which reads this through the
    // server's status.
    public long? LastInputUs => _sink.LastUs;

    /// <summary>
    /// How hard the Pencil presses now, 0..1 as it sends it, or null when it doesn't touch. Without the pen's lock too,
    /// for showing it and for pacing mirroring's pictures of the whole monitor.
    /// </summary>
    public float? Pressing01 => _follower.Pressing01;

    public PenView? View => _follower.View;

    public PressureCurve? CurveForClient => _follower.CurveForClient;

    public bool IsStrokeOpen
    {
        get
        {
            lock (_turn)
                return _follower.IsStrokeOpen(_clock.NowMicros);
        }
    }

    public long? LastContactUs
    {
        get
        {
            lock (_turn)
                return _follower.LastContactUs;
        }
    }

    public void Handle(Message message, long nowUs, long? ageUs = null, Arrival arrival = default)
    {
        lock (_turn)
        {
            StartOver();
            switch (message)
            {
                case Message.Hello hello:
                    _follower.SetSurface(
                        hello.Seq, hello.SurfaceWidthPt, hello.SurfaceHeightPt, hello.HasOwnPenFeel);
                    break;
                case Message.WantedView wanted:
                    _follower.ShowView(wanted, nowUs);
                    break;
                case Message.PenFrame frame:
                    try
                    {
                        if (_delay is not null)
                            Measure(frame, nowUs, ageUs, arrival);
                        else
                            _follower.Apply(frame, nowUs);
                    }
                    catch
                    {
                        NoteFailure(frame, nowUs);
                        throw;
                    }

                    break;
                default:
                    // Every sample is injected at once, so an EstimateUpdate has nothing left to change. A finger tap
                    // never comes here (the server gives it to TapKeys), and the Pencil's gestures have no action.
                    break;
            }
        }
    }

    /// <summary>
    /// What the user chose, for the strokes from the next one on. From any thread, and without the pen's lock: the
    /// window never waits for a sink that is stuck.
    /// </summary>
    public void Choose(PenSettings settings) => _follower.Choose(settings);

    // Without the pen's lock, so that a frame that is only counted never waits for a sink that is stuck.
    public void Skip(Message.PenFrame frame)
    {
        StartOver();
        _delay?.SkipTooOld(frame.Real.Length);
    }

    /// <summary>Raises a pen whose frames stopped coming. Called at least every 10 ms.</summary>
    public void Tick()
    {
        lock (_turn)
            _follower.Tick(_clock.NowMicros);
    }

    public void Interrupt()
    {
        lock (_turn)
            _follower.Interrupt();
    }

    public void End()
    {
        lock (_turn)
        {
            _isOver = true;
            _follower.End();
        }
    }

    /// <summary>
    /// After an error that may have come in the middle of a move, when nobody knows whether the pen touches: disposes the
    /// sink, which takes the pen away for good.
    /// </summary>
    public void LetGo()
    {
        lock (_turn)
            _sink.Dispose();
    }

    // For the record of lost strokes (PenInput.Watching.cs).
    partial void NoteFailure(Message.PenFrame frame, long nowUs);

    private void StartOver()
    {
        if (!_isOver)
            return;
        _isOver = false;
        _delay?.Reset();
    }

    private void Measure(Message.PenFrame frame, long nowUs, long? ageUs, in Arrival arrival)
    {
        // The network ends where the frame was read: what came after it is the agent's own time.
        (_sentUs, _receivedUs, _ageUs, _injected, _repeats) =
            (frame.SentUs, arrival.ReadUs, ageUs - (nowUs - arrival.ReadUs), 0, 0);
        _checksUs = _clock.NowMicros - arrival.ReadUs - arrival.LockUs;
        (_lockUs, _clockErrorUs, _sink.TookUs) = (arrival.LockUs, arrival.ClockErrorUs, 0);
        // What the page sends to keep a still pen down: one Move, stamped when it is sent (frameBuilder.ts, tick).
        var real = frame.Real.Span;
        _mayBeRepeat = real.Length == 1 && real[0].Phase == PenPhase.Move && real[0].TimeUs == frame.SentUs;
        // Made once, so that a frame allocates nothing.
        _follower.Apply(frame, nowUs, _report ??= Report);
        // Real samples come oldest first (spec-v0 §3). When Windows didn't take the last one, an older one isn't it.
        if (_injected > 0 && _lastSampleUs == real[^1].TimeUs)
        {
            _delay!.RecordNewest(
                unchecked((long)_lastSampleUs), unchecked((long)_sentUs), _receivedUs, _lastInjectedUs, _ageUs);
        }

        _delay!.Skip(frame.Real.Length - _injected - _repeats);
    }

    private void Report(ulong sampleUs, bool unchanged)
    {
        var tookUs = _sink.TookUs;
        _sink.TookUs = 0;
        if (_mayBeRepeat && unchanged)
        {
            _repeats++;
            _delay!.Repeat();
            return;
        }

        _injected++;
        (_lastSampleUs, _lastInjectedUs) = (sampleUs, _clock.NowMicros);
        // Unchecked: the client chooses its clock, and only differences of these two are used, which survive wrapping.
        _delay!.Record(
            unchecked((long)sampleUs), unchecked((long)_sentUs), _receivedUs, _lastInjectedUs, _ageUs,
            new PcTimes(_checksUs, _lockUs, tookUs), _clockErrorUs);
    }

    /// <summary>Remembers when the pen last did anything. Also when Windows refused it or it failed: it may have.</summary>
    private sealed class TimedSink(IPenSink sink, IClock clock) : IPenSink
    {
        private const long Never = long.MinValue;

        // During a call: a click can reach the window before it returns, however long it takes.
        private const long Now = long.MaxValue;

        private long _lastUs = Never;

        public long? LastUs => Interlocked.Read(ref _lastUs) switch
        {
            Never => null,
            Now => clock.NowMicros,
            var us => us,
        };

        /// <summary>How long the calls took since this was last set to 0. Under the pen's lock only.</summary>
        public long TookUs { get; set; }

        public bool Apply(in PenState state)
        {
            var fromUs = Begin();
            try
            {
                return sink.Apply(state);
            }
            finally
            {
                Finish(fromUs);
            }
        }

        public bool Lift()
        {
            var fromUs = Begin();
            try
            {
                return sink.Lift();
            }
            finally
            {
                Finish(fromUs);
            }
        }

        public void Dispose() => sink.Dispose();

        private long Begin()
        {
            Interlocked.Exchange(ref _lastUs, Now);
            return clock.NowMicros;
        }

        private void Finish(long fromUs)
        {
            var nowUs = clock.NowMicros;
            Interlocked.Exchange(ref _lastUs, nowUs);
            TookUs += nowUs - fromUs;
        }
    }
}
