using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Tests.Pen;

public sealed class StrokeFollowerTests : IDisposable
{
    private const long Ms = 1_000;
    private const long Now = 50_000 * Ms;

    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private uint _seq = 100;

    public StrokeFollowerTests()
    {
        _follower = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000));
        _follower.SetSurface(1, 100, 100);
    }

    public void Dispose() => _pen.Dispose();

    [Fact]
    public void A_stroke_touches_moves_and_rises()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 0.25f), Sample(PenPhase.Move, 0.2f, 0.5f));
        Frame(1, Sample(PenPhase.Move, 0.3f, 1f));
        Frame(1, Sample(PenPhase.Up, 0.3f, 0));
        Frame(1, Sample(PenPhase.Leave, 0.3f, 0));

        Assert.Equal(["touch 100 256", "touch 200 512", "touch 300 1024", "hover 300", "away"], _pen.Log);
    }

    [Fact]
    public void Each_sample_that_reached_the_pen_is_reported_after_the_pen_took_it()
    {
        // The sample's time, and how much the pen had taken by then.
        List<(ulong, int)> reported = [];
        void Report(ulong timeUs, bool unchanged) => reported.Add((timeUs, _pen.Log.Count));
        Message.PenFrame Timed(uint seq, PenPhase phase, ulong timeUs) =>
            Make(seq, 1, Sample(phase, 0.1f, 0.5f) with { TimeUs = timeUs });

        _follower.Apply(Timed(10, PenPhase.Down, 1), Now, Report);
        // Older than the one before, then the end, its repeat, and a move after the end.
        _follower.Apply(Timed(9, PenPhase.Move, 2), Now, Report);
        _follower.Apply(Timed(11, PenPhase.Up, 3), Now, Report);
        _follower.Apply(Timed(12, PenPhase.Up, 4), Now, Report);
        _follower.Apply(Timed(13, PenPhase.Move, 5), Now, Report);
        _follower.Apply(Timed(14, PenPhase.Leave, 6), Now, Report);
        _follower.Apply(Timed(15, PenPhase.Leave, 7), Now, Report);

        Assert.Equal([(1UL, 1), (3UL, 2), (6UL, 3)], reported);
    }

    [Fact]
    public void A_refused_sample_is_not_reported_and_the_pen_is_followed_as_before()
    {
        List<ulong> reported = [];
        _pen.Refuses = true;

        foreach (var (seq, phase) in new[] { (10u, PenPhase.Down), (11u, PenPhase.Up), (12u, PenPhase.Leave) })
            _follower.Apply(Make(seq, 1, Sample(phase, 0.1f, 1)), Now, (timeUs, _) => reported.Add(timeUs));

        Assert.Empty(reported);
        // The raise and the lift happen whatever the sink said about the contact.
        Assert.Equal(["touch 100 1024", "hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void A_state_the_pen_already_has_is_reported_as_unchanged()
    {
        List<bool> reported = [];
        void Report(ulong timeUs, bool unchanged) => reported.Add(unchanged);

        _follower.Apply(Make(10, 1, Sample(PenPhase.Down, 0.1f, 1)), Now, Report);
        _follower.Apply(Make(11, 1, Sample(PenPhase.Move, 0.1f, 1)), Now, Report);
        _follower.Apply(Make(12, 1, Sample(PenPhase.Move, 0.2f, 1)), Now, Report);

        Assert.Equal([false, true, false], reported);
    }

    [Fact]
    public void Tilt_and_buttons_are_passed_on()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 0.5f) with
        {
            AltitudeRad = MathF.PI / 4,
            AzimuthRad = 0,
            Traits = SampleTraits.Barrel | SampleTraits.Eraser,
        });

        Assert.Equal((45, 0, PenButtons.Barrel | PenButtons.Eraser), (_pen.Last.TiltXDeg, _pen.Last.TiltYDeg, _pen.Last.Buttons));
    }

    [Fact]
    public void Nothing_moves_before_the_surface_is_known()
    {
        var stream = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000));

        stream.Apply(Make(1, 1, Sample(PenPhase.Down, 0.1f, 1)), Now);

        Assert.Empty(_pen.Log);
    }

    [Fact]
    public void A_late_or_repeated_frame_is_dropped()
    {
        _follower.Apply(Make(10, 1, Sample(PenPhase.Down, 0.1f, 1)), Now);
        _follower.Apply(Make(12, 1, Sample(PenPhase.Move, 0.3f, 1)), Now);
        _follower.Apply(Make(11, 1, Sample(PenPhase.Move, 0.2f, 1)), Now);
        _follower.Apply(Make(12, 1, Sample(PenPhase.Move, 0.9f, 1)), Now);

        Assert.Equal(["touch 100 1024", "touch 300 1024"], _pen.Log);
    }

    [Fact]
    public void The_first_frame_may_have_any_number_and_numbers_wrap()
    {
        _follower.Apply(Make(uint.MaxValue, 1, Sample(PenPhase.Down, 0.1f, 1)), Now);
        _follower.Apply(Make(0, 1, Sample(PenPhase.Move, 0.2f, 1)), Now);

        Assert.Equal(2, _pen.Log.Count);
    }

    [Fact]
    public void Repeated_ends_count_once_and_nothing_revives_an_ended_stroke()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        for (var i = 0; i < 3; i++)
            Frame(1, Sample(PenPhase.Up, 0.1f, 0));
        Frame(1, Sample(PenPhase.Move, 0.5f, 1));

        Assert.Equal(["touch 100 1024", "hover 100"], _pen.Log);
    }

    [Fact]
    public void Cancel_raises_the_pen_like_Up()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(1, Sample(PenPhase.Cancel, 0.1f, 0));

        Assert.Equal(["touch 100 1024", "hover 100"], _pen.Log);
    }

    [Fact]
    public void A_stroke_whose_Down_was_lost_starts_at_its_first_Move()
    {
        Frame(1, Sample(PenPhase.Move, 0.2f, 1));

        Assert.Equal(["touch 200 1024"], _pen.Log);
    }

    [Theory]
    [InlineData((ushort)2)]
    [InlineData((ushort)0)] // The counter wraps, so a smaller number is just as new.
    public void A_new_stroke_raises_a_pen_that_is_still_down(ushort next)
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(next, Sample(PenPhase.Down, 0.75f, 1));

        Assert.Equal(["touch 100 1024", "hover 100", "touch 750 1024"], _pen.Log);
    }

    [Fact]
    public void The_pen_can_hover_and_leave_more_than_once()
    {
        for (var i = 0; i < 2; i++)
        {
            Frame(0, Sample(PenPhase.Hover, 0.1f, 0));
            Frame(0, Sample(PenPhase.Leave, 0.1f, 0));
            Frame(0, Sample(PenPhase.Leave, 0.1f, 0));
        }

        Assert.Equal(["hover 100", "away", "hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void A_hover_ends_a_stroke_whose_Up_was_lost()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(1, Sample(PenPhase.Hover, 0.4f, 0));

        Assert.Equal(["touch 100 1024", "hover 400"], _pen.Log);
    }

    [Fact]
    public void Predicted_samples_never_move_the_pen()
    {
        var predicted = new[] { Sample(PenPhase.Move, 0.9f, 1) };
        var frame = Make(1, 1, Sample(PenPhase.Down, 0.1f, 1)) with { Predicted = predicted };

        _follower.Apply(frame, Now);

        Assert.Equal(["touch 100 1024"], _pen.Log);
    }

    [Fact]
    public void Without_frames_the_pen_rises_after_100_ms_and_leaves_after_250_ms()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));

        _follower.Tick(Now + (100 * Ms) - 1);
        Assert.Equal(["touch 100 1024"], _pen.Log);
        _follower.Tick(Now + (100 * Ms));
        _follower.Tick(Now + (250 * Ms) - 1);
        Assert.Equal(["touch 100 1024", "hover 100"], _pen.Log);
        _follower.Tick(Now + (250 * Ms));
        _follower.Tick(Now + (400 * Ms));
        Assert.Equal(["touch 100 1024", "hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void A_pen_held_still_for_5_s_is_not_raised()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        for (var at = 25 * Ms; at <= 5_000 * Ms; at += 25 * Ms)
        {
            _follower.Tick(Now + at);
            _follower.Apply(Make(_seq++, 1, Sample(PenPhase.Move, 0.1f, 1)), Now + at);
        }

        Assert.DoesNotContain(_pen.Log, entry => !entry.StartsWith("touch", StringComparison.Ordinal));
    }

    [Fact]
    public void Late_frames_do_not_keep_the_pen_down()
    {
        _follower.Apply(Make(50, 1, Sample(PenPhase.Down, 0.1f, 1)), Now);

        _follower.Apply(Make(49, 1, Sample(PenPhase.Move, 0.1f, 1)), Now + (90 * Ms));
        _follower.Tick(Now + (100 * Ms));

        Assert.Equal("hover 100", _pen.Log[^1]);
    }

    [Fact]
    public void After_a_gap_in_the_network_the_same_stroke_goes_on()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _follower.Tick(Now + (150 * Ms));

        _follower.Apply(Make(_seq++, 1, Sample(PenPhase.Move, 0.4f, 1)), Now + (160 * Ms));

        Assert.Equal(["touch 100 1024", "hover 100", "touch 400 1024"], _pen.Log);
    }

    [Fact]
    public void An_interrupted_stroke_does_not_go_on_but_the_next_one_draws()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));

        _follower.Interrupt();
        Assert.Equal(["touch 100 1024", "away"], _pen.Log);
        Frame(1, Sample(PenPhase.Move, 0.2f, 1));
        Frame(1, Sample(PenPhase.Up, 0.2f, 0));
        Assert.Equal(2, _pen.Log.Count);

        Frame(2, Sample(PenPhase.Down, 0.3f, 1));
        Frame(2, Sample(PenPhase.Move, 0.4f, 1));
        Assert.Equal(["touch 300 1024", "touch 400 1024"], _pen.Log[2..]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stroke_that_began_during_the_interruption_does_not_start_halfway(bool inANewSession)
    {
        _follower.Interrupt();
        if (inANewSession)
        {
            _follower.End();
            _follower.SetSurface(1, 100, 100);
        }

        // Its Down was dropped by the owner.
        Frame(1, Sample(PenPhase.Move, 0.2f, 1));
        Assert.Empty(_pen.Log);

        Frame(1, Sample(PenPhase.Up, 0.2f, 0));
        Frame(2, Sample(PenPhase.Down, 0.3f, 1));
        Assert.Equal(["touch 300 1024"], _pen.Log);
    }

    [Fact]
    public void A_hovering_pen_is_taken_away_by_an_interruption()
    {
        Frame(0, Sample(PenPhase.Hover, 0.1f, 0));

        _follower.Interrupt();

        Assert.Equal(["hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void An_interruption_that_fails_is_made_good_and_the_stroke_still_does_not_go_on()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _pen.Fails = true;
        Assert.Throws<InvalidOperationException>(_follower.Interrupt);
        _pen.Fails = false;

        Frame(1, Sample(PenPhase.Move, 0.2f, 1));

        Assert.Equal(["touch 100 1024", "away"], _pen.Log);
    }

    [Fact]
    public void A_failed_interruption_is_retried_by_the_watchdog_alone_until_the_pen_is_away()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _pen.Fails = true;
        Assert.Throws<InvalidOperationException>(_follower.Interrupt);
        // Before any timeout of a silent pen, so only the owed lift can be what is tried.
        Assert.Throws<InvalidOperationException>(() => _follower.Tick(Now));
        _pen.Fails = false;

        _follower.Tick(Now);

        Assert.Equal(["touch 100 1024", "away"], _pen.Log);
    }

    [Fact]
    public void End_lifts_the_pen_and_the_next_session_starts_afresh()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));

        _follower.End();
        Assert.Equal(["touch 100 1024", "away"], _pen.Log);
        _follower.Apply(Make(5, 1, Sample(PenPhase.Down, 0.2f, 1)), Now);
        Assert.Equal(2, _pen.Log.Count);
        _follower.SetSurface(1, 100, 100);
        _follower.Apply(Make(5, 1, Sample(PenPhase.Down, 0.2f, 1)), Now);

        Assert.Equal("touch 200 1024", _pen.Log[^1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_lift_that_fails_is_tried_again(bool atTheEnd)
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _pen.Fails = true;
        Assert.Throws<InvalidOperationException>(() =>
        {
            if (atTheEnd)
                _follower.End();
            else
                _follower.Tick(Now + (100 * Ms));
        });
        _pen.Fails = false;

        _follower.Tick(Now + (101 * Ms));

        Assert.Equal(atTheEnd ? "away" : "hover 100", _pen.Log[^1]);
    }

    [Fact]
    public void A_failed_Up_is_made_good_while_frames_keep_coming()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _pen.Fails = true;
        Assert.Throws<InvalidOperationException>(() => Frame(1, Sample(PenPhase.Up, 0.1f, 0)));
        _pen.Fails = false;

        Frame(1, Sample(PenPhase.Move, 0.2f, 1));

        Assert.Equal(["touch 100 1024", "hover 100"], _pen.Log);
    }

    [Fact]
    public void A_failed_lift_at_the_end_does_not_join_two_sessions()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _pen.Fails = true;
        Assert.Throws<InvalidOperationException>(_follower.End);
        _pen.Fails = false;

        _follower.SetSurface(1, 100, 100);
        Frame(1, Sample(PenPhase.Down, 0.5f, 1));

        Assert.Equal(["touch 100 1024", "away", "touch 500 1024"], _pen.Log);
    }

    [Fact]
    public void A_failed_lift_is_tried_again_when_the_clock_has_just_started()
    {
        _follower.Apply(Make(1, 1, Sample(PenPhase.Down, 0.1f, 1)), 0);
        _pen.Fails = true;
        Assert.Throws<InvalidOperationException>(_follower.End);
        _pen.Fails = false;

        _follower.Tick(1 * Ms);

        Assert.Equal("away", _pen.Log[^1]);
    }

    [Fact]
    public void A_pen_that_cannot_be_raised_is_still_taken_away()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        _pen.FailsToHover = true;
        Assert.Throws<InvalidOperationException>(() => _follower.Tick(Now + (100 * Ms)));

        _follower.Tick(Now + (250 * Ms));

        Assert.Equal("away", _pen.Log[^1]);
    }

    [Theory]
    [InlineData(PenPhase.Up)]
    [InlineData(PenPhase.Cancel)]
    public void After_a_stroke_the_next_one_draws(PenPhase end)
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(1, Sample(end, 0.1f, 0));
        Frame(2, Sample(PenPhase.Down, 0.5f, 1));

        Assert.Equal("touch 500 1024", _pen.Log[^1]);
    }

    [Fact]
    public void A_new_session_may_use_the_number_of_an_ended_stroke()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(1, Sample(PenPhase.Up, 0.1f, 0));
        _follower.End();
        _follower.SetSurface(1, 100, 100);

        Frame(1, Sample(PenPhase.Down, 0.5f, 1));

        Assert.Equal("touch 500 1024", _pen.Log[^1]);
    }

    [Fact]
    public void An_older_surface_size_is_ignored()
    {
        _follower.SetSurface(3, 100, 100);
        _follower.SetSurface(2, 200, 100);

        Frame(1, Sample(PenPhase.Down, 0.1f, 1));

        Assert.Equal(["touch 100 1024"], _pen.Log);
    }

    [Fact]
    public void A_new_surface_size_raises_the_pen_so_that_it_draws_no_jump()
    {
        Frame(1, Sample(PenPhase.Down, 0.5f, 1));

        _follower.SetSurface(2, 100, 100);
        Assert.Equal(["touch 500 1024"], _pen.Log);
        _follower.SetSurface(3, 200, 100);

        Assert.Equal(["touch 500 1024", "hover 500"], _pen.Log);
    }

    [Fact]
    public void A_flood_of_samples_is_cut_to_1000_a_second()
    {
        var full = Enumerable.Repeat(Sample(PenPhase.Move, 0.1f, 1), 25).ToArray();
        for (var i = 0; i < 100; i++)
            Frame(1, full);
        Assert.Equal(250, _pen.Log.Count); // What a network pause of 250 ms may hold back.

        for (var i = 0; i < 100; i++)
            _follower.Apply(Make(_seq++, 1, full), Now + (100 * Ms));

        Assert.Equal(350, _pen.Log.Count);
    }

    [Fact]
    public void Each_change_of_tool_costs_as_much_as_20_samples_more()
    {
        var hover = Sample(PenPhase.Hover, 0.1f, 0);
        void Alternate(long nowUs)
        {
            for (var i = 0; i < 100; i++)
            {
                var traits = _seq % 2 == 0 ? SampleTraits.Eraser : SampleTraits.None;
                _follower.Apply(Make(_seq++, 1, hover with { Traits = traits }), nowUs);
            }
        }

        Alternate(Now);
        Assert.Equal(13, _pen.States.Count(s => s.Contact == PenContact.Hover)); // 12 changes, of the burst of 250.

        _follower.End(); // Reconnecting gains nothing.
        _follower.SetSurface(1, 100, 100);
        _seq++; // It goes on with the other tool than it ended with, which is a change too.
        Alternate(Now + (100 * Ms));

        Assert.Equal(18, _pen.States.Count(s => s.Contact == PenContact.Hover));
    }

    [Theory]
    [InlineData(PenPhase.Down, true)]
    [InlineData(PenPhase.Move, true)]
    [InlineData(PenPhase.Up, false)]
    [InlineData(PenPhase.Cancel, false)]
    [InlineData(PenPhase.Hover, false)]
    [InlineData(PenPhase.Leave, false)]
    public void For_taps_a_stroke_is_open_from_a_down_or_move_until_its_end(PenPhase last, bool isOpen)
    {
        Assert.False(_follower.IsStrokeOpen(Now));
        Frame(1, Sample(PenPhase.Down, 0.1f, 0.5f));
        Frame(1, Sample(last, 0.1f, 0.5f));

        Assert.Equal(isOpen, _follower.IsStrokeOpen(Now));
    }

    [Fact]
    public void For_taps_a_stroke_stays_open_for_250_ms_after_the_watchdog_raised_the_pen()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 0.5f));
        _follower.Tick(Now + (100 * Ms));

        Assert.True(_follower.IsStrokeOpen(Now + (250 * Ms) - 1));
        Assert.False(_follower.IsStrokeOpen(Now + (250 * Ms)));
    }

    [Fact]
    public void For_taps_an_interrupted_stroke_is_still_open()
    {
        _follower.Interrupt();

        Frame(1, Sample(PenPhase.Move, 0.1f, 0.5f));

        Assert.True(_follower.IsStrokeOpen(Now));
    }

    [Theory]
    [InlineData(PenPhase.Down, true)]
    [InlineData(PenPhase.Move, true)]
    [InlineData(PenPhase.Up, false)]
    public void For_taps_a_contact_is_open_before_the_surface_is_known(PenPhase last, bool isOpen)
    {
        var follower = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000));

        follower.Apply(Make(1, 1, Sample(PenPhase.Down, 0.1f, 0.5f)), Now);
        follower.Apply(Make(2, 1, Sample(last, 0.1f, 0.5f)), Now);

        Assert.Equal(isOpen, follower.IsStrokeOpen(Now));
        Assert.False(follower.IsStrokeOpen(Now + (250 * Ms)));
        Assert.Empty(_pen.Log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void For_taps_a_stroke_is_open_while_the_pen_touches_or_a_raise_is_owed(bool raiseFails)
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 0.5f));
        _pen.FailsToHover = raiseFails;
        if (raiseFails)
            Assert.Throws<InvalidOperationException>(() => Frame(1, Sample(PenPhase.Up, 0.1f, 0)));

        Assert.True(_follower.IsStrokeOpen(Now + (10_000 * Ms)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stroke_keeps_the_tool_of_its_first_contact_sample(bool eraser)
    {
        var first = eraser ? SampleTraits.Eraser : SampleTraits.None;
        var later = eraser ? SampleTraits.None : SampleTraits.Eraser;
        Frame(1, Sample(PenPhase.Down, 0.1f, 1) with { Traits = first });
        Frame(1, Sample(PenPhase.Move, 0.2f, 1) with { Traits = later });
        // Raised by the watchdog, then the same stroke goes on: still the same tool.
        _follower.Tick(Now + (100 * Ms));
        Frame(1, Sample(PenPhase.Move, 0.3f, 1) with { Traits = later });

        var tool = eraser ? PenButtons.Eraser : PenButtons.None;
        Assert.All(_pen.States, state => Assert.Equal(tool, state.Buttons));
        Assert.DoesNotContain("away", _pen.Log);
    }

    [Fact]
    public void A_stroke_that_starts_with_a_Move_keeps_that_tool_and_the_barrel_stays_per_sample()
    {
        Frame(1, Sample(PenPhase.Move, 0.1f, 1) with { Traits = SampleTraits.Eraser });
        Frame(1, Sample(PenPhase.Move, 0.2f, 1) with { Traits = SampleTraits.Barrel });
        Frame(1, Sample(PenPhase.Move, 0.3f, 1));

        Assert.Equal(
            [PenButtons.Eraser, PenButtons.Eraser | PenButtons.Barrel, PenButtons.Eraser],
            _pen.States.Select(state => state.Buttons));
    }

    [Theory]
    [InlineData(SampleTraits.None, SampleTraits.Eraser)]
    [InlineData(SampleTraits.Eraser, SampleTraits.None)]
    public void The_pen_leaves_range_before_another_tool_appears(SampleTraits first, SampleTraits next)
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1) with { Traits = first });
        Frame(1, Sample(PenPhase.Up, 0.1f, 0) with { Traits = first });
        Frame(2, Sample(PenPhase.Down, 0.2f, 1) with { Traits = next });

        Assert.Equal(["touch 100 1024", "hover 100", "away", "touch 200 1024"], _pen.Log);
    }

    [Fact]
    public void A_hover_after_a_stroke_shows_its_own_tool_and_the_pen_leaves_first()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(1, Sample(PenPhase.Up, 0.1f, 0));
        Frame(1, Sample(PenPhase.Hover, 0.2f, 0) with { Traits = SampleTraits.Eraser });

        Assert.Equal(["touch 100 1024", "hover 100", "away", "hover 200"], _pen.Log);
        Assert.Equal(PenButtons.Eraser, _pen.Last.Buttons);
    }

    [Fact]
    public void The_same_tool_again_stays_in_range()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1) with { Traits = SampleTraits.Eraser });
        Frame(1, Sample(PenPhase.Up, 0.1f, 0));
        Frame(2, Sample(PenPhase.Down, 0.2f, 1) with { Traits = SampleTraits.Eraser });

        Assert.Equal(["touch 100 1024", "hover 100", "touch 200 1024"], _pen.Log);
    }

    [Fact]
    public void Another_tool_never_touches_while_the_lift_is_owed()
    {
        Frame(1, Sample(PenPhase.Down, 0.1f, 1));
        Frame(1, Sample(PenPhase.Up, 0.1f, 0));
        var eraser = Sample(PenPhase.Down, 0.2f, 1) with { Traits = SampleTraits.Eraser };
        _pen.FailsToLeave = true;
        Assert.Throws<InvalidOperationException>(() => Frame(2, eraser));
        Assert.Throws<InvalidOperationException>(() => Frame(2, eraser));
        Assert.Equal(["touch 100 1024", "hover 100"], _pen.Log);
        _pen.FailsToLeave = false;

        Frame(2, eraser);

        Assert.Equal(["touch 100 1024", "hover 100", "away", "touch 200 1024"], _pen.Log);
    }

    private static PenSample Sample(PenPhase phase, float x, float pressure) =>
        new(0, x, 0.5f, pressure, float.NaN, float.NaN, float.NaN, phase, SampleTraits.None, 0);

    // With the view that the page would have been told of. ViewFollowerTests has the frames that name another.
    private Message.PenFrame Make(uint seq, ushort stroke, params PenSample[] samples) =>
        new(seq, stroke, 0, samples, ReadOnlyMemory<PenSample>.Empty, _follower.View?.Number ?? 0);

    private void Frame(ushort stroke, params PenSample[] samples) =>
        _follower.Apply(Make(_seq++, stroke, samples), Now);

    /// <summary>Writes down what the pen did. A lift of a pen that is away does nothing, as in Windows.</summary>
    internal sealed class RecordingSink : IPenSink
    {
        public List<string> Log { get; } = [];

        public PenState Last { get; private set; }

        public List<PenState> States { get; } = [];

        public bool Fails { get; set; }

        public bool FailsToLeave { get; set; }

        public bool FailsToHover { get; set; }

        /// <summary>Takes the calls and says no, as Windows does.</summary>
        public bool Refuses { get; set; }

        public bool Apply(in PenState state)
        {
            if (Fails || (FailsToHover && state.Contact == PenContact.Hover))
                throw new InvalidOperationException("The pen broke");
            if (state.Contact == PenContact.OutOfRange && Last.Contact == PenContact.OutOfRange)
                return true;
            if (FailsToLeave && state.Contact == PenContact.OutOfRange)
                throw new InvalidOperationException("The pen broke");
            Last = state;
            States.Add(state);
            Log.Add(state.Contact switch
            {
                PenContact.Contact => $"touch {state.X} {state.Pressure}",
                PenContact.Hover => $"hover {state.X}",
                _ => "away",
            });
            return !Refuses;
        }

        public bool Lift() => Apply(default);

        /// <summary>The monitors it was given. The pen must be away by then.</summary>
        public List<PenRegion> Followed { get; } = [];

        public void Follow(PenRegion monitor)
        {
            Assert.Equal(PenContact.OutOfRange, Last.Contact);
            Followed.Add(monitor);
        }

        public void Dispose() => Lift();
    }
}
