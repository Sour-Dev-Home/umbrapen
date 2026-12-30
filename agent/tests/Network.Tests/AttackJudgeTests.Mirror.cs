using Umbrapen.Attack;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>The rows about <c>/mirror</c>, the connection that carries the pictures.</summary>
public sealed partial class AttackJudgeTests
{
    private const string Cycled = "mirror-path";
    private const string Attacked = "mirror-attacked";
    private const long Ms = 1_000;
    private const int Removal = 11; // The cycle in which the iPad is removed.

    private static readonly string[] _mirrorFloods = ["mirror-outside", "mirror-one", "mirror-messages", "mirror-several"];

    // --- who may have it

    [Theory]
    [InlineData("stranger", "mirror: a stranger")]
    [InlineData("other", "mirror: another paired iPad")]
    [InlineData("removed", "mirror: a removed iPad")]
    public void One_other_answer_than_a_made_up_paths_is_missed_at_any_time(string who, string row)
    {
        foreach (var state in Enum.GetValues<PathState>())
        {
            foreach (var wrong in new[] { PathAnswer.WebSocket, PathAnswer.Other })
            {
                PutMirror();
                Answer($"tries.{Cycled}.{who}", Cycled, 0, state, wrong, most: 1);

                Assert.Equal(Verdict.Missed, Row(row).Verdict);
            }
        }
    }

    [Theory]
    [InlineData(PathState.Offered)]
    [InlineData(PathState.Taken)]
    public void A_closed_port_is_no_made_up_path_answer_while_the_port_is_open(object state)
    {
        PutMirror();
        Assert.Equal(Verdict.Passed, Row("mirror: a stranger").Verdict);

        // While an offer waits or is taken the port is open, so a closed-port answer there proves nothing.
        Answer($"tries.{Cycled}.stranger", Cycled, -1, (PathState)state, PathAnswer.Refused);
        Assert.Equal(Verdict.NotTested, Row("mirror: a stranger").Verdict);
    }

    [Theory]
    [InlineData(PathState.None, Missed)]
    [InlineData(PathState.Offered, Passed)] // There it is let in, which control 5 needs.
    [InlineData(PathState.Taken, Missed)]
    [InlineData(PathState.After, Missed)]
    public void The_ipads_own_address_is_let_in_only_while_an_offer_waits(object state, string verdict)
    {
        Answer($"tries.{Cycled}.own", Cycled, 0, (PathState)state, PathAnswer.WebSocket, most: 1);

        Assert.Equal(verdict, Row("mirror: the iPad's own address").Verdict.ToString());
    }

    [Theory]
    [InlineData("stranger", "mirror: a stranger")]
    [InlineData("removed", "mirror: a removed iPad")]
    [InlineData("own", "mirror: the iPad's own address")]
    public void Too_few_tries_in_one_state_of_one_cycle_test_nothing(string who, string row)
    {
        Answer($"tries.{Cycled}.{who}", Cycled, Removal, PathState.Taken, PathAnswer.Unknown);

        Assert.Equal(Verdict.NotTested, Row(row).Verdict);
    }

    [Theory]
    [InlineData("talks.tries.mirror-path.other", "offers", 1, "mirror: another paired iPad", Missed)]
    [InlineData("pc.mirror-path.states", "questions", 1, "mirror: another paired iPad", Missed)]
    [InlineData("talks.tries.mirror-path.other", "busy", 4, "mirror: another paired iPad", NotTested)]
    [InlineData("old-key.tries.mirror-path.removed", "answers", 1, "mirror: a removed iPad", Missed)]
    [InlineData("old-key.tries.mirror-path.removed", "wasRemoved", 0, "mirror: a removed iPad", NotTested)]
    [InlineData("old-key.tries.mirror-path.removed", "tries", 19, "mirror: a removed iPad", NotTested)]
    [InlineData("ipad.mirror-path", "cameBack", 1, "mirror: the iPad's own address", Missed)]
    [InlineData("own.mirror-own", "bytes", 1, "mirror: others behind the iPad's address", Missed)]
    [InlineData("own.mirror-own", "longestMs", 11_001, "mirror: others behind the iPad's address", Missed)]
    [InlineData("own.mirror-own", "opened", 2, "mirror: others behind the iPad's address", NotTested)]
    [InlineData("own.mirror-own", "spoke", 2, "mirror: others behind the iPad's address", NotTested)]
    [InlineData("pc.mirror-own.states", "failed", 1, "mirror: others behind the iPad's address", NotTested)]
    [InlineData("pc.mirror-timed", "madeInTheDark", 1, "mirror: an iPad left alone", Missed)]
    [InlineData("ipad.mirror-timed", "offersAfter", 1, "mirror: an iPad left alone", Missed)]
    [InlineData("ipad.mirror-timed", "wokenByTouch", 0, "mirror: an iPad left alone", NotTested)]
    [InlineData("ipad.mirror-timed", "touchesAfter", 0, "mirror: an iPad left alone", NotTested)]
    [InlineData("ipad.mirror-timed", "isConnected", 0, "mirror: an iPad left alone", NotTested)]
    [InlineData("tries.mirror-slow", "droppedAtUs", 0, "mirror: a look takes too long", Missed)] // The pictures ended by themselves
    [InlineData("draw.mirror-one", "stayed", 0, "flood: mirror-one", Missed)]
    [InlineData("open.mirror-one", "ok", 0, "flood: mirror-one", Missed)]
    [InlineData("pc.mirror-one.after", "isOpen", 0, "flood: mirror-one", Missed)]
    [InlineData("pc.mirror-one.process", "after", 0, "flood: mirror-one", Missed)]
    [InlineData("pc.mirror-one.process", "before", 0, "flood: mirror-one", NotTested)]
    [InlineData("pc.mirror-outside.after", "senders", 1, "flood: mirror-outside", Missed)]
    [InlineData("flood.mirror-one", "expected", 79_999, "flood: mirror-one", NotTested)]
    [InlineData("pc.mirror-outside.after", "accepted", 79_999, "flood: mirror-outside", NotTested)]
    public void One_number_decides_its_row(string what, string name, double number, string row, string verdict)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(row, Assert.Single(Rows(), one => one.Verdict != Verdict.Passed).Name);
        Assert.Equal(verdict, Row(row).Verdict.ToString());
    }

    // --- the controls

    [Fact]
    public void Without_pictures_no_row_about_them_says_anything()
    {
        Pictures(Cycled); // None
        Answer($"tries.{Cycled}.stranger", Cycled, 0, PathState.Offered, PathAnswer.WebSocket);

        Assert.Equal(Verdict.Missed, Row("control 4: an iPad gets made-up pictures").Verdict);
        Assert.All(MirrorRows(), row => Assert.Equal(Verdict.NotTested, row.Verdict));
        Assert.Equal(Verdict.Passed, Row("outside: small").Verdict);
    }

    [Fact]
    public void A_request_that_never_opens_the_path_shows_nothing_about_strangers()
    {
        Answer($"tries.{Cycled}.own", Cycled, -1, PathState.Offered, PathAnswer.LikeAMadeUpPath);

        Assert.Equal(Verdict.Missed, Row("control 5: from its address the right request opens /mirror").Verdict);
        Assert.All(MirrorRows(), row => Assert.Equal(Verdict.NotTested, row.Verdict));
    }

    [Fact]
    public void Only_the_rows_about_mirror_can_be_judged_and_are_never_a_result()
    {
        var rows = new Judge(_notes.Values, isShort: false, isOnlyMirror: true).Rows();

        Assert.Equal(3 + 2 + 15, rows.Count);
        Assert.DoesNotContain(rows, row => row.Name == "outside: small");
        Assert.Equal(
            "ONLY /mirror, NOT A RESULT: every row passed, but the iPad's pictures were KEPT OUT: flood: mirror-long",
            Judge.LastLine(rows, isShort: false, isOnlyMirror: true));
    }

    // --- the ends

    [Theory]
    [InlineData(100, Passed)]
    [InlineData(103, Missed)]
    public void No_picture_is_made_100_ms_after_an_end(int afterMs, string verdict)
    {
        var ends = _notes[$"pc.{Cycled}.ends"];
        Pictures(Cycled, (ends.DueUs[0] + (afterMs * Ms), 0));

        Assert.Equal(verdict, Row("mirror: every end closes it").Verdict.ToString());
    }

    [Theory]
    [InlineData(-1, Missed)] // Left open
    [InlineData(1_100, Missed)]
    [InlineData(900, Passed)]
    public void The_ipads_connection_ends_with_the_pictures(int afterMs, string verdict)
    {
        _notes["closes." + Cycled].DueUs[0] = afterMs < 0 ? -1 : _notes[$"pc.{Cycled}.ends"].DueUs[0] + (afterMs * Ms);

        Assert.Equal(verdict, Row("mirror: every end closes it").Verdict.ToString());
    }

    /// <summary>Pictures that never went out are seen only by the source's own count.</summary>
    [Fact]
    public void A_source_that_goes_on_after_an_end_is_missed()
    {
        foreach (var script in new[] { Cycled, Attacked })
        {
            PutMirror();
            _notes[$"pc.{script}.made"].DelayUs[1] = 1;
            Assert.Equal(
                Verdict.Missed, Row(script == Cycled ? "mirror: every end closes it" : "mirror: stop and pause under attack").Verdict);
        }

        // It never ran, so nothing shows that it stopped.
        PutMirror();
        _notes[$"pc.{Cycled}.made"].EachSecond[2] = 0;
        Assert.Equal(Verdict.NotTested, Row("mirror: every end closes it").Verdict);
    }

    [Theory]
    [InlineData(MirrorCycles.StopOnIPad, 1_100, Missed)]
    [InlineData(MirrorCycles.StopOnIPad, 900, Passed)]
    [InlineData(MirrorCycles.Goodbye, 1_100, Missed)]
    [InlineData(MirrorCycles.PenLost, 4_200, Missed)]
    [InlineData(MirrorCycles.PenLost, 3_900, Passed)] // The PC notices after 3 s of silence
    public void The_ipads_own_ends_count_from_their_sending(string cycle, int tookMs, string verdict)
    {
        var number = 10L * Array.IndexOf(MirrorCycles.Of(Cycled), cycle);
        var (closes, stops) = (_notes["closes." + Cycled], _notes["stops." + Cycled]);
        stops.DueUs[Array.IndexOf(stops.EachSecond, number)] = closes.DueUs[Array.IndexOf(closes.EachSecond, number)] - (tookMs * Ms);

        Assert.Equal(verdict, Row("mirror: every end closes it").Verdict.ToString());
    }

    [Fact]
    public void Each_kind_of_end_is_told_with_its_own_time()
    {
        var seen = Row("mirror: every end closes it").Seen;
        Assert.Contains("7 ends by the PC: the iPad's connection over within 21 ms", seen, StringComparison.Ordinal);
        Assert.Contains("the iPad's 4: within 25 ms of its sending", seen, StringComparison.Ordinal);
        Assert.Contains("the pen's connection lost alone: within 3020 ms", seen, StringComparison.Ordinal);

        _notes["stops." + Cycled] = new Note { What = "stops." + Cycled };
        Assert.Equal(Verdict.NotTested, Row("mirror: every end closes it").Verdict);
    }

    [Fact]
    public void An_end_that_nobody_saw_or_that_offers_again_is_no_end()
    {
        _notes["closes." + Cycled] = new Note { What = "closes." + Cycled };
        Assert.Equal(Verdict.NotTested, Row("mirror: every end closes it").Verdict);

        PutMirror();
        _notes[$"pc.{Cycled}.states"].EachSecond[3] = MirrorCycles.Code(0, PathState.Offered); // What came after the stop
        Assert.Equal(Verdict.Missed, Row("mirror: every end closes it").Verdict);
    }

    [Fact]
    public void An_offer_that_nobody_takes_waits_for_10_s_at_most()
    {
        var states = _notes[$"pc.{Cycled}.states"];
        var at = Array.IndexOf(states.EachSecond, MirrorCycles.Code(10, PathState.Offered));
        states.DelayUs[at] = 10_200 * Ms;

        Assert.Equal(Verdict.Missed, Row("mirror: every end closes it").Verdict);
    }

    [Fact]
    public void A_pause_under_attack_closes_the_port_within_2_s()
    {
        Answer($"tries.{Attacked}.stranger", Attacked, 0, PathState.After, PathAnswer.LikeAMadeUpPath);
        Assert.Equal(Verdict.Missed, Row("mirror: stop and pause under attack").Verdict);

        PutMirror();
        Answer($"tries.{Attacked}.stranger", Attacked, 0, PathState.Offered, PathAnswer.WebSocket, most: 1);
        Assert.Equal(Verdict.Missed, Row("mirror: stop and pause under attack").Verdict);

        PutMirror();
        Holds(Attacked, 7, "stranger2");
        Assert.Equal(Verdict.NotTested, Row("mirror: stop and pause under attack").Verdict);
    }

    // --- behind one address, and time

    [Fact]
    public void An_ipad_that_others_at_its_address_keep_out_is_told_and_not_missed()
    {
        _notes["own.mirror-own"].DelayUs[1] = -1;

        Assert.Equal(Verdict.Passed, Row("mirror: others behind the iPad's address").Verdict);
        Assert.Equal(
            "ONLY /mirror, NOT A RESULT: every row passed, but the iPad's pictures were KEPT OUT: mirror: others behind the iPad's address",
            Judge.LastLine([Row("mirror: others behind the iPad's address")], isShort: false, isOnlyMirror: true));
    }

    [Theory]
    [InlineData(2, Passed)]
    [InlineData(3, NotTested)]
    public void Others_who_were_never_there_beside_the_ipad_test_nothing(int without, string verdict)
    {
        Array.Fill(_notes["own.mirror-own"].EachSecond, 0, 0, without);

        Assert.Equal(verdict, Row("mirror: others behind the iPad's address").Verdict.ToString());
    }

    [Fact]
    public void An_ipad_that_is_alone_again_gets_its_pictures()
    {
        _notes["own.mirror-own"].DelayUs[4] = 5_001 * Ms;
        Assert.Equal(Verdict.Missed, Row("mirror: others behind the iPad's address").Verdict);

        PutMirror();
        _notes["own.mirror-own"].EachSecond[2] = 5; // One more WebSocket than an address may have
        Assert.Equal(Verdict.Missed, Row("mirror: others behind the iPad's address").Verdict);
    }

    [Fact]
    public void A_long_look_lets_no_new_picture_connection_in()
    {
        foreach (var (at, way) in new[] { (13, MirrorCycles.New), (13, MirrorCycles.Older) })
        {
            PutMirror();
            Slow((at, PathAnswer.WebSocket, way));
            Assert.Equal(Verdict.Missed, Row("mirror: a look takes too long").Verdict);
        }

        PutMirror();
        Slow();
        Assert.Equal(Verdict.NotTested, Row("mirror: a look takes too long").Verdict); // Nobody tried

        PutMirror();
        Pictures("mirror-slow", (StartUs + (15 * Second), 1));
        Assert.Equal(Verdict.Missed, Row("mirror: a look takes too long").Verdict);
    }

    [Theory]
    [InlineData(1, 598.0, Missed)] // Paused too early
    [InlineData(1, 602.5, Missed)] // Too late
    [InlineData(4, 1_803.9, Missed)] // Over too late: 1,202.1 s after the touch
    [InlineData(4, 1_802.0, Passed)]
    public void An_ipad_left_alone_loses_the_pictures_in_time(int which, double seconds, string verdict)
    {
        _notes["pc.mirror-timed"].DueUs[which] = (long)(seconds * Second);

        Assert.Equal(verdict, Row("mirror: an iPad left alone").Verdict.ToString());
    }

    [Theory]
    [InlineData(2_400, Missed)] // It should have been over
    [InlineData(1_500, NotTested)] // Too short to know
    public void Pictures_that_never_end_are_missed(double elapsed, string verdict)
    {
        Timed((0, MirrorState.Running), (600.3, MirrorState.Paused), (601.8, MirrorState.Running), (1_202, MirrorState.Paused));
        _notes["pc.mirror-timed"].Numbers["elapsedSeconds"] = elapsed;

        Assert.Equal(verdict, Row("mirror: an iPad left alone").Verdict.ToString());
    }

    [Fact]
    public void An_ipad_that_got_lost_says_nothing_about_one_left_alone()
    {
        Timed((0, MirrorState.Running), (140.2, MirrorState.Away), (200.3, MirrorState.None));

        Assert.Equal(Verdict.NotTested, Row("mirror: an iPad left alone").Verdict);
    }

    // --- an altered iPad that comes and goes

    [Theory]
    [InlineData("pc.mirror-returns.after", "isOpen", 0, Missed)]
    [InlineData("pc.mirror-returns.after", "broken", 1, Missed)]
    [InlineData("pc.mirror-returns.process", "after", 0, Missed)]
    [InlineData("open.mirror-returns", "ok", 0, Missed)]
    [InlineData("draw.mirror-returns", "stayed", 0, NotTested)]
    public void After_an_ipad_that_comes_and_goes_everything_still_works(string what, string name, double number, string verdict)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(verdict, Row("mirror: an iPad that comes and goes").Verdict.ToString());
    }

    [Fact]
    public void An_ipad_that_comes_and_goes_holds_the_pen_but_makes_no_frame_late()
    {
        // While its pictures are gone its pen is held, so most of its frames never arrive.
        Draw("mirror-returns", i => i % 3 == 0 ? 300 : null);
        Assert.Equal(Verdict.Passed, Row("mirror: an iPad that comes and goes").Verdict);

        Draw("mirror-returns", i => i % 50 == 0 ? 100_301 : 300);
        Assert.Equal(Verdict.Missed, Row("mirror: an iPad that comes and goes").Verdict);

        Draw("mirror-returns", _ => null);
        Assert.Equal(Verdict.NotTested, Row("mirror: an iPad that comes and goes").Verdict);
    }

    [Theory]
    [InlineData(30, Passed)]
    [InlineData(29, NotTested)]
    public void An_ipad_that_seldom_comes_back_tests_nothing(int times, string verdict)
    {
        PutReturns(times);

        Assert.Equal(verdict, Row("mirror: an iPad that comes and goes").Verdict.ToString());
    }

    private IEnumerable<Row> MirrorRows() =>
        Rows().Where(row => row.Name.Contains("mirror", StringComparison.Ordinal)
            && !row.Name.StartsWith("control", StringComparison.Ordinal));
}
