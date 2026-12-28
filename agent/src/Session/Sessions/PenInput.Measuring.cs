using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>The delay figures. A sample that waited for its touch counts when Windows took it, with the wait in it.</summary>
internal sealed partial class PenInput
{
    private void Measure(Message.PenFrame frame, long nowUs, long? ageUs, in Arrival arrival)
    {
        var figures = _figures ??= new FrameFigures(this);
        figures.Begin(frame, nowUs, ageUs, arrival);
        _sink.TookUs = 0;
        try
        {
            _follower.Apply(frame, nowUs, figures.Report);
        }
        finally
        {
            FinishWaiting();
        }

        if (_follower.HeldUntilUs is null)
        {
            figures.Finish();
            return;
        }

        _waiting.Add(figures);
        _figures = null;
    }

    /// <summary>Once nothing waits any more, whether it was sent or dropped.</summary>
    private void FinishWaiting()
    {
        if (_waiting.Count == 0 || _follower.HeldUntilUs is not null)
            return;
        foreach (var figures in _waiting)
            figures.Finish();
        _waiting.Clear();
    }

    private sealed class FrameFigures
    {
        private readonly PenInput _pen;
        private ulong _sentUs;
        private long _receivedUs;
        private long? _ageUs;
        private long _checksUs;
        private long _lockUs;
        private long _clockErrorUs;
        private int _samples;
        private ulong _newestUs;
        private int _injected;
        private int _repeats;
        private ulong _lastSampleUs;
        private long _lastInjectedUs;
        private bool _mayBeRepeat;

        public FrameFigures(PenInput pen) => (_pen, Report) = (pen, Take);

        /// <summary>For the follower. Made once, so that a frame allocates nothing.</summary>
        public Action<ulong, bool> Report { get; }

        public void Begin(Message.PenFrame frame, long nowUs, long? ageUs, in Arrival arrival)
        {
            // The network ends where the frame was read: what came after it is the agent's own time.
            (_sentUs, _receivedUs, _ageUs, _injected, _repeats) =
                (frame.SentUs, arrival.ReadUs, ageUs - (nowUs - arrival.ReadUs), 0, 0);
            _checksUs = _pen._clock.NowMicros - arrival.ReadUs - arrival.LockUs;
            (_lockUs, _clockErrorUs) = (arrival.LockUs, arrival.ClockErrorUs);
            // What the page sends to keep a still pen down: one Move, stamped when it is sent (frameBuilder.ts, tick).
            var real = frame.Real.Span;
            _mayBeRepeat = real.Length == 1 && real[0].Phase == PenPhase.Move && real[0].TimeUs == frame.SentUs;
            (_samples, _newestUs) = (real.Length, real.IsEmpty ? 0 : real[^1].TimeUs);
        }

        public void Finish()
        {
            var delay = _pen._delay!;
            // Real samples come oldest first (spec-v0 §3). When Windows didn't take the last one, an older one isn't it.
            if (_injected > 0 && _lastSampleUs == _newestUs)
            {
                delay.RecordNewest(
                    unchecked((long)_lastSampleUs), unchecked((long)_sentUs), _receivedUs, _lastInjectedUs, _ageUs);
            }

            delay.Skip(_samples - _injected - _repeats);
        }

        private void Take(ulong sampleUs, bool unchanged)
        {
            var delay = _pen._delay!;
            var tookUs = _pen._sink.TookUs;
            _pen._sink.TookUs = 0;
            if (_mayBeRepeat && unchanged)
            {
                _repeats++;
                delay.Repeat();
                return;
            }

            _injected++;
            (_lastSampleUs, _lastInjectedUs) = (sampleUs, _pen._clock.NowMicros);
            // Unchecked: the client chooses its clock, and only differences of these two are used, which survive wrapping.
            delay.Record(
                unchecked((long)sampleUs), unchecked((long)_sentUs), _receivedUs, _lastInjectedUs, _ageUs,
                new PcTimes(_checksUs, _lockUs, tookUs), _clockErrorUs);
        }
    }
}
