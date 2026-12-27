using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Core.Tests.Delay;

/// <summary>The stages: the page's own, the PC's parts, and the pauses.</summary>
public sealed class DelayStageTests
{
    private const long Ms = 1_000;

    private readonly DelayStats _stats = new();

    [Fact]
    public void The_pc_stages_are_kept_apart_and_finer_than_the_network()
    {
        _stats.Record(0, 4 * Ms, 900 * Ms, 901 * Ms, 7 * Ms, new PcTimes(40, 0, 130), clockErrorUs: 3 * Ms);

        var summary = _stats.Summarise();

        Assert.Equal(new DelayPart(1, 40, 40, 40, 40, 0), summary.Checks);
        Assert.Equal(new DelayPart(1, 0, 0, 0, 0, 0), summary.Lock);
        Assert.Equal(new DelayPart(1, 130, 130, 130, 130, 0), summary.Inject);
        Assert.Equal(7 * Ms, summary.Network.MaxUs);
        Assert.Equal(12 * Ms, summary.Total.MaxUs);
        Assert.Equal(3 * Ms, summary.ClockErrorUs);
    }

    [Fact]
    public void The_newest_sample_of_a_frame_is_in_no_other_figure_and_a_reset_forgets_it()
    {
        _stats.RecordNewest(3 * Ms, 4 * Ms, 900 * Ms, 901 * Ms, 7 * Ms);
        _stats.RecordNewest(3 * Ms, 4 * Ms, 900 * Ms, 901 * Ms, null);

        var summary = _stats.Summarise();

        // 1 on the iPad, 7 on the way and 1 on the PC. Without a clock estimate there is no total.
        Assert.Equal(new DelayPart(1, 9 * Ms, 9 * Ms, 9 * Ms, 9 * Ms, 0), summary.Newest);
        Assert.Equal((0L, 0L, 0L), (summary.Injected, summary.Total.Count, summary.NoEstimate));

        _stats.Reset();
        Assert.Equal(default, _stats.Summarise());
    }

    [Fact]
    public void The_clock_error_is_the_worst_of_the_period()
    {
        _stats.Record(0, 0, 0, 0, 0, default, clockErrorUs: 5 * Ms);
        _stats.Record(0, 0, 0, 0, 0, default, clockErrorUs: 2 * Ms);
        Assert.Equal(5 * Ms, _stats.Summarise().ClockErrorUs);

        _stats.Reset();

        Assert.Equal(0, _stats.Summarise().ClockErrorUs);
    }

    [Fact]
    public void A_page_report_adds_its_counts_to_the_stages()
    {
        // 9 in "up to 1 ms", 1 in "up to 8 ms".
        var report = Report(event_: Stage(7_500, (4, 9), (10, 1)), wait: Stage(12_000, (0, 99), (12, 1)));
        _stats.Add(report);

        var summary = _stats.Summarise();

        Assert.Equal(new DelayPart(10, Ms, 7_500, 7_500, 7_500, 0), summary.Event);
        Assert.Equal(new DelayPart(100, 0, 0, 0, 12_000, 0), summary.Wait);
        Assert.Equal(0, summary.Build.Count);
        Assert.Equal(0, summary.Total.Count);
    }

    [Fact]
    public void Reports_add_up_and_a_reset_forgets_them()
    {
        var report = Report(
            build: Stage(2_000, (5, 10)), waited: 3, queued: 900, untimed: 1, belowZero: 2, late: 4, maxLate: 30_000);
        _stats.Add(report);
        _stats.Add(report with { MaxQueuedBytes = 100, MaxLateUs = 10_000 });

        var summary = _stats.Summarise();

        Assert.Equal((20L, 2 * Ms), (summary.Build.Count, summary.Build.MaxUs));
        Assert.Equal(new PageFigures(6, 900, 2, 4, 8, 30_000), summary.Page);

        _stats.Reset();

        Assert.Equal(default, _stats.Summarise());
    }

    [Fact]
    public void A_duration_above_the_last_bucket_reads_as_the_maximum()
    {
        _stats.Add(Report(encrypt: Stage(2_000_000, (StageCounts.BucketCount - 1, 1))));

        Assert.Equal(2_000_000, _stats.Summarise().Encrypt.P50Us);
    }

    [Fact]
    public void The_pauses_of_the_collector_are_those_since_the_last_reset()
    {
        var now = new GcPauses(5, 2_000);
        var stats = new DelayStats(() => now);
        now = new GcPauses(7, 3_500);

        var summary = stats.Summarise();
        Assert.Equal((2L, 1_500L), (summary.Gc.Count, summary.Gc.PauseUs));

        stats.Reset();
        Assert.Equal(default, stats.Summarise().Gc);
    }

    [Fact]
    public void Adding_a_report_allocates_nothing()
    {
        var report = Report(event_: Stage((uint)Ms, (4, 1)));

        var rounds = Allocations.AssertNone(_ => () =>
        {
            for (var i = 0; i < 1_000; i++)
                _stats.Add(report);
        });

        Assert.Equal(rounds * 1_000, _stats.Summarise().Event.Count);
    }

    private static StageCounts Stage(uint maxUs, params (int Bucket, ushort Count)[] filled)
    {
        var counts = new ushort[StageCounts.BucketCount];
        foreach (var (bucket, count) in filled)
            counts[bucket] = count;
        return new StageCounts(maxUs, counts);
    }

    private static Message.Diagnostics Report(
        StageCounts? event_ = null, StageCounts? build = null, StageCounts? encrypt = null, StageCounts? wait = null,
        ushort waited = 0, uint queued = 0, ushort untimed = 0, ushort belowZero = 0, ushort late = 0,
        uint maxLate = 0) => new(
        1, waited, queued, untimed, belowZero, late, maxLate, event_ ?? Stage(0), build ?? Stage(0),
        encrypt ?? Stage(0), wait ?? Stage(0));
}
