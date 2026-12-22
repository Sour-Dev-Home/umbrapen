namespace Umbrapen.Core.Delay;

/// <summary>
/// Collects how long pen samples take from the iPad's screen to Windows. It keeps durations and counts, nothing about
/// the samples themselves, in storage of a fixed size. Any thread may use it.
/// </summary>
/// <remarks>
/// Percentiles come from a histogram with steps of <see cref="ResolutionUs"/> from <see cref="LowestUs"/> to
/// <see cref="HighestUs"/>, rounded up to the step and never above the maximum, which is exact. A percentile above the
/// range reads as the maximum, one below it as <see cref="LowestUs"/> plus a step. It never fills up: it only counts.
/// </remarks>
public sealed class DelayStats
{
    public const long ResolutionUs = 100;
    public const long LowestUs = -100_000;
    public const long HighestUs = 500_000;

    // A longer gap between two samples is a pause, not a rate: spec-v0 §4 rule 4, contact_timeout_ms.
    private const long PauseUs = 100_000;

    // Guards what the pen's side writes. Held only to add a sample or to copy, never to calculate.
    private readonly Lock _turn = new();
    private readonly Histogram _device = new();
    private readonly Histogram _transport = new();
    private readonly Histogram _agent = new();
    private readonly Histogram _total = new();
    private Tally _tally;
    private (long SampleUs, long InjectedUs)? _last;

    // Guards the copies that a summary is worked out from. The pen's side never takes it.
    private readonly Lock _reading = new();
    private readonly Histogram _deviceRead = new();
    private readonly Histogram _transportRead = new();
    private readonly Histogram _agentRead = new();
    private readonly Histogram _totalRead = new();

    /// <summary>Runs after <see cref="Summarise"/> has copied the figures, for a test.</summary>
    internal Action? Copied { get; set; }

    /// <summary>Takes one sample that was given to the pen.</summary>
    /// <param name="sampleUs">When the pen touched, on the client's clock.</param>
    /// <param name="sentUs">When its frame was sent, on the client's clock.</param>
    /// <param name="receivedUs">When the agent took the frame, on the agent's clock.</param>
    /// <param name="injectedUs">When the injection call returned, on the agent's clock.</param>
    /// <param name="transportUs">
    /// How old the frame was when it arrived, or null without a clock estimate. It rests on an estimate that takes the
    /// way there and back of a ping to be equally long, so it can be wrong by half of their difference, and can be
    /// below zero.
    /// </param>
    public void Record(long sampleUs, long sentUs, long receivedUs, long injectedUs, long? transportUs)
    {
        var deviceUs = sentUs - sampleUs;
        var agentUs = injectedUs - receivedUs;
        var totalUs = deviceUs + transportUs + agentUs;
        lock (_turn)
        {
            _tally.Injected++;
            _device.Add(deviceUs);
            _agent.Add(agentUs);
            if (transportUs is { } wayUs)
            {
                _transport.Add(wayUs);
                _total.Add(totalUs!.Value);
            }
            else
            {
                _tally.NoEstimate++;
            }

            if (deviceUs < 0 || agentUs < 0 || transportUs < 0 || totalUs < 0)
                _tally.BelowZero++;
            Pace(sampleUs, injectedUs);
        }
    }

    /// <summary>
    /// Counts a sample that only kept a still pen down. It is in no other figure, and the next one starts a new
    /// interval.
    /// </summary>
    public void Repeat()
    {
        lock (_turn)
        {
            _tally.Repeats++;
            _last = null;
        }
    }

    /// <summary>Counts samples of a frame that was outside the age limit.</summary>
    public void SkipTooOld(int samples)
    {
        lock (_turn)
            _tally.TooOld += samples;
    }

    /// <summary>Counts other samples that arrived and did not move the pen.</summary>
    public void Skip(int samples)
    {
        lock (_turn)
            _tally.NotInjected += samples;
    }

    public void Reset()
    {
        lock (_turn)
        {
            _device.Clear();
            _transport.Clear();
            _agent.Clear();
            _total.Clear();
            _tally = default;
            _last = null;
        }
    }

    public DelaySummary Summarise()
    {
        lock (_reading)
        {
            Tally tally;
            lock (_turn)
            {
                _device.CopyTo(_deviceRead);
                _transport.CopyTo(_transportRead);
                _agent.CopyTo(_agentRead);
                _total.CopyTo(_totalRead);
                tally = _tally;
            }

            Copied?.Invoke();
            return new DelaySummary(
                _deviceRead.Part(), _transportRead.Part(), _agentRead.Part(), _totalRead.Part(), tally.Injected,
                tally.Repeats, tally.TooOld, tally.NotInjected, tally.BelowZero, tally.NoEstimate,
                tally.IntervalSumUs > 0 ? tally.Intervals * 1_000_000.0 / tally.IntervalSumUs : null,
                tally.Intervals > 0 ? Math.Sqrt(tally.Squares / tally.Intervals) : null);
        }
    }

    // Welford's running variance, so that no interval has to be kept.
    private void Pace(long sampleUs, long injectedUs)
    {
        if (_last is { } last && sampleUs - last.SampleUs is >= 0 and < PauseUs)
        {
            var interval = injectedUs - last.InjectedUs;
            var difference = (double)(interval - (sampleUs - last.SampleUs));
            _tally.Intervals++;
            _tally.IntervalSumUs += interval;
            var step = difference - _tally.Mean;
            _tally.Mean += step / _tally.Intervals;
            _tally.Squares += step * (difference - _tally.Mean);
        }

        _last = (sampleUs, injectedUs);
    }

    /// <summary>Everything that is a single number, so that it is copied and cleared in one go.</summary>
    private record struct Tally(
        long Injected, long Repeats, long TooOld, long NotInjected, long BelowZero, long NoEstimate, long Intervals,
        long IntervalSumUs, double Mean, double Squares);

    private sealed class Histogram
    {
        // The last one takes everything from HighestUs up.
        private readonly long[] _counts = new long[((HighestUs - LowestUs) / ResolutionUs) + 1];
        private long _count;
        private long _negative;
        private long _maxUs;

        public void Add(long us)
        {
            _counts[(Math.Clamp(us, LowestUs, HighestUs) - LowestUs) / ResolutionUs]++;
            _maxUs = _count == 0 ? us : Math.Max(_maxUs, us);
            _count++;
            if (us < 0)
                _negative++;
        }

        public void Clear()
        {
            Array.Clear(_counts);
            (_count, _negative, _maxUs) = (0, 0, 0);
        }

        public void CopyTo(Histogram other)
        {
            _counts.CopyTo(other._counts.AsSpan());
            (other._count, other._negative, other._maxUs) = (_count, _negative, _maxUs);
        }

        public DelayPart Part() => _count == 0
            ? default
            : new DelayPart(_count, Percentile(50), Percentile(95), Percentile(99), _maxUs, _negative);

        // Nearest rank: the smallest step that holds at least this share of the samples.
        private long Percentile(int percent)
        {
            var rank = ((_count * percent) + 99) / 100;
            var seen = 0L;
            var step = 0;
            while (step < _counts.Length - 1 && (seen += _counts[step]) < rank)
                step++;
            return step == _counts.Length - 1 ? _maxUs : Math.Min(LowestUs + ((step + 1) * ResolutionUs), _maxUs);
        }
    }
}
