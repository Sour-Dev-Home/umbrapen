using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Delay;

/// <summary>
/// Collects how long pen samples take from the iPad's screen to Windows, stage by stage. It keeps durations and
/// counts, nothing about the samples themselves, in storage of a fixed size. Any thread may use it.
/// </summary>
/// <remarks>
/// Percentiles come from <see cref="Histogram"/>: rounded up to the edge of a bucket and never above the maximum,
/// which is exact. Network and total have steps of <see cref="ResolutionUs"/> from <see cref="LowestUs"/> to
/// <see cref="HighestUs"/>; the agent's own stages have steps of <see cref="FineResolutionUs"/> up to
/// <see cref="FineHighestUs"/>; the page's have the buckets of <see cref="StageCounts.EdgesUs"/>.
/// </remarks>
public sealed class DelayStats
{
    public const long ResolutionUs = 100;
    public const long LowestUs = -100_000;
    public const long HighestUs = 500_000;
    public const long FineResolutionUs = 10;
    public const long FineHighestUs = 20_000;

    // A longer gap between two samples is a pause, not a rate: spec-v0 §4 rule 4, contact_timeout_ms.
    private const long PauseUs = 100_000;

    private static readonly int[] WideEdges = Steps(LowestUs, HighestUs, ResolutionUs);
    private static readonly int[] FineEdges = Steps(0, FineHighestUs, FineResolutionUs);
    private static readonly int[] PageEdges = StageCounts.EdgesUs.ToArray();

    private readonly Func<GcPauses>? _gc;

    // Guards what the pen's side writes. Held only to add a sample or to copy, never to calculate.
    private readonly Lock _turn = new();
    private readonly Figures _now = new();
    private Tally _tally;
    private GcPauses _gcAtReset;
    private (long SampleUs, long InjectedUs)? _last;

    // Guards the copy that a summary is worked out from. The pen's side never takes it.
    private readonly Lock _reading = new();
    private readonly Figures _read = new();

    /// <param name="gc">The collector's pauses so far in this process, or null to leave them out.</param>
    public DelayStats(Func<GcPauses>? gc = null)
    {
        _gc = gc;
        _gcAtReset = gc?.Invoke() ?? default;
    }

    /// <summary>Runs after <see cref="Summarise"/> has copied the figures, for a test.</summary>
    internal Action? Copied { get; set; }

    /// <summary>Takes one sample that was given to the pen.</summary>
    /// <param name="sampleUs">When the pen touched, on the client's clock.</param>
    /// <param name="sentUs">When its frame was sent, on the client's clock.</param>
    /// <param name="receivedUs">When the agent read the frame from the socket, on the agent's clock.</param>
    /// <param name="injectedUs">When the injection call returned, on the agent's clock.</param>
    /// <param name="networkUs">
    /// How old the frame was when it arrived, or null without a clock estimate. It rests on an estimate that takes the
    /// way there and back of a ping to be equally long, so it can be wrong by half of their difference, and can be
    /// below zero.
    /// </param>
    /// <param name="pc">The agent's own parts of the time between the last two.</param>
    /// <param name="clockErrorUs">Half the round trip of the ping that the estimate rests on.</param>
    public void Record(
        long sampleUs, long sentUs, long receivedUs, long injectedUs, long? networkUs, in PcTimes pc = default,
        long clockErrorUs = 0)
    {
        var deviceUs = sentUs - sampleUs;
        var agentUs = injectedUs - receivedUs;
        var totalUs = deviceUs + networkUs + agentUs;
        lock (_turn)
        {
            _tally.Injected++;
            _now.Checks.Add(pc.ChecksUs);
            _now.Lock.Add(pc.LockUs);
            _now.Inject.Add(pc.InjectUs);
            if (networkUs is { } wayUs)
            {
                _now.Network.Add(wayUs);
                _now.Total.Add(totalUs!.Value);
                _tally.ClockErrorUs = Math.Max(_tally.ClockErrorUs, clockErrorUs);
            }
            else
            {
                _tally.NoEstimate++;
            }

            if (deviceUs < 0 || agentUs < 0 || networkUs < 0 || totalUs < 0)
                _tally.BelowZero++;
            Pace(sampleUs, injectedUs);
        }
    }

    /// <summary>
    /// The newest sample of a frame was given to the pen, after <see cref="Record"/> had it like every other one. The
    /// older ones of a frame waited on the iPad for the newest, so their delay says little about how far the line lies
    /// behind the pen.
    /// </summary>
    /// <param name="sampleUs">As in <see cref="Record"/>, and so are the others.</param>
    /// <param name="sentUs">The same.</param>
    /// <param name="receivedUs">The same.</param>
    /// <param name="injectedUs">The same.</param>
    /// <param name="networkUs">The same. Without a clock estimate it isn't counted.</param>
    public void RecordNewest(long sampleUs, long sentUs, long receivedUs, long injectedUs, long? networkUs)
    {
        if (networkUs is not { } wayUs)
            return;
        lock (_turn)
            _now.Newest.Add(sentUs - sampleUs + wayUs + injectedUs - receivedUs);
    }

    /// <summary>Adds what the page measured since its last report.</summary>
    public void Add(Message.Diagnostics report)
    {
        lock (_turn)
        {
            _now.Event.Add(report.Event.Counts.Span, report.Event.MaxUs);
            _now.Build.Add(report.Build.Counts.Span, report.Build.MaxUs);
            _now.Encrypt.Add(report.Encrypt.Counts.Span, report.Encrypt.MaxUs);
            _now.Wait.Add(report.Wait.Counts.Span, report.Wait.MaxUs);
            var page = _tally.Page;
            _tally.Page = new PageFigures(
                page.WaitedFrames + report.WaitedFrames, Math.Max(page.MaxQueuedBytes, report.MaxQueuedBytes),
                page.UntimedWaits + report.UntimedWaits, page.BelowZero + report.BelowZero,
                page.LateTimers + report.LateTimers, Math.Max(page.MaxLateUs, report.MaxLateUs));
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
        var gc = _gc?.Invoke() ?? default;
        lock (_turn)
        {
            _now.Clear();
            _tally = default;
            _gcAtReset = gc;
            _last = null;
        }
    }

    public DelaySummary Summarise()
    {
        lock (_reading)
        {
            var gc = _gc?.Invoke() ?? default;
            Tally tally;
            GcPauses since;
            lock (_turn)
            {
                _now.CopyTo(_read);
                tally = _tally;
                since = new GcPauses(gc.Count - _gcAtReset.Count, gc.PauseUs - _gcAtReset.PauseUs);
            }

            Copied?.Invoke();
            return new DelaySummary(
                _read.Event.Part(), _read.Build.Part(), _read.Encrypt.Part(), _read.Wait.Part(), _read.Network.Part(),
                _read.Checks.Part(), _read.Lock.Part(), _read.Inject.Part(), _read.Total.Part(), _read.Newest.Part(),
                tally.Injected, tally.Repeats, tally.TooOld, tally.NotInjected, tally.BelowZero, tally.NoEstimate,
                tally.IntervalSumUs > 0 ? tally.Intervals * 1_000_000.0 / tally.IntervalSumUs : null,
                tally.Intervals > 0 ? Math.Sqrt(tally.Squares / tally.Intervals) : null, tally.Page,
                tally.ClockErrorUs, since);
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

    private static int[] Steps(long lowestUs, long highestUs, long stepUs) =>
        [.. Enumerable.Range(1, (int)((highestUs - lowestUs) / stepUs)).Select(i => (int)(lowestUs + (i * stepUs)))];

    /// <summary>Everything that is a single number, so that it is copied and cleared in one go.</summary>
    private record struct Tally(
        long Injected, long Repeats, long TooOld, long NotInjected, long BelowZero, long NoEstimate, long Intervals,
        long IntervalSumUs, double Mean, double Squares, PageFigures Page, long ClockErrorUs);

    private sealed class Figures
    {
        public Histogram Event { get; } = new(PageEdges);

        public Histogram Build { get; } = new(PageEdges);

        public Histogram Encrypt { get; } = new(PageEdges);

        public Histogram Wait { get; } = new(PageEdges);

        public Histogram Network { get; } = new(WideEdges);

        public Histogram Checks { get; } = new(FineEdges);

        public Histogram Lock { get; } = new(FineEdges);

        public Histogram Inject { get; } = new(FineEdges);

        public Histogram Total { get; } = new(WideEdges);

        public Histogram Newest { get; } = new(WideEdges);

        public void Clear()
        {
            foreach (var histogram in (ReadOnlySpan<Histogram>)
                [Event, Build, Encrypt, Wait, Network, Checks, Lock, Inject, Total, Newest])
            {
                histogram.Clear();
            }
        }

        public void CopyTo(Figures other)
        {
            Event.CopyTo(other.Event);
            Build.CopyTo(other.Build);
            Encrypt.CopyTo(other.Encrypt);
            Wait.CopyTo(other.Wait);
            Network.CopyTo(other.Network);
            Checks.CopyTo(other.Checks);
            Lock.CopyTo(other.Lock);
            Inject.CopyTo(other.Inject);
            Total.CopyTo(other.Total);
            Newest.CopyTo(other.Newest);
        }
    }
}
