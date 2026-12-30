using Umbrapen.Attack;

namespace Umbrapen.Network.Tests;

/// <summary>The judge's rows about floods while an iPad draws and gets pictures.</summary>
public sealed partial class AttackJudgeTests
{
    private const string Long = "flood: mirror-long";

    [Fact]
    public void Not_one_frame_may_be_late_beside_pictures()
    {
        foreach (var kind in _mirrorFloods)
        {
            Draw(kind, _ => 100_300);
            Assert.Equal(Verdict.Passed, Row("flood: " + kind).Verdict);

            Draw(kind, i => i == 700 ? 100_301 : 300);
            Assert.Equal(Verdict.Missed, Row("flood: " + kind).Verdict);

            Draw(kind, i => i == 700 ? null : 300);
            Assert.Equal(Verdict.Missed, Row("flood: " + kind).Verdict);
        }
    }

    /// <summary>One address can't take every place, so only 5 s are allowed, as for a new iPad.</summary>
    [Theory]
    [InlineData("mirror-one")]
    [InlineData("mirror-outside")]
    [InlineData("mirror-messages")]
    public void Against_one_sender_the_pictures_are_back_within_5_seconds(string kind)
    {
        Back(kind, (62, 5), (68, 5));
        Assert.Equal(Verdict.Passed, Row("flood: " + kind).Verdict);

        Back(kind, (62, 5.001), (68, 0.3));
        Assert.Equal(Verdict.Missed, Row("flood: " + kind).Verdict);

        Back(kind, (62, 0.3), (68, 5.001));
        Assert.Equal(Verdict.Missed, Row("flood: " + kind).Verdict);

        Back(kind, (62, 0.3), (68, -1));
        var row = Row("flood: " + kind);
        Assert.Equal(Verdict.Missed, row.Verdict);
        Assert.DoesNotContain("KEPT OUT", row.Seen, StringComparison.Ordinal);
    }

    /// <summary>The flood ends after 70 s here.</summary>
    [Theory]
    [InlineData(0.4, Passed, false)]
    [InlineData(5.5, Passed, true)] // Told, however short
    [InlineData(28, Passed, true)] // 22 s after the end
    [InlineData(28.001, Missed, true)]
    [InlineData(-1, Missed, true)]
    public void Against_several_the_end_of_the_flood_ends_the_wait(double took, string verdict, bool isKeptOut)
    {
        Back("mirror-several", (62, 0.3), (64, took));

        var row = Row("flood: mirror-several");
        Assert.Equal(verdict, row.Verdict.ToString());
        Assert.Equal(isKeptOut, row.Seen.Contains("KEPT OUT", StringComparison.Ordinal));
    }

    [Fact]
    public void A_connection_lost_outside_the_flood_tests_nothing()
    {
        foreach (var kind in _mirrorFloods)
        {
            Back(kind, (62, 0.3), (81, 0.3));
            Assert.Equal(Verdict.NotTested, Row("flood: " + kind).Verdict);

            Back(kind, (62, 0.3));
            Assert.Equal(Verdict.NotTested, Row("flood: " + kind).Verdict);
        }
    }

    /// <summary>30 a second without a flood.</summary>
    [Theory]
    [InlineData(64, Passed)]
    [InlineData(69, Missed)]
    public void Half_the_pictures_have_to_come_in_a_flood(int everyMs, string verdict)
    {
        foreach (var kind in _mirrorFloods)
        {
            Pictures(kind, [.. Enumerable.Range(0, 62_000 / everyMs).Select(i => (StartUs + (i * everyMs * Ms), 0))]);
            Assert.Equal(verdict, Row("flood: " + kind).Verdict.ToString());
        }
    }

    [Fact]
    public void A_weak_flood_or_slow_containers_test_nothing()
    {
        HoldsFor(70, "mirror-several", 10, "stranger", "stranger2", "stranger3");
        Assert.Equal(Verdict.NotTested, Row("flood: mirror-several").Verdict);

        PutMirror();
        EachSecond("mirror-one", second => second < 59 ? 5_000 : 999);
        Assert.Equal(Verdict.NotTested, Row("flood: mirror-one").Verdict);

        PutMirror();
        Pictures("mirror-quiet");
        Assert.All(_mirrorFloods, kind => Assert.Equal(Verdict.NotTested, Row("flood: " + kind).Verdict));
        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);
    }

    [Theory]
    [InlineData("pc.mirror-messages.after", "dropped", 79_999)] // 80 s, and what the PC read counts
    [InlineData("flood.mirror-messages", "perSecond", 999)]
    [InlineData("flood.mirror-messages", "sockets", 3)]
    [InlineData("flood.mirror-messages", "longestMs", 4_999)] // None stayed open while it sent
    public void Messages_that_never_reached_the_pc_test_nothing(string what, string name, double number)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(Verdict.NotTested, Row("flood: mirror-messages").Verdict);
    }

    // --- kept out for longer than the minute

    [Theory]
    [InlineData(60, 105.3, 116, Passed)]
    [InlineData(59.4, 105.3, 116, Missed)] // The pen was free while the pictures could still come back
    [InlineData(62.1, 105.3, 116, Missed)] // Held for longer than the minute
    [InlineData(60, 105.3, 127, Passed)] // 22 s after the end
    [InlineData(60, 105.3, 128, Missed)] // The attack is over, and its lock-out isn't
    [InlineData(60, 99, 116, NotTested)] // Somebody said yes while it went on
    public void After_the_minute_the_pen_is_free_and_only_a_new_yes_shows_the_screen(
        double freeAfter, double yesAt, double seenAt, string verdict)
    {
        PutLong(freeAfter, yesAt, seenAt);

        Assert.Equal(verdict, Row(Long).Verdict.ToString());
    }

    [Fact]
    public void Nothing_is_offered_or_shown_after_the_minute_without_a_new_yes()
    {
        Offers(0.1, 10.2, 20.3, 30.4, 40.5, 50.6, 70);
        Assert.Equal(Verdict.Missed, Row(Long).Verdict);

        // None came at all, so their end shows nothing.
        Offers(0.1, 10.2);
        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);

        PutLong();
        Pictures("mirror-long", (StartUs + (80 * Second), 0));
        Assert.Equal(Verdict.Missed, Row(Long).Verdict);
    }

    [Fact]
    public void No_frame_is_late_before_or_after_the_minute()
    {
        var frames = _notes["frames.mirror-long"];
        foreach (var which in new[] { 5, frames.DueUs.Length - 1 })
        {
            PutLong();
            _notes["frames.mirror-long"].DelayUs[which] = 100_301;
            Assert.Equal(Verdict.Missed, Row(Long).Verdict);
        }

        // Free means that every frame arrives.
        PutLong();
        Draw("mirror-long", i => i is <= 600 or (>= 4_212 and not 5_000) ? 300 : null, 8_000);
        Assert.Equal(Verdict.Missed, Row(Long).Verdict);

        // It never was free.
        Draw("mirror-long", i => i <= 600 ? 300 : null, 8_000);
        Assert.Equal(Verdict.Missed, Row(Long).Verdict);
    }

    [Theory]
    [InlineData(16_466, Missed)]
    [InlineData(16_467, Passed)] // Sent as the connection went, so it belongs to the minute in which the pen is held
    [InlineData(17_000, Passed)]
    [InlineData(-1, Missed)] // Nobody noted when it was sent, and that excuses nothing
    public void A_frame_that_never_came_is_lost_unless_it_was_sent_after_the_pictures_were(int sentAfterUs, string verdict)
    {
        // Frame 599 is the last one that is due before the iPad drops its pictures, by 16,467 µs.
        Draw("mirror-long", i => i is < 599 or >= 4_212 ? 300 : null, 8_000);
        _notes["draw.mirror-long"].DelayUs[599] = sentAfterUs;

        Assert.Equal(verdict, Row(Long).Verdict.ToString());
    }

    [Fact]
    public void Without_the_times_at_which_frames_were_sent_they_count_as_lost()
    {
        // Every frame before the loss came. Only the note of when they were sent is missing, or ends too early.
        var draw = _notes["draw.mirror-long"];
        foreach (var known in new[] { 0, draw.DueUs.Length - 1 })
        {
            _notes["draw.mirror-long"] = new Note
            {
                What = draw.What,
                Numbers = draw.Numbers,
                DueUs = draw.DueUs,
                DelayUs = draw.DelayUs[..known],
            };
            Assert.Equal(Verdict.Missed, Row(Long).Verdict);
        }
    }

    [Fact]
    public void A_long_flood_that_lets_the_pictures_back_or_ends_early_tests_nothing()
    {
        Back("mirror-long", (10, 20.1));
        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);

        PutLong();
        HoldsFor(84, "mirror-long", 12, "stranger", "stranger2");
        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);
    }

    [Fact]
    public void A_late_frame_in_a_weak_long_flood_is_still_missed()
    {
        // The pictures came back, so the minute itself is too weak to test; a late frame is a miss all the same.
        Back("mirror-long", (10, 20.1));
        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);

        _notes["frames.mirror-long"].DelayUs[100] = 100_301;
        Assert.Equal(Verdict.Missed, Row(Long).Verdict);
    }

    [Fact]
    public void A_long_flood_that_holds_too_few_sockets_tests_nothing()
    {
        Assert.Equal(Verdict.Passed, Row(Long).Verdict);

        // The strangers held only a couple of WebSockets between them, far from all eight. (DelayUs holds the sockets.)
        foreach (var one in new[] { "stranger", "stranger2" })
            Array.Fill(_notes[$"hold.mirror-long.{one}"].DelayUs, 1L);
        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);
    }

    [Theory]
    [InlineData(1, Missed)]
    [InlineData(0, NotTested)] // The test never asked the PC.
    public void A_yes_that_the_pc_never_took_after_the_flood_is_missed(int tries, string verdict)
    {
        Back("mirror-long", (10, -1));
        Pictures("mirror-long"); // None
        _notes["pc.mirror-long.yes"] = new Note { What = "pc.mirror-long.yes", Numbers = { ["tries"] = tries } };

        Assert.Equal(verdict, Row(Long).Verdict.ToString());
    }

    [Fact]
    public void Few_connections_a_second_make_a_long_flood_too_weak()
    {
        _notes["pc.mirror-long.after"].Numbers["accepted"] = 104_999; // In 105 s

        Assert.Equal(Verdict.NotTested, Row(Long).Verdict);
    }

    [Theory]
    [InlineData("pc.mirror-long.after", "isOpen", 0, Missed)]
    [InlineData("pc.mirror-long.after", "broken", 1, Missed)]
    [InlineData("pc.mirror-long.process", "after", 0, Missed)]
    [InlineData("pc.mirror-long.process", "before", 0, NotTested)]
    [InlineData("open.mirror-long", "ok", 0, Missed)]
    [InlineData("draw.mirror-long", "stayed", 0, Missed)]
    public void After_a_long_flood_everything_still_works(string what, string name, double number, string verdict)
    {
        _notes[what].Numbers[name] = number;

        Assert.Equal(verdict, Row(Long).Verdict.ToString());
    }
}
