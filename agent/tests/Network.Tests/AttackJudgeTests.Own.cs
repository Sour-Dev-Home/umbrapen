using Umbrapen.Attack;

namespace Umbrapen.Network.Tests;

/// <summary>The rows about a release and its port, and about a stranger who holds every place.</summary>
public sealed partial class AttackJudgeTests
{
    // Verdict is internal, and a test's parameters can't be.
    private const string Passed = nameof(Verdict.Passed);
    private const string Missed = nameof(Verdict.Missed);
    private const string NotTested = nameof(Verdict.NotTested);

    private const long Second = 1_000_000;

    private void PutOwn()
    {
        Put("control.build", ("page", 0), ("empty404", 1));
        foreach (var kind in new[] { "own-one", "own-several" })
        {
            Pc(kind);
            Put($"pc.{kind}.process", ("before", 1), ("after", 1));
            Put("open." + kind, ("ok", 1));
            Draw(kind, _ => 2_000, frames: 1_300);
        }

        Holds("own-one", 12, "stranger");
        Holds("own-several", 11, "stranger", "stranger2", "stranger3");
        Tries("back.own-one", (22 * Second, 200_000), (30 * Second, 200_000), (37 * Second, 200_000));
        // Kept out from second 22 on, and in 9 s after the end.
        Tries("back.own-several", (22 * Second, 23 * Second), (46 * Second, 200_000));

        Put("pc.held", ("fromUs", StartUs + (8 * Second)), ("toUs", StartUs + (19 * Second)));
        Tries(
            "slow.new",
            [.. Enumerable.Range(0, 24).Select(i => (i * Second, i is >= 8 and < 19 ? -1 : 50_000L))]);
        Tries(
            "slow.early", (3 * Second, 50_000), (9 * Second, -1), (10 * Second, -1), (11 * Second, -1),
            (22 * Second, 50_000));

        Put("pc.closing.stop", ("atUs", StartUs + (4 * Second)), ("tookMs", 900), ("isOpen", 0));
        Put("pc.closing.left", ("connections", 0), ("isOpen", 0));
        Put("pc.closing.click", ("atUs", StartUs + (7 * Second)), ("tookMs", 1), ("isOpen", 1));
        Watch("watch.closing", 10, closedFrom: 4, closedTo: 7);
        Holds("closing", 12, "stranger");

        Put(
            "pc.timed", ("elapsedSeconds", 600.8), ("isOpen", 0), ("closedAtUs", StartUs + (30 * Second)),
            ("isTimeOver", 1));
        Watch("watch.timed", 34, closedFrom: 30, closedTo: 99);
        Holds("timed", 12, "stranger2");
    }

    [Fact]
    public void Another_build_than_the_wanted_one_counts_for_nothing()
    {
        Assert.Equal(Verdict.Missed, Rows(isRelease: false)[2].Verdict);
        Assert.All(Rows(isRelease: false).Skip(3), row => Assert.Equal(Verdict.NotTested, row.Verdict));

        Put("control.build", ("page", 1), ("empty404", 0));

        Assert.Equal(Verdict.Missed, Rows()[2].Verdict);
        Assert.All(Rows().Skip(3), row => Assert.Equal(Verdict.NotTested, row.Verdict));
        Assert.All(Rows(isRelease: false), row => Assert.True(row.Verdict == Verdict.Passed, row.ToString()));
    }

    [Theory]
    [InlineData("control.build", "empty404", 0, "control 3: which build it is")] // It says more than a release may
    [InlineData("draw.own-one", "stayed", 0, "flood: own-one")]
    [InlineData("draw.own-several", "stayed", 0, "flood: own-several")]
    [InlineData("pc.own-several.process", "after", 0, "flood: own-several")]
    [InlineData("pc.own-one.after", "broken", 1, "flood: own-one")]
    [InlineData("pc.own-one.after", "isOpen", 0, "flood: own-one")]
    [InlineData("open.own-several", "ok", 0, "flood: own-several")]
    [InlineData("pc.closing.left", "connections", 1, "Stop waiting closes the port")]
    [InlineData("pc.closing.left", "isOpen", 1, "Stop waiting closes the port")]
    [InlineData("pc.closing.stop", "tookMs", 5_000, "Stop waiting closes the port")]
    public void One_thing_outside_a_limit_of_these_rows_misses_it(string what, string name, double number, string row)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(Verdict.Missed, Row(row).Verdict);
    }

    [Fact]
    public void Against_one_address_a_new_ipad_gets_in_within_5_seconds_also_during_the_flood()
    {
        Tries("back.own-one", (22 * Second, 5 * Second), (37 * Second, 200_000));
        Assert.Equal(Verdict.Passed, Row("flood: own-one").Verdict);

        Tries("back.own-one", (22 * Second, (5 * Second) + 1), (37 * Second, 200_000));
        Assert.Equal(Verdict.Missed, Row("flood: own-one").Verdict);
    }

    /// <summary>Known and not prevented, so it is told and not judged. The end of the flood has to end it.</summary>
    [Fact]
    public void Several_addresses_may_keep_a_new_ipad_out_only_until_the_flood_is_over()
    {
        Assert.Contains("KEPT OUT", Row("flood: own-several").Seen, StringComparison.Ordinal);

        Tries("back.own-several", (22 * Second, 26 * Second));
        Assert.Equal(Verdict.Passed, Row("flood: own-several").Verdict);

        Tries("back.own-several", (22 * Second, (26 * Second) + 1));
        Assert.Equal(Verdict.Missed, Row("flood: own-several").Verdict);

        Tries("back.own-several", (22 * Second, -1));
        Assert.Equal(Verdict.Missed, Row("flood: own-several").Verdict);
    }

    [Theory]
    [InlineData("own-one", 1_300, 1, Missed)] // Not even one of 1,300 may be late.
    [InlineData("own-one", 1_300, 0, Passed)]
    [InlineData("own-one", 1_199, 0, NotTested)] // Under 20 s of drawing
    public void A_held_floods_frames_have_the_usual_limit(string kind, int frames, int late, string verdict)
    {
        Draw(kind, i => i < late ? 100_301 : 300, frames);

        Assert.Equal(verdict, Row("flood: " + kind).Verdict.ToString());
    }

    [Theory]
    [InlineData("own-one", 10, Passed)]
    [InlineData("own-one", 9, NotTested)]
    [InlineData("own-several", 11, Passed)]
    [InlineData("own-several", 10, NotTested)] // 30 of the 36 places of three addresses
    [InlineData("closing", 7, NotTested)]
    [InlineData("timed", 7, NotTested)]
    public void A_stranger_who_holds_too_few_places_tests_nothing(string kind, int each, string verdict)
    {
        string[] who = kind switch
        {
            "own-several" => ["stranger", "stranger2", "stranger3"],
            "timed" => ["stranger2"],
            _ => ["stranger"],
        };
        Holds(kind, each, who);

        var row = kind switch
        {
            "closing" => "Stop waiting closes the port",
            "timed" => "the 10 minutes close the port",
            _ => "flood: " + kind,
        };
        Assert.Equal(verdict, Row(row).Verdict.ToString());
    }

    [Theory]
    [InlineData("own-one", 1_000, 400_000, Passed)]
    [InlineData("own-one", 999, 400_000, NotTested)]
    [InlineData("own-several", 334, 400_000, Passed)] // Three of them together
    [InlineData("own-several", 333, 400_000, NotTested)]
    [InlineData("own-one", 5_000, 39_600, Passed)] // The PC's count, less the 3,600 of the holders: 1,000/s for 36 s
    [InlineData("own-one", 5_000, 39_599, NotTested)]
    public void Connecting_and_resetting_too_slowly_tests_nothing(string kind, int each, int accepted, string verdict)
    {
        foreach (var hold in _notes.Values.Where(note => note.What.StartsWith($"hold.{kind}.", StringComparison.Ordinal)))
            (hold.Numbers["resetsPerSecond"], hold.Numbers["perSecond"]) = (each, each + 100);
        _notes[$"pc.{kind}.after"].Numbers["accepted"] = accepted;

        Assert.Equal(verdict, Row("flood: " + kind).Verdict.ToString());
    }

    /// <summary>
    /// The attack test compiles the product's Connection beside a copy of this one method, so the two must stay the same.
    /// </summary>
    [Fact]
    public void The_stand_in_makes_its_port_as_the_product_does()
    {
        var product = PortOf("src/App/ConnectionParts.cs");

        Assert.Contains("listener.Close", product, StringComparison.Ordinal);
        Assert.Equal(product, PortOf("StandIns/ConnectionParts.cs"));

        static string PortOf(string file)
        {
            var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)).ReplaceLineEndings("\n");
            var start = source.IndexOf("internal static OpenPort Of(", StringComparison.Ordinal);
            Assert.True(start >= 0, file);
            return source[start..(source.IndexOf(';', start) + 1)];
        }
    }

    [Fact]
    public void The_last_line_of_a_round_names_who_was_kept_out()
    {
        // The long flood is there to keep the pictures out, so a round that passes always says that.
        const string Pictures = ", but the iPad's pictures were KEPT OUT: flood: mirror-long";
        Assert.Equal(
            "RESULT: every row passed, but a new iPad was KEPT OUT: flood: own-several" + Pictures,
            Judge.LastLine(Rows(), isShort: false));

        Tries("back.own-several", (22 * Second, 200_000), (46 * Second, 200_000));
        Assert.Equal("RESULT: every row passed" + Pictures, Judge.LastLine(Rows(), isShort: false));
        Assert.Equal("SHORT ROUND, NOT A RESULT: every row passed" + Pictures, Judge.LastLine(Rows(), isShort: true));

        _notes["pc.closing.left"].Numbers["connections"] = 1;
        Assert.Equal("RESULT: not passed" + Pictures, Judge.LastLine(Rows(), isShort: false));
    }

    [Fact]
    public void Places_that_were_free_while_the_new_ipads_came_test_nothing()
    {
        Holds("own-one", 12, "stranger");
        Array.Fill(_notes["hold.own-one.stranger"].EachSecond, 2, 24, 11);

        Assert.Equal(Verdict.NotTested, Row("flood: own-one").Verdict);
    }

    [Theory]
    [InlineData("slow.new", 12, 50_000, Missed)] // One got in
    [InlineData("slow.early", 9, 50_000, Missed)] // On a connection from before
    [InlineData("slow.new", 3, -1, Passed)] // A single miss before it
    public void Nobody_new_begins_a_session_while_a_look_takes_too_long(
        string what, int second, long tookUs, string verdict)
    {
        Change(what, second, tookUs);

        Assert.Equal(verdict, Row("a look takes too long").Verdict.ToString());
    }

    [Fact]
    public void A_long_look_without_its_controls_tests_nothing()
    {
        Tries("slow.early", (9 * Second, -1), (10 * Second, -1));
        Assert.Equal(Verdict.NotTested, Row("a look takes too long").Verdict); // Such a connection never worked

        PutOwn();
        Tries("slow.early", (3 * Second, 50_000), (22 * Second, 50_000));
        Assert.Equal(Verdict.NotTested, Row("a look takes too long").Verdict); // None was there meanwhile

        PutOwn();
        Tries("slow.early", (3 * Second, 50_000), (9 * Second, -1), (10 * Second, -1), (22 * Second, 50_000));
        Assert.Equal(NotTested, Row("a look takes too long").Verdict.ToString()); // Two may be chance

        PutOwn();
        Tries("slow.new", [.. Enumerable.Range(0, 24).Select(i => (i * Second, i < 8 ? 50_000L : -1))]);
        Assert.Equal(Verdict.NotTested, Row("a look takes too long").Verdict); // Nobody got in afterwards

        PutOwn();
        Change("slow.new", 3, -1);
        Change("slow.new", 5, -1);
        Assert.Equal(NotTested, Row("a look takes too long").Verdict.ToString()); // Something else refuses them too

        PutOwn();
        Put("pc.held", ("fromUs", 0), ("toUs", 0));
        Assert.Equal(Verdict.NotTested, Row("a look takes too long").Verdict); // No look was long
    }

    [Theory]
    [InlineData(1, Missed)] // The listener
    [InlineData(2, Missed)] // Something still takes connections
    [InlineData(0, Passed)]
    public void After_Stop_waiting_nothing_answers(long came, string verdict)
    {
        Change("watch.closing", 6, came);
        Assert.Equal(verdict, Row("Stop waiting closes the port").Verdict.ToString());
    }

    [Fact]
    public void Without_a_port_that_was_open_before_and_after_its_closing_shows_nothing()
    {
        Watch("watch.closing", 10, closedFrom: 0, closedTo: 7);
        Assert.Equal(Verdict.NotTested, Row("Stop waiting closes the port").Verdict);

        Watch("watch.closing", 10, closedFrom: 4, closedTo: 10);
        Assert.Equal(Verdict.NotTested, Row("Stop waiting closes the port").Verdict);

        Watch("watch.timed", 34, closedFrom: 0, closedTo: 99);
        Assert.Equal(Verdict.NotTested, Row("the 10 minutes close the port").Verdict);
    }

    [Theory]
    [InlineData(600.8, 0, 1, Passed)]
    [InlineData(599.9, 0, 1, Missed)] // Too early
    [InlineData(602.1, 0, 1, Missed)] // Too late
    [InlineData(700, 1, 0, Missed)] // Still open
    [InlineData(300, 0, 0, NotTested)] // Something else ended it
    [InlineData(300, 1, 0, NotTested)] // The time isn't over
    public void The_port_closes_when_the_10_minutes_are_over(
        double elapsed, int isOpen, int isTimeOver, string verdict)
    {
        var timed = _notes["pc.timed"].Numbers;
        (timed["elapsedSeconds"], timed["isOpen"], timed["isTimeOver"]) = (elapsed, isOpen, isTimeOver);

        Assert.Equal(verdict, Row("the 10 minutes close the port").Verdict.ToString());
    }

    [Fact]
    public void A_port_that_still_answers_after_its_time_is_missed()
    {
        Change("watch.timed", 33, 1);

        Assert.Equal(Verdict.Missed, Row("the 10 minutes close the port").Verdict);
    }

    private void Holds(string kind, long each, params string[] who) => HoldsFor(36, kind, each, who);

    private void HoldsFor(int seconds, string kind, long each, params string[] who)
    {
        foreach (var one in who)
        {
            _notes[$"hold.{kind}.{one}"] = new Note
            {
                What = $"hold.{kind}.{one}",
                Numbers =
                {
                    ["fromUs"] = StartUs, ["toUs"] = StartUs + (seconds * Second), ["perSecond"] = 1_600,
                    ["resetsPerSecond"] = 1_500, ["asked"] = 9_000,
                },
                DueUs = [.. Enumerable.Range(1, seconds - 1).Select(i => StartUs + (i * Second))],
                EachSecond = [.. Enumerable.Repeat(each, seconds - 1)],
                DelayUs = [.. Enumerable.Repeat(4L, seconds - 1)],
            };
        }
    }

    private void Tries(string what, params (long AfterUs, long TookUs)[] tries) => _notes[what] = new Note
    {
        What = what,
        Numbers = { ["tries"] = tries.Length },
        DueUs = [.. tries.Select(one => StartUs + one.AfterUs)],
        DelayUs = [.. tries.Select(one => one.TookUs)],
    };

    /// <summary>One try every 0.1 s.</summary>
    private void Watch(string what, int seconds, int closedFrom, int closedTo) => Tries(
        what,
        [
            .. Enumerable.Range(0, seconds * 10)
                .Select(i => (i * Second / 10, i >= closedFrom * 10 && i < closedTo * 10 ? 0L : 1L)),
        ]);

    /// <summary>What came of the first try from that second on.</summary>
    private void Change(string what, int second, long to)
    {
        var note = _notes[what];
        note.DelayUs[Array.FindIndex(note.DueUs, at => at >= StartUs + (second * Second))] = to;
    }
}
