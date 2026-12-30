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

    // The frame being measured. The same object again and again, so that a frame allocates nothing, unless it waits.
    private FrameFigures? _figures;

    // Those of the frames behind a touch that waits.
    private readonly List<FrameFigures> _waiting = [];

    /// <param name="sink">The pen. It belongs to the caller.</param>
    /// <param name="region">The monitor that the pen has at first (<see cref="Follow"/>).</param>
    /// <param name="clock">The agent's time.</param>
    /// <param name="delay">Where the delay figures go, or null to measure nothing.</param>
    /// <param name="desktop">
    /// Asked once more before a touch that waited goes out, because the message of a lock can come late. Null for tests
    /// that have none.
    /// </param>
    public PenInput(
        IPenSink sink, PenRegion region, IClock clock, DelayStats? delay = null, IDesktop? desktop = null)
    {
        (_clock, _delay) = (clock, delay);
        _sink = new TimedSink(sink, clock);
        _follower = new StrokeFollower(_sink, region, clock, desktop is null ? null : () => desktop.IsOpen);
    }

    /// <summary>
    /// Told in how many microseconds <see cref="Tick"/> is wanted for a touch that waits. It holds the pen's lock, so it
    /// must not wait. Without it, or when it fails, the touch goes out at the next usual tick.
    /// </summary>
    public Action<long>? Wake { get; set; }

    // Without the pen's lock, so that a sink that is stuck doesn't hold up the window, which reads this through the
    // server's status.
    public long? LastInputUs => _sink.LastUs;

    /// <summary>
    /// How hard the Pencil presses now, 0..1 as it sends it, or null when it doesn't touch. Without the pen's lock too,
    /// for pacing mirroring's pictures of the whole monitor.
    /// </summary>
    public float? Pressing01 => _follower.Pressing01;

    public PenView? View => _follower.View;

    public PenRegion Monitor => _follower.Monitor;

    public bool IsStrokeOpen
    {
        get
        {
            lock (_turn)
                return _follower.IsStrokeOpen(_clock.NowMicros);
        }
    }

    /// <summary>Whether a touch waits for its time. For tests, and it waits for the pen's lock.</summary>
    public bool HoldsTouch
    {
        get
        {
            lock (_turn)
                return _follower.HeldUntilUs is not null;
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
                    var heldUntilUs = _follower.HeldUntilUs;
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

                    if (_follower.HeldUntilUs != heldUntilUs)
                        AskForTick();
                    break;
                default:
                    // Every sample is injected at once, so an EstimateUpdate has nothing left to change. A finger tap
                    // never comes here (the server gives it to TapKeys), and the Pencil's gestures have no action.
                    break;
            }
        }
    }

    // Without the pen's lock, so that a frame that is only counted never waits for a sink that is stuck.
    public void Skip(Message.PenFrame frame)
    {
        StartOver();
        _delay?.SkipTooOld(frame.Real.Length);
    }

    /// <summary>
    /// Raises a pen whose frames stopped coming, and sends a touch that has waited long enough. Called at least every
    /// 10 ms, and when <see cref="Wake"/> asked for it.
    /// </summary>
    public void Tick()
    {
        lock (_turn)
        {
            _sink.TookUs = 0;
            try
            {
                _follower.Tick(_clock.NowMicros);
            }
            finally
            {
                FinishWaiting();
                // Also when this one came a little early.
                AskForTick();
            }
        }
    }

    public void Interrupt()
    {
        lock (_turn)
        {
            try
            {
                _follower.Interrupt();
            }
            finally
            {
                FinishWaiting();
            }
        }
    }

    public void Follow(PenRegion monitor)
    {
        lock (_turn)
        {
            try
            {
                _follower.Follow(monitor);
            }
            finally
            {
                FinishWaiting();
            }
        }
    }

    public void End()
    {
        lock (_turn)
        {
            _isOver = true;
            try
            {
                _follower.End();
            }
            finally
            {
                FinishWaiting();
            }
        }
    }

    /// <summary>
    /// After an error that may have come in the middle of a move, when nobody knows whether the pen touches: disposes the
    /// sink, which takes the pen away for good.
    /// </summary>
    public void LetGo()
    {
        lock (_turn)
            _follower.LetGo();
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

    /// <summary>For a touch that waits, when no further frame comes.</summary>
    private void AskForTick()
    {
        if (_follower.HeldUntilUs is { } untilUs)
            Wake?.Invoke(Math.Max(0, untilUs - _clock.NowMicros));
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

        public void Follow(PenRegion monitor) => sink.Follow(monitor);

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
