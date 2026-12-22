using Umbrapen.Core.Delay;

namespace Umbrapen.Core.Tests.Delay;

public sealed class DelayStatsTests
{
    private const long Ms = 1_000;

    private readonly DelayStats _stats = new();

    [Fact]
    public void A_sample_is_split_into_three_parts_and_a_total()
    {
        // Touched at 0 and sent at 4 ms on the client's clock; received and injected on the agent's.
        _stats.Record(0, 4 * Ms, 900 * Ms, 901 * Ms, 7 * Ms);

        var summary = _stats.Summarise();

        Assert.Equal(new DelayPart(1, 4 * Ms, 4 * Ms, 4 * Ms, 4 * Ms, 0), summary.Device);
        Assert.Equal(7 * Ms, summary.Transport.MaxUs);
        Assert.Equal(1 * Ms, summary.Agent.MaxUs);
        Assert.Equal(12 * Ms, summary.Total.MaxUs);
        Assert.Equal(1, summary.Injected);
    }

    [Fact]
    public void Percentiles_are_nearest_rank_and_never_above_the_maximum()
    {
        for (var i = 1; i <= 100; i++)
            _stats.Record(0, i * Ms, 0, 0, 0);

        var device = _stats.Summarise().Device;

        Assert.InRange(device.P50Us, 50 * Ms, (50 * Ms) + DelayStats.ResolutionUs);
        Assert.InRange(device.P95Us, 95 * Ms, (95 * Ms) + DelayStats.ResolutionUs);
        Assert.InRange(device.P99Us, 99 * Ms, (99 * Ms) + DelayStats.ResolutionUs);
        Assert.Equal(100 * Ms, device.MaxUs);
    }

    [Fact]
    public void A_result_below_zero_is_kept_as_it_is_and_counted()
    {
        _stats.Record(0, 0, 0, 0, -3 * Ms);

        var transport = _stats.Summarise().Transport;

        Assert.Equal(new DelayPart(1, -3 * Ms, -3 * Ms, -3 * Ms, -3 * Ms, 1), transport);
    }

    [Fact]
    public void Without_a_clock_estimate_there_is_no_transport_and_no_total()
    {
        _stats.Record(0, 4 * Ms, 0, 1 * Ms, null);

        var summary = _stats.Summarise();

        Assert.Equal(1, summary.NoEstimate);
        Assert.Equal(1, summary.Device.Count);
        Assert.Equal(1, summary.Agent.Count);
        Assert.Equal(default, summary.Transport);
        Assert.Equal(default, summary.Total);
    }

    [Fact]
    public void Times_outside_the_range_keep_the_exact_maximum()
    {
        _stats.Record(0, 2_000 * Ms, 0, 0, long.MinValue / 2);
        _stats.Record(0, 3_000 * Ms, 0, 0, long.MaxValue / 2);

        var summary = _stats.Summarise();

        // Above the histogram a percentile can only say "at most the maximum".
        Assert.Equal(3_000 * Ms, summary.Device.P50Us);
        Assert.Equal(long.MaxValue / 2, summary.Transport.MaxUs);
        Assert.Equal(1, summary.Transport.Negative);
    }

    [Fact]
    public void The_rate_and_the_jitter_leave_out_pauses()
    {
        // 4 ms apart on the client; injected 3, 5 and 4 ms apart, then a pause, then 4 ms apart again.
        long[] sample = [0, 4, 8, 12, 1_012, 1_016];
        long[] injected = [100, 103, 108, 112, 1_500, 1_504];
        for (var i = 0; i < sample.Length; i++)
            _stats.Record(sample[i] * Ms, sample[i] * Ms, 0, injected[i] * Ms, 0);

        var summary = _stats.Summarise();

        Assert.Equal(250, summary.RateHz!.Value, 3);
        // The differences are -1, 1, 0 and 0 ms.
        Assert.Equal(707.107, summary.JitterUs!.Value, 3);
    }

    [Fact]
    public void Samples_that_were_not_injected_are_counted_apart()
    {
        _stats.Skip(3);

        var summary = _stats.Summarise();

        Assert.Equal(3, summary.NotInjected);
        Assert.Equal(0, summary.Injected);
    }

    [Fact]
    public void A_repeat_is_in_no_figure_and_ends_the_interval()
    {
        _stats.Record(0, 0, 0, 0, 0);
        _stats.Record(4 * Ms, 4 * Ms, 0, 4 * Ms, 0);
        _stats.Repeat();
        // 25 ms after the sample before the repeat: not an interval.
        _stats.Record(29 * Ms, 29 * Ms, 0, 29 * Ms, 0);
        _stats.Record(33 * Ms, 33 * Ms, 0, 33 * Ms, 0);

        var summary = _stats.Summarise();

        Assert.Equal((4L, 1L, 4L), (summary.Injected, summary.Repeats, summary.Device.Count));
        Assert.Equal(250, summary.RateHz!.Value, 3);
        Assert.Equal(0, summary.JitterUs!.Value, 3);
        _stats.Reset();
        Assert.Equal(0, _stats.Summarise().Repeats);
    }

    [Fact]
    public void Samples_that_were_too_old_are_counted_apart_from_other_dropped_ones()
    {
        _stats.SkipTooOld(2);
        _stats.Skip(3);

        var summary = _stats.Summarise();

        Assert.Equal((2L, 3L), (summary.TooOld, summary.NotInjected));
        _stats.Reset();
        Assert.Equal(0, _stats.Summarise().TooOld);
    }

    [Fact]
    public void Below_zero_counts_samples_and_not_figures()
    {
        // The iPad part, the way and the total are all below zero.
        _stats.Record(5 * Ms, 0, 0, 0, -1 * Ms);
        // Only the iPad part is.
        _stats.Record(1 * Ms, 0, 0, 0, 9 * Ms);
        _stats.Record(0, 0, 0, 0, 0);

        Assert.Equal(2, _stats.Summarise().BelowZero);
        _stats.Reset();
        Assert.Equal(0, _stats.Summarise().BelowZero);
    }

    [Fact]
    public void Samples_can_be_recorded_while_a_summary_is_worked_out()
    {
        _stats.Record(0, Ms, 0, 0, 0);
        var wasRecorded = false;
        _stats.Copied = () =>
        {
            _stats.Copied = null;
            var pen = new Thread(() => _stats.Record(0, 9 * Ms, 0, 0, 0)) { IsBackground = true };
            pen.Start();
            // Only runs out when the summary holds the pen up.
            wasRecorded = pen.Join(TimeSpan.FromSeconds(30));
        };

        var summary = _stats.Summarise();

        Assert.True(wasRecorded);
        Assert.Equal((1L, 1 * Ms), (summary.Device.Count, summary.Device.MaxUs));
        Assert.Equal(2, _stats.Summarise().Device.Count);
    }

    [Fact]
    public void Reset_forgets_everything()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 2 * Ms);
        _stats.Record(4 * Ms, 4 * Ms, 0, 5 * Ms, null);
        _stats.Skip(1);
        Assert.Equal(2, _stats.Summarise().Injected);

        _stats.Reset();

        Assert.Equal(default, _stats.Summarise());
    }

    [Fact]
    public void Recording_allocates_nothing()
    {
        _stats.Record(0, 0, 0, 0, 0);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 1; i <= 1_000; i++)
        {
            _stats.Record(i, i, i, i, i);
            _stats.Skip(1);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.Equal(1_001, _stats.Summarise().Injected);
    }
}
