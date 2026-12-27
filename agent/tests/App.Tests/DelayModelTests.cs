using System.IO;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;

namespace Umbrapen.App.Tests;

public sealed class DelayModelTests
{
    private const long Ms = 1_000;

    private GcPauses _gc;
    private readonly DelayStats _stats;
    private readonly DelayModel _model;

    public DelayModelTests()
    {
        _stats = new DelayStats(() => _gc);
        // Nothing here saves: WindowModelTests does that, through the pen guard.
        _model = new DelayModel(_stats, new DelayFiles(Path.GetTempPath(), TimeProvider.System, _ => { }));
    }

    [Fact]
    public void There_is_a_row_for_each_stage_and_one_for_the_total()
    {
        _model.Refresh();

        Assert.Equal(
            [
                "Pencil to page", "Page: build frame", "Page: encrypt and send", "Waiting to send", "Network",
                "PC: checks", "PC: waiting", "Windows", "Total", "Total, newest points",
            ],
            _model.Rows.Select(r => r.Name));
        Assert.All(_model.Rows, r => Assert.Equal(("–", "0", false), (r.P50, r.Count, r.IsSlowest)));
        Assert.Equal("Network: nothing measured", _model.Rows[4].Spoken);
    }

    [Fact]
    public void Taps_that_were_only_counted_are_shown_beside_the_table_and_saved_nowhere()
    {
        var count = 0;
        var model = new DelayModel(
            _stats, new DelayFiles(Path.GetTempPath(), TimeProvider.System, _ => { }), () => count);
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        count = 3;

        model.Refresh();

        Assert.Equal("Finger taps that were only counted, while switched off: 3", model.TapsText);
        Assert.Contains(nameof(DelayModel.TapsText), changed);
        Assert.DoesNotContain("tap", model.Write(new DateOnly(2000, 1, 1)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_row_shows_the_times_in_milliseconds_and_the_count()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 7 * Ms, new PcTimes(40, 0, 130));

        _model.Refresh();

        var network = _model.Rows[4];
        Assert.Equal(("7.0", "7.0", "7.0", "7.0", "1"), (network.P50, network.P95, network.P99, network.Max, network.Count));
        // The PC's own stages are too short for one decimal.
        Assert.Equal("0.04", _model.Rows[5].P50);
        Assert.Equal("0.13", _model.Rows[7].Max);
        Assert.Equal("12.0", _model.Rows[8].P50);
    }

    [Fact]
    public void The_newest_points_have_a_total_of_their_own_that_is_never_the_slowest_stage()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 7 * Ms);
        _stats.RecordNewest(3 * Ms, 4 * Ms, 0, Ms, 7 * Ms);

        _model.Refresh();

        Assert.Equal(("12.0", "9.0", "1"), (_model.Rows[8].P50, _model.Rows[9].P50, _model.Rows[9].Count));
        Assert.Equal(["Network"], _model.Rows.Where(r => r.IsSlowest).Select(r => r.Name));
    }

    // Waiting is taken off percentile by percentile, so it can take off more than there is.
    [Fact]
    public void The_network_less_waiting_is_never_below_zero()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 7 * Ms, new PcTimes(40, 0, 130));
        _stats.Add(Report(wait: Stage(20 * (uint)Ms, (15, 1))));

        _model.Refresh();

        var network = _model.Rows[4];
        Assert.Equal(("0.0", "0.0"), (network.P50, network.Max));
    }

    [Fact]
    public void The_stage_with_the_largest_p95_is_marked_and_the_total_never()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 7 * Ms, new PcTimes(40, 0, 130));
        _model.Refresh();
        Assert.Equal(["Network"], _model.Rows.Where(r => r.IsSlowest).Select(r => r.Name));
        Assert.StartsWith("Network, the slowest stage: typical 7.0", _model.Rows[4].Spoken, StringComparison.Ordinal);

        _stats.Add(Report(event_: Stage(20 * (uint)Ms, (15, 1))));
        _model.Refresh();

        Assert.Equal(["Pencil to page"], _model.Rows.Where(r => r.IsSlowest).Select(r => r.Name));
    }

    [Fact]
    public void The_network_is_shown_without_the_waiting_that_the_page_saw()
    {
        _stats.Record(0, 0, 0, 0, 9 * Ms);
        _model.Refresh();
        Assert.Equal("9.0", _model.Rows[4].P95);

        _stats.Add(Report(wait: Stage(4 * (uint)Ms, (7, 1)), waited: 1, queued: 900));
        _model.Refresh();

        Assert.Equal(("5.0", "Network, less waiting"), (_model.Rows[4].P95, _model.Rows[4].Name));
        Assert.Contains("less waiting, row by row: approximate", _model.Notes, StringComparison.Ordinal);
        Assert.Contains("1 frame waited to be sent, behind up to 900 bytes", _model.Notes, StringComparison.Ordinal);
    }

    [Fact]
    public void The_notes_say_how_far_the_figures_can_be_trusted()
    {
        _stats.Record(0, 0, 0, 0, 9 * Ms, default, clockErrorUs: 3 * Ms);
        _gc = new GcPauses(2, 1_500);
        _stats.Add(Report(late: 3, maxLate: 40_000, belowZero: 5, untimed: 1, waited: 1));
        _stats.SkipTooOld(5);
        _stats.Skip(2);
        _stats.Repeat();

        _model.Refresh();

        foreach (var part in new[]
        {
            "may be off by up to ±3.0 ms", "buffers of iPadOS and Windows", "1 of them not timed",
            ".NET paused this program 2 times, 1.5 ms in all", "The page's timer was late 3 times, up to 40.0 ms",
            "5 events came before their own time", "1 sample, 1 repeat, 5 too old, 2 dropped",
        })
        {
            Assert.Contains(part, _model.Notes, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Start_again_clears_the_figures()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 7 * Ms);
        _model.Refresh();

        _model.StartAgain();

        Assert.Equal(("0", "–"), (_model.Rows[8].Count, _model.Rows[8].Max));
        Assert.Equal(0, _stats.Summarise().Injected);
    }

    [Fact]
    public void The_saved_text_holds_the_table_the_version_and_the_date_and_no_names()
    {
        _stats.Record(0, 4 * Ms, 0, Ms, 7 * Ms);
        _model.Refresh();

        var text = _model.Write(new DateOnly(2026, 12, 22));

        var version = typeof(DelayModel).Assembly.GetName().Version!.ToString(3);
        Assert.StartsWith($"Umbrapen {version}, 2026-12-22\n", text, StringComparison.Ordinal);
        Assert.Matches(@"\nStage +p50 +p95 +p99 +max +count\n", text);
        Assert.Matches(@"\nNetwork \(slowest\) +7\.0 +7\.0 +7\.0 +7\.0 +1\n", text);
        Assert.Matches(@"\nTotal +12\.0 +12\.0 +12\.0 +12\.0 +1\n", text);
        Assert.Contains(_model.Notes, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.MachineName, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
    }

    private static StageCounts Stage(uint maxUs, params (int Bucket, ushort Count)[] filled)
    {
        var counts = new ushort[StageCounts.BucketCount];
        foreach (var (bucket, count) in filled)
            counts[bucket] = count;
        return new StageCounts(maxUs, counts);
    }

    private static Message.Diagnostics Report(
        StageCounts? event_ = null, StageCounts? wait = null, ushort waited = 0, uint queued = 0, ushort untimed = 0,
        ushort belowZero = 0, ushort late = 0, uint maxLate = 0) => new(
        1, waited, queued, untimed, belowZero, late, maxLate, event_ ?? Stage(0), Stage(0), Stage(0), wait ?? Stage(0));
}
