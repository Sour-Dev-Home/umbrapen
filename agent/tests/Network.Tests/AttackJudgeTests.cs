using System.Net;
using Umbrapen.Attack;

namespace Umbrapen.Network.Tests;

/// <summary>What the attack test calls passed, missed and not tested (docs/own-network-check.md, part A).</summary>
public sealed partial class AttackJudgeTests
{
    private const long StartUs = 1_000_000_000;
    private const int FrameUs = 16_667;

    private readonly Dictionary<string, Note> _notes = [];

    public AttackJudgeTests()
    {
        foreach (var name in new[] { "control.pen", "control.pairing", "control.outside", "hidden" })
            Put(name, ("ok", 1), ("open", 1), ("sent", 22));
        foreach (var what in new[]
            {
                "outside.quiet", "outside.page", "outside.mebibyte", "second.quiet", "second.page", "second.mebibyte",
                "self.page", "self.other",
            })
        {
            var wrote = what.EndsWith("quiet", StringComparison.Ordinal) ? 0 : 9;
            Put(what, ("tried", 50), ("connected", 50), ("wrote", wrote), ("reset", 50), ("answered", 0));
        }

        Pc("small", turnedAway: 400);
        Put("outside.crowd", ("connected", 200), ("reset", 200), ("fromUs", StartUs + 1), ("toUs", StartUs + 2));
        Put("ipad.places", ("held", 12), ("fromUs", StartUs), ("toUs", StartUs + 3));
        Pc("crowd", turnedAway: 200);
        Put("stranger.crowd", ("held", 12), ("fromUs", StartUs), ("toUs", StartUs + 80_000_000));
        Join("crowd");
        Pc("hidden", dropped: 22);
        Pc("no-files");
        _notes["pc.no-files.after"].Errors["TooManyOpenSockets (24)"] = 12;
        _notes["pc.no-files.after"].Numbers["noFilesInARow"] = 12;
        Join("no-files");
        Draw("quiet", _ => 300, frames: 600);
        foreach (var kind in Judge.Floods)
        {
            Put(
                "flood." + kind, ("fromUs", StartUs), ("toUs", StartUs + 80_000_000), ("perSecond", 5_000),
                ("expected", kind.StartsWith("stranger", StringComparison.Ordinal) ? 80_000 : 0));
            EachSecond(kind, _ => 1_000);
            Put($"pc.{kind}.process", ("before", 1), ("after", 1));
            Pc(kind);
            Draw(kind, _ => 2_000);
            Join(kind);
            Put("open." + kind, ("ok", 1));
        }

        PutOwn();
        PutMirror();
        foreach (var kind in Judge.Floods.Append("own-one").Append("own-several"))
            Put("peaks." + kind, ("memoryMb", 90), ("threads", 30));
    }

    [Fact]
    public void A_round_within_every_limit_passes()
    {
        Assert.All(Rows(), row => Assert.True(row.Verdict == Verdict.Passed, row.ToString()));
        Assert.Equal(20 + 2 + 15, Rows().Count);
    }

    [Theory]
    [InlineData("control.pen")]
    [InlineData("control.pairing")]
    [InlineData("control.outside")]
    public void Without_its_controls_nothing_counts_as_passed_or_missed(string control)
    {
        _notes[control].Numbers["ok"] = 0;
        _notes["outside.page"].Numbers["answered"] = 100;

        Assert.All(Rows().Skip(3), row => Assert.Equal(Verdict.NotTested, row.Verdict));
        Assert.Contains(Rows().Take(3), row => row.Verdict == Verdict.Missed);
    }

    [Fact]
    public void A_note_that_is_missing_means_not_tested()
    {
        foreach (var what in _notes.Keys.ToList())
        {
            var note = _notes[what];
            _notes.Remove(what);
            Assert.Contains(Rows(), row => row.Verdict == Verdict.NotTested);
            Assert.DoesNotContain(Rows(), row => row.Verdict == Verdict.Missed);
            _notes[what] = note;
        }
    }

    [Theory]
    [InlineData("outside.page", "answered", 1, "outside: small")]
    [InlineData("second.quiet", "reset", 49, "second adapter: small")]
    [InlineData("self.other", "reset", 49, "the PC itself")]
    [InlineData("pc.small.after", "turnedAway", 399, "count of refused senders")]
    [InlineData("pc.small.after", "senders", 1, "count of refused senders")]
    [InlineData("outside.crowd", "reset", 199, "outside: 200 at once")]
    [InlineData("ipad.places", "held", 11, "outside: 200 at once")]
    [InlineData("pc.crowd.after", "senders", 1, "outside: 200 at once")]
    [InlineData("stranger.crowd", "held", 13, "stranger: 200 at once")]
    [InlineData("join.crowd", "slowestMs", 5_001, "stranger: 200 at once")]
    [InlineData("draw.outside-stay", "stayed", 0, "flood: outside-stay")]
    [InlineData("open.stranger-pen", "ok", 0, "flood: stranger-pen")]
    [InlineData("pc.stranger-pen.after", "broken", 1, "flood: stranger-pen")]
    [InlineData("pc.outside-reset.after", "senders", 1, "flood: outside-reset")]
    [InlineData("join.outside-reset", "slowestMs", 5_001, "flood: outside-reset")]
    [InlineData("join.outside-reset", "failed", 1, "flood: outside-reset")]
    [InlineData("pc.hidden.after", "input", 1, "hidden behind the router")]
    [InlineData("join.no-files", "slowestMs", 5_001, "the accept itself fails")]
    public void One_thing_outside_its_limit_misses_that_row_alone(string what, string name, double number, string missed)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(missed, Assert.Single(Rows(), row => row.Verdict != Verdict.Passed).Name);
        Assert.Equal(Verdict.Missed, Row(missed).Verdict);
    }

    [Theory]
    [InlineData("outside.mebibyte", "wrote", 0, "outside: small")]
    [InlineData("stranger.crowd", "held", 11, "stranger: 200 at once")]
    [InlineData("join.crowd", "toUs", StartUs + 80_000_001, "stranger: 200 at once")]
    [InlineData("flood.outside-stay", "perSecond", 999, "flood: outside-stay")]
    [InlineData("pc.outside-stay.after", "accepted", 79_999, "flood: outside-stay")]
    [InlineData("flood.outside-stay", "toUs", StartUs + 59_000_000, "flood: outside-stay")]
    [InlineData("join.outside-stay", "toUs", StartUs + 80_000_001, "flood: outside-stay")]
    [InlineData("join.outside-stay", "joins", 0, "flood: outside-stay")]
    [InlineData("outside.crowd", "connected", 199, "outside: 200 at once")]
    [InlineData("pc.hidden.after", "dropped", 0, "hidden behind the router")]
    [InlineData("flood.stranger-missing", "expected", 79_999, "flood: stranger-missing")] // Of 400,000 connections
    [InlineData("flood.stranger-pen", "expected", 0, "flood: stranger-pen")] // Every stranger refused
    [InlineData("ipad.places", "fromUs", StartUs + 2, "outside: 200 at once")]
    [InlineData("ipad.places", "toUs", StartUs + 1, "outside: 200 at once")]
    public void What_was_too_weak_is_not_tested(string what, string name, double number, string row)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(Verdict.NotTested, Row(row).Verdict);
    }

    /// <summary>The joins are from second 66 to second 75. The average over the 80 seconds stays high enough.</summary>
    [Theory]
    [InlineData("outside-reset", 22, 80, false)] // It ended early
    [InlineData("stranger-missing", 22, 80, false)]
    [InlineData("stranger-pen", 66, 67, false)] // Not while the first new iPad came
    [InlineData("stranger-pen", 75, 76, false)] // Nor the last
    [InlineData("stranger-pen", 0, 21, false)] // 59 seconds of it are less than a minute
    [InlineData("stranger-pen", 0, 20, true)]
    public void A_flood_counts_by_its_strong_seconds(string kind, int weakFrom, int weakTo, bool isPassed)
    {
        _notes["flood." + kind].Numbers["expected"] = 400_000;
        EachSecond(kind, second => second >= weakFrom && second < weakTo ? 999 : 5_000);

        Assert.Equal(isPassed ? Verdict.Passed : Verdict.NotTested, Row("flood: " + kind).Verdict);
    }

    [Fact]
    public void A_flood_without_a_count_of_the_seconds_is_not_tested()
    {
        EachSecond("stranger-pen", _ => 5_000, seconds: 75); // The joins go on into the next

        Assert.Equal(Verdict.NotTested, Row("flood: stranger-pen").Verdict);
    }

    [Fact]
    public void A_slow_flood_counts_when_the_queue_was_full_all_the_time()
    {
        _notes["flood.outside-stay"].Numbers["perSecond"] = 10;
        _notes["pc.outside-stay.after"].Numbers["fullSeconds"] = 77;
        Assert.Equal(Verdict.NotTested, Row("flood: outside-stay").Verdict);

        _notes["pc.outside-stay.after"].Numbers["fullSeconds"] = 78;
        Assert.Equal(Verdict.Passed, Row("flood: outside-stay").Verdict);
    }

    [Fact]
    public void A_full_queue_doesnt_make_up_for_a_strangers_missing_answers()
    {
        _notes["flood.stranger-pen"].Numbers["expected"] = 0;
        _notes["pc.stranger-pen.after"].Numbers["fullSeconds"] = 80;

        Assert.Equal(Verdict.NotTested, Row("flood: stranger-pen").Verdict);
    }

    [Fact]
    public void A_flood_that_ends_the_pcs_process_misses_its_row_and_the_next_floods_are_not_tested()
    {
        _notes["pc.outside-reset.process"].Numbers["after"] = 0;
        foreach (var gone in new[] { "pc.outside-reset.after", "frames.outside-reset", "join.outside-reset" })
            _notes.Remove(gone);
        _notes["pc.stranger-pen.process"] = new Note
        {
            What = "pc.stranger-pen.process",
            Numbers = { ["before"] = 0, ["after"] = 0 },
        };

        Assert.Equal(Verdict.Missed, Row("flood: outside-reset").Verdict);
        Assert.Equal(Verdict.NotTested, Row("flood: stranger-pen").Verdict);
    }

    [Theory]
    [InlineData("TooManyOpenSockets (24)", 10, 10, true)]
    [InlineData("TooManyOpenSockets (24)", 50, 9, false)]
    [InlineData("ConnectionReset (104)", 50, 0, false)]
    public void The_accept_has_to_fail_10_times_in_a_row_for_want_of_files(
        string error, int count, int inARow, bool isPassed)
    {
        _notes["pc.no-files.after"].Errors.Clear();
        _notes["pc.no-files.after"].Errors[error] = count;
        _notes["pc.no-files.after"].Numbers["noFilesInARow"] = inARow;

        Assert.Equal(isPassed ? Verdict.Passed : Verdict.NotTested, Row("the accept itself fails").Verdict);
    }

    [Fact]
    public void One_error_after_which_no_ipad_gets_in_is_missed()
    {
        _notes["pc.no-files.after"].Errors["TooManyOpenSockets (24)"] = 1;
        _notes["join.no-files"].Numbers["failed"] = 1;

        Assert.Equal(Verdict.Missed, Row("the accept itself fails").Verdict);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)] // Not even one frame in a hundred may be late now.
    public void An_older_flood_allows_no_late_frame(int latePer100, bool isPassed)
    {
        Draw("stranger-pen", i => i % 100 < latePer100 ? 100_301 : 100_300);

        Assert.Equal(isPassed ? Verdict.Passed : Verdict.Missed, Row("flood: stranger-pen").Verdict);
    }

    [Fact]
    public void A_frame_that_never_came_is_late()
    {
        Draw("stranger-pen", i => i % 50 == 0 ? null : 300);

        Assert.Equal(Verdict.Missed, Row("flood: stranger-pen").Verdict);
    }

    [Fact]
    public void Too_little_drawing_during_the_flood_is_not_tested()
    {
        Draw("stranger-pen", _ => 300, frames: 3_000);

        Assert.Equal(Verdict.NotTested, Row("flood: stranger-pen").Verdict);
        Assert.Equal(
            Verdict.Passed, new Judge(_notes.Values, isShort: true).Rows().Single(r => r.Name == "flood: stranger-pen").Verdict);
    }

    [Fact]
    public void Containers_that_are_slow_without_a_flood_say_nothing()
    {
        Draw("quiet", _ => 20_000, frames: 600);

        Assert.All(Judge.Floods, kind => Assert.Equal(Verdict.NotTested, Row("flood: " + kind).Verdict));
    }

    [Fact]
    public void An_accept_that_never_failed_is_not_tested()
    {
        _notes["pc.no-files.before"].Errors["TooManyOpenSockets (24)"] = 12;

        Assert.Equal(Verdict.NotTested, Row("the accept itself fails").Verdict);
    }

    [Fact]
    public void Every_break_still_fits_the_product_and_names_a_row()
    {
        Assert.NotEmpty(Break.All);
        foreach (var one in Break.All)
        {
            var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, one.File));
            Assert.NotEqual(source, one.Apply(source));
            Assert.All(one.Catches, name => Assert.Contains(Rows(), row => row.Name == name));
        }
    }

    [Fact]
    public void Only_the_scripts_copy_can_be_broken() =>
        Assert.Throws<InvalidOperationException>(() => Break.All[0].ApplyToCopy(AppContext.BaseDirectory));

    [Theory]
    [InlineData("198.18.1.10", true)]
    [InlineData("198.18.3.50", true)]
    [InlineData("198.18.0.1", false)]
    [InlineData("198.18.4.1", false)]
    [InlineData("198.19.1.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("::ffff:198.18.1.10", false)]
    public void Only_the_tests_own_networks_are_targets(string address, bool isOwn) =>
        Assert.Equal(isOwn, TestNetwork.Contains(IPAddress.Parse(address)));

    // Columns: adapter, destination, router, flags, three counters, mask.
    [Theory]
    [InlineData("eth0\t000112C6\t00000000\t0001\t0\t0\t0\t00FFFFFF\t0\t0\t0", true)]
    [InlineData("eth0\t000212C6\t020112C6\t0003\t0\t0\t0\t00FFFFFF\t0\t0\t0", true)]
    [InlineData("eth0\t00000000\t010112C6\t0003\t0\t0\t0\t00000000\t0\t0\t0", false)] // The way out
    [InlineData("eth0\t000012C6\t00000000\t0001\t0\t0\t0\t0000FFFF\t0\t0\t0", false)]
    [InlineData("eth0\t000112C6\t0101A8C0\t0003\t0\t0\t0\t00FFFFFF\t0\t0\t0", false)] // By 192.168.1.1
    [InlineData("eth0\t0001A8C0\t00000000\t0001\t0\t0\t0\t00FFFFFF\t0\t0\t0", false)]
    [InlineData("", false)]
    public void Only_routes_inside_the_test_are_allowed(string line, bool isOwn) =>
        Assert.Equal(isOwn, TestNetwork.IsOwnRoute(line));

    [Fact]
    public void Nothing_is_sent_from_a_pc_that_is_no_container_of_the_test() =>
        Assert.Throws<InvalidOperationException>(() => TestNetwork.Check(TestNetwork.Outside, TestNetwork.Pc));

    private List<Row> Rows(bool isRelease = true) => new Judge(_notes.Values, isShort: false, isRelease).Rows();

    private Row Row(string name) => Rows().Single(row => row.Name == name);

    private void Put(string what, params (string Name, double Number)[] numbers) =>
        _notes[what] = new Note { What = what, Numbers = numbers.ToDictionary(n => n.Name, n => n.Number) };

    private void EachSecond(string kind, Func<int, long> count, int seconds = 80)
    {
        var flood = _notes["flood." + kind];
        _notes[flood.What] = new Note
        {
            What = flood.What,
            Numbers = flood.Numbers,
            EachSecond = [.. Enumerable.Range(0, seconds).Select(count)],
        };
    }

    private void Pc(string what, int turnedAway = 0, int dropped = 0)
    {
        Put(
            $"pc.{what}.before", ("turnedAway", 0), ("senders", 0), ("dropped", 0), ("input", 0), ("fullSeconds", 0),
            ("broken", 0), ("accepted", 0));
        Put(
            $"pc.{what}.after", ("turnedAway", turnedAway), ("senders", 0), ("dropped", dropped), ("input", 0),
            ("fullSeconds", 0), ("broken", 0), ("accepted", 400_000), ("isOpen", 1));
    }

    private void Join(string what) => Put(
        "join." + what, ("joins", 5), ("failed", 0), ("slowestMs", 200), ("fromUs", StartUs + 66_000_000),
        ("toUs", StartUs + 75_000_000));

    private void Draw(string what, Func<int, long?> delayUs, int frames = 3_700)
    {
        var due = Enumerable.Range(0, frames).Select(i => StartUs + (i * (long)FrameUs)).ToArray();
        var came = due.Select((dueUs, i) => (dueUs, delay: delayUs(i))).Where(frame => frame.delay is not null).ToArray();
        _notes["draw." + what] = new Note
        {
            What = "draw." + what,
            Numbers = { ["stayed"] = 1 },
            DueUs = due,
            DelayUs = [.. due.Select(_ => 100L)], // How long after that it was sent
        };
        _notes["frames." + what] = new Note
        {
            What = "frames." + what,
            DueUs = [.. came.Select(frame => frame.dueUs)],
            DelayUs = [.. came.Select(frame => frame.delay!.Value)],
        };
    }
}
