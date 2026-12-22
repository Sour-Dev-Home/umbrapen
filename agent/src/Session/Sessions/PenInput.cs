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
internal sealed class PenInput(IPenSink sink, PenRegion region, IClock clock, DelayStats? delay = null) : IPenInput
{
    private readonly Lock _turn = new();
    private readonly StrokeFollower _follower = new(sink, region);

    // The figures of the session before stay readable until the next one says something. Server calls only.
    private bool _isOver;

    // The frame being measured.
    private Action<ulong, bool>? _report;
    private ulong _sentUs;
    private long _receivedUs;
    private long? _ageUs;
    private int _injected;
    private int _repeats;
    private bool _mayBeRepeat;

    public void Handle(Message message, long nowUs, long? ageUs = null)
    {
        lock (_turn)
        {
            StartOver();
            switch (message)
            {
                case Message.Hello hello:
                    _follower.SetSurface(hello.Seq, hello.SurfaceWidthPt, hello.SurfaceHeightPt);
                    break;
                case Message.PenFrame frame when delay is not null:
                    Measure(frame, nowUs, ageUs);
                    break;
                case Message.PenFrame frame:
                    _follower.Apply(frame, nowUs);
                    break;
                default:
                    // Every sample is injected at once, so an EstimateUpdate has nothing left to change. A
                    // ButtonEvent has no action in v1.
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
        delay?.SkipTooOld(frame.Real.Length);
    }

    /// <summary>Raises a pen whose frames stopped coming. Called at least every 10 ms.</summary>
    public void Tick()
    {
        lock (_turn)
            _follower.Tick(clock.NowMicros);
    }

    public void End()
    {
        lock (_turn)
        {
            _isOver = true;
            _follower.End();
        }
    }

    private void StartOver()
    {
        if (!_isOver)
            return;
        _isOver = false;
        delay?.Reset();
    }

    private void Measure(Message.PenFrame frame, long nowUs, long? ageUs)
    {
        (_sentUs, _receivedUs, _ageUs, _injected, _repeats) = (frame.SentUs, nowUs, ageUs, 0, 0);
        // What the page sends to keep a still pen down: one Move, stamped when it is sent (frameBuilder.ts, tick).
        var real = frame.Real.Span;
        _mayBeRepeat = real.Length == 1 && real[0].Phase == PenPhase.Move && real[0].TimeUs == frame.SentUs;
        // Made once, so that a frame allocates nothing.
        _follower.Apply(frame, nowUs, _report ??= Report);
        delay!.Skip(frame.Real.Length - _injected - _repeats);
    }

    private void Report(ulong sampleUs, bool unchanged)
    {
        if (_mayBeRepeat && unchanged)
        {
            _repeats++;
            delay!.Repeat();
            return;
        }

        _injected++;
        // Unchecked: the client chooses its clock, and only differences of these two are used, which survive wrapping.
        delay!.Record(unchecked((long)sampleUs), unchecked((long)_sentUs), _receivedUs, clock.NowMicros, _ageUs);
    }
}
