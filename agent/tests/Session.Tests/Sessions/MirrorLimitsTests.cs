using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// How long a yes to mirroring lasts: the pause without a touch, the way back from it, and a connection that is lost for
/// a moment (ADR 0016, "States").
/// </summary>
public sealed class MirrorLimitsTests : IDisposable
{
    private const long Ms = World.Ms;
    private const long Minute = 60_000;
    private const byte Picture = 1;
    private const byte KeepAlive = 2;
    private const byte Paused = 3;

    private readonly MirroredIPad _iPad = new();

    private SessionServer Server => _iPad.Server;

    public void Dispose() => _iPad.Dispose();

    [Fact]
    public void Ten_minutes_without_a_touch_pause_it_and_no_picture_is_sent()
    {
        _iPad.Pass((10 * Minute) - 1);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        Assert.True(_iPad.Sends(Picture));
        Assert.False(_iPad.Sends(Paused));

        _iPad.Pass(1);

        Assert.Equal(MirrorState.Paused, Server.MirrorState);
        Assert.False(_iPad.Sends(Picture));
        Assert.False(_iPad.Sends(KeepAlive));
        Assert.True(_iPad.Sends(Paused));
        Assert.True(Server.IsMirroring);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_has_no_end_while_the_iPad_is_touched(bool isPencil)
    {
        var mirroring = _iPad.Mirroring;
        for (var i = 0; i < 24; i++)
        {
            _iPad.Pass((10 * Minute) - 1);
            if (isPencil)
                _iPad.Stroke();
            else
                _iPad.Finger();
        }

        // Almost four hours.
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        Assert.Same(mirroring, Server.CurrentMirroring);
        Assert.True(_iPad.Sends(Picture));
    }

    [Fact]
    public void What_is_no_touch_puts_the_pause_off_by_nothing()
    {
        _iPad.Pass((10 * Minute) - 1_000);

        _iPad.Pencil(PenPhase.Hover);
        _iPad.Pencil(PenPhase.Leave);
        _iPad.Undo();
        // Older than any input may be.
        _iPad.Finger(ageMs: 251);
        _iPad.Pencil(PenPhase.Down, ageMs: 251);
        _iPad.Client!.Send(Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1920, 1080));
        _iPad.Client.Send(Server, seq => new Message.ScreenFrames(seq, (ulong)_iPad.World.NowMicros, 16_667));
        _iPad.Show();
        // The two taps took 400 ms.
        _iPad.Pass(599);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        _iPad.Pass(1);

        Assert.Equal(MirrorState.Paused, Server.MirrorState);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_touch_within_ten_minutes_of_the_pause_brings_it_back_without_a_question(bool isPencil)
    {
        var mirroring = _iPad.Mirroring;
        _iPad.Reach(MirrorState.Paused);
        _iPad.Pass((10 * Minute) - 1);
        Assert.Equal(MirrorState.Paused, Server.MirrorState);

        if (isPencil)
            _iPad.Pencil(PenPhase.Down);
        else
            _iPad.Finger();

        Assert.Equal(MirrorState.Running, Server.MirrorState);
        Assert.Same(mirroring, Server.CurrentMirroring);
        Assert.False(_iPad.Sends(Paused));
        _iPad.Show();
        // And the 10 minutes begin again.
        _iPad.Pass((10 * Minute) - 1);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        _iPad.Pass(1);
        Assert.Equal(MirrorState.Paused, Server.MirrorState);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ten_minutes_after_the_pause_it_ends_and_a_touch_changes_nothing(bool isTicked)
    {
        var mirroring = _iPad.Mirroring;
        _iPad.Reach(MirrorState.Paused);
        _iPad.Pass((10 * Minute) - 1);
        // Without a tick nobody has noticed yet.
        if (isTicked)
            _iPad.Pass(1);
        else
            _iPad.World.NowMicros += 1 * Ms;

        _iPad.Finger();
        _iPad.Pass(1);

        Assert.Equal(MirrorState.None, Server.MirrorState);
        Assert.True(mirroring.IsEnded);
        Assert.Null(Server.CurrentMirroring);
        Assert.False(Server.IsMirroring);
        _iPad.Pass(5_000);
        Assert.Empty(_iPad.Offers());
        // The pen is a plain tablet's again.
        _iPad.Stroke();
        Assert.NotEqual(0, _iPad.Contacts);
    }

    [Fact]
    public void The_pen_is_busy_from_its_touch_until_a_second_after_and_fingers_that_move_the_view_are_not()
    {
        var view = _iPad.Pen.View;
        _iPad.Client!.Send(Server, seq => new Message.WantedView(
            seq, (ulong)_iPad.World.NowMicros, 0.5f, 0.5f, 0.5f));
        Assert.NotSame(view, _iPad.Pen.View);
        Assert.False(Server.IsPenBusy);

        _iPad.Pencil(PenPhase.Down);
        Assert.True(Server.IsPenBusy);
        _iPad.Pencil(PenPhase.Up);
        _iPad.World.NowMicros += (1_000 * MirroredIPad.Ms) - 1;
        Assert.True(Server.IsPenBusy);
        _iPad.World.NowMicros += 1;

        Assert.False(Server.IsPenBusy);
    }

    [Fact]
    public void The_touch_that_wakes_it_neither_draws_nor_presses_anything()
    {
        _iPad.Reach(MirrorState.Paused);
        _iPad.Sink.States.Clear();
        var view = _iPad.Pen.View;

        // Everything that an iPad could send, also without the page's own care.
        _iPad.Pencil(PenPhase.Hover);
        _iPad.Undo();
        _iPad.Client!.Send(Server, seq => new Message.WantedView(
            seq, (ulong)_iPad.World.NowMicros, 0.5f, 0.5f, 0.5f));
        Assert.Equal(MirrorState.Paused, Server.MirrorState);
        _iPad.Pencil(PenPhase.Down);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        _iPad.Pencil(PenPhase.Move);
        _iPad.Pencil(PenPhase.Up);
        // Still dark: no picture has come, so a second try is as blind.
        _iPad.Stroke();
        _iPad.Undo();
        Assert.True(_iPad.Sends(Picture, answers: false));
        _iPad.Pencil(PenPhase.Down);

        Assert.Empty(_iPad.Sink.States);
        Assert.Equal(0, _iPad.Keyboard.Sent);
        Assert.Same(view, _iPad.Pen.View);

        // The picture is there. What began before doesn't go on, and what begins now counts.
        _iPad.Answer();
        _iPad.Pencil(PenPhase.Move);
        _iPad.Pencil(PenPhase.Up);
        Assert.Equal(0, _iPad.Contacts);
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
        _iPad.Pass(1_000);
        _iPad.Undo();
        Assert.Equal(2, _iPad.Keyboard.Sent);
    }

    [Fact]
    public void A_finger_that_wakes_it_leaves_the_pen_away_until_the_picture_is_there()
    {
        _iPad.Reach(MirrorState.Paused);
        _iPad.Sink.States.Clear();

        _iPad.Finger();
        _iPad.Stroke();
        // A keep-alive is no picture.
        _iPad.Pass(1_000);
        Assert.True(_iPad.Sends(KeepAlive));
        _iPad.Stroke();
        Assert.Empty(_iPad.Sink.States);

        _iPad.Show();
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stroke_that_began_while_the_picture_showed_is_kept(bool isToldMeanwhile)
    {
        _iPad.Pass((10 * Minute) - 50);
        _iPad.Pass(50);
        Assert.Equal(MirrorState.Paused, Server.MirrorState);
        Assert.True(_iPad.Sends(Paused, answers: false));
        _iPad.World.NowMicros += 20 * Ms;
        // The answer overtakes the stroke, which is on another connection.
        if (isToldMeanwhile)
            _iPad.Answer();

        _iPad.Pencil(PenPhase.Down, ageMs: 5);
        _iPad.Pencil(PenPhase.Move);

        Assert.Equal(MirrorState.Running, Server.MirrorState);
        Assert.Equal(2, _iPad.Contacts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_earlier_drop_does_not_cost_the_stroke_that_began_while_the_picture_showed(bool isPencil)
    {
        _iPad.Drop();
        _iPad.Return();
        _iPad.TakeOffer();
        _iPad.Show();
        _iPad.Finger();
        _iPad.Pass(10 * Minute);
        Assert.Equal(MirrorState.Paused, Server.MirrorState);
        Assert.True(_iPad.Sends(Paused, answers: false));
        _iPad.World.NowMicros += 20 * Ms;
        _iPad.Answer();
        _iPad.Sink.States.Clear();

        // The page may tell of the touch before the stroke itself.
        if (!isPencil)
            _iPad.Finger(ageMs: 5);
        _iPad.Pencil(PenPhase.Down, ageMs: 5);
        _iPad.Pencil(PenPhase.Move);

        Assert.Equal(2, _iPad.Contacts);
    }

    [Fact]
    public void A_picture_from_before_the_touch_does_not_give_the_pen_back()
    {
        _iPad.Finger();
        _iPad.Pass((10 * Minute) - 10_000);
        _iPad.Drop();
        _iPad.Return();
        _iPad.TakeOffer();
        _iPad.Pass(10_000 - 3_001 - 50);
        Assert.True(_iPad.Sends(Picture, answers: false));
        _iPad.Pass(50);
        Assert.Equal(MirrorState.Paused, Server.MirrorState);
        _iPad.Sink.States.Clear();

        _iPad.Finger();
        _iPad.Answer();
        _iPad.Stroke();
        Assert.Empty(_iPad.Sink.States);

        _iPad.Show();
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
    }

    [Fact]
    public void An_iPad_that_was_away_when_the_pause_began_gets_the_pen_back_only_with_a_picture()
    {
        _iPad.Finger();
        _iPad.Pass((10 * Minute) - 10_000);
        _iPad.Drop();
        _iPad.Pass(10_000);
        _iPad.Return();
        _iPad.TakeOffer();
        Assert.True(_iPad.Sends(Paused, answers: false));
        _iPad.Sink.States.Clear();

        // The touch overtakes the answer to "paused", which says only that the iPad is dark.
        _iPad.Finger();
        _iPad.Answer();
        _iPad.Stroke();
        Assert.Empty(_iPad.Sink.States);

        _iPad.Show();
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
    }

    public static TheoryData<string, int> EndsInEachState()
    {
        var data = new TheoryData<string, int>();
        foreach (var end in new[]
        {
            "lock", "a lock without a message", "a state that can't be read", "another user", "stop", "pause", "remove",
            "sleep", "a sleep without a message", "a wake", "another resolution", "another monitor", "no monitor",
            "a new code", "no sign", "disconnect", "quit",
        })
        {
            foreach (var state in Enum.GetValues<MirrorState>().Except([MirrorState.None]))
                data.Add(end, (int)state);
        }

        // These need a session.
        foreach (var end in new[] { "stop on the iPad", "the iPad says bye" })
        {
            data.Add(end, (int)MirrorState.Running);
            data.Add(end, (int)MirrorState.Paused);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EndsInEachState))]
    public void Every_end_ends_it_at_once_and_for_good_in_every_state(string end, int state)
    {
        var mirroring = _iPad.Mirroring;
        _iPad.Reach((MirrorState)state);
        var (world, reach) = (_iPad.World, _iPad.World.Reach!.Value);

        switch (end)
        {
            case "lock" or "another user":
                Server.SessionChanged();
                break;
            case "a lock without a message":
                world.IsOpen = false;
                Server.Tick();
                break;
            case "a state that can't be read":
                world.OnLook = () => throw new InvalidOperationException("No answer");
                Assert.Throws<InvalidOperationException>(Server.Tick);
                break;
            case "stop":
                Server.StopPictures();
                break;
            case "stop on the iPad":
                // Whenever it was pressed.
                _iPad.Finger(MirrorSignalKind.Stop, ageMs: 5_000);
                break;
            case "the iPad says bye":
                _iPad.Client!.Send(Server, seq => new Message.Bye(seq, 1));
                break;
            case "disconnect":
                Server.Disconnect(ByeReason.Finished);
                break;
            case "pause":
                Server.Pause();
                break;
            case "remove":
                Server.Remove(MirroredIPad.Id);
                break;
            case "sleep":
                Server.Suspending();
                break;
            case "a sleep without a message":
                world.NowMicros += 1_001 * Ms;
                Server.Tick();
                break;
            case "a wake":
                Server.Resumed();
                break;
            case "another resolution":
                world.Reach = reach with { Monitor = reach.Monitor with { Edges = new PenRegion(0, 0, 1280, 720) } };
                Server.ScreenChanged();
                break;
            case "another monitor":
                world.Reach = reach with { Monitor = reach.Monitor with { Device = "two" } };
                Server.Tick();
                break;
            case "no monitor":
                world.Reach = null;
                Server.Tick();
                break;
            case "a new code":
                Server.ShowPairingCode();
                Server.HidePairingCode();
                break;
            case "no sign":
                _iPad.Pass(4_000, seesSign: false);
                break;
            case "quit":
                Server.Dispose();
                break;
        }

        Assert.Equal(MirrorState.None, Server.MirrorState);
        Assert.True(mirroring.IsEnded);

        // Nothing that comes back brings it back.
        if (end is "quit" or "remove")
            return;
        (world.OnLook, world.IsOpen, world.Reach) = (null, true, reach);
        Server.Resume();
        _iPad.Pass(2_000);
        _iPad.Return();
        _iPad.Finger();
        _iPad.Pass(2_000);
        Assert.Empty(_iPad.Offers());
        Assert.Equal(MirrorState.None, Server.MirrorState);
    }

    [Fact]
    public void The_same_iPad_continues_after_a_drop_with_new_keys_and_no_question()
    {
        var before = _iPad.Mirroring;
        _iPad.Drop();
        Assert.Equal(MirrorState.Away, Server.MirrorState);
        Assert.True(Server.IsMirroring);
        Assert.True(before.IsEnded);

        _iPad.Return();
        var offer = _iPad.TakeOffer();
        _iPad.Show();

        Assert.NotEqual(before.Number, offer.Mirroring);
        Assert.Equal(before.Agreed, _iPad.Mirroring.Agreed);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        // One offer is enough.
        _iPad.Pass(5_000);
        Assert.Empty(_iPad.Offers());
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    // The PC's port now waits 10 minutes for that iPad (ADR 0012). The screen still needs a new question.
    [InlineData(9 * Minute, false)]
    public void The_way_back_is_open_for_a_minute(long ms, bool isOpen)
    {
        // The PC notices the drop with the tick after 3 s, at 4 s here, and the minute runs from there.
        _iPad.Drop();

        _iPad.Pass(Minute + ms);

        Assert.Equal(isOpen, Server.IsMirroring);
        _iPad.Return();
        Assert.Equal(isOpen ? 1 : 0, _iPad.Offers().Count);
    }

    [Fact]
    public void Another_iPad_ends_it_and_gets_nothing()
    {
        _iPad.Drop();

        var other = _iPad.Connect(MirroredIPad.OtherId);
        Server.Tick();

        Assert.Equal(MirrorState.None, Server.MirrorState);
        Assert.Empty(other.Messages().OfType<Message.MirrorOffer>());
        // The first one's minute isn't over, and it gets nothing either.
        other.Send(Server, seq => new Message.Bye(seq, 1));
        _iPad.Return();
        Assert.Empty(_iPad.Offers());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(900)]
    [InlineData(1_900)]
    public void A_second_session_while_the_first_is_there_ends_it(int silentMs)
    {
        // An idle iPad says nothing between two pings, so its silence proves nothing: it is asked.
        _iPad.Pass(1_000);
        Silence(silentMs);
        var (first, before) = (_iPad.Client!, _iPad.Mirroring);

        _iPad.Return();
        Assert.True(before.IsEnded);
        Silence(900);
        Assert.Empty(_iPad.Offers());
        _iPad.AnswerPing(first);

        Assert.Equal(MirrorState.None, Server.MirrorState);
        _iPad.Pass(5_000);
        Assert.Empty(_iPad.Offers());
    }

    [Fact]
    public void An_iPad_that_is_back_before_the_PC_missed_it_continues_after_a_second()
    {
        _iPad.Pass(1_000);
        var first = _iPad.Client!;

        _iPad.Return();
        // On its way since before the drop. It proves nothing, and draws nothing.
        first.Send(Server, seq => new Message.Pong(seq, 1, 1, 1));
        Silence(900);
        Assert.Empty(_iPad.Offers());
        Assert.Equal(MirrorState.Away, Server.MirrorState);
        Silence(100);

        _iPad.TakeOffer();
        _iPad.Show();
        // Too late to count: the old session is gone.
        _iPad.AnswerPing(first);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
    }

    [Fact]
    public void A_third_session_before_the_first_was_heard_out_ends_it()
    {
        // Otherwise a second one would be enough to hide that the first is still there.
        _iPad.Pass(1_000);
        _iPad.Return();
        Silence(500);

        _iPad.Return();

        Assert.Equal(MirrorState.None, Server.MirrorState);
        _iPad.Pass(5_000);
        Assert.Empty(_iPad.Offers());
    }

    // Nothing comes from any iPad, while the PC goes on.
    private void Silence(int ms)
    {
        for (var i = 0; i < ms; i += 100)
        {
            _iPad.World.NowMicros += 100 * Ms;
            Server.Tick();
            Server.SignSeen();
        }
    }

    [Fact]
    public void Connecting_again_and_again_does_not_stretch_the_minute()
    {
        _iPad.Drop();
        // Each time it gets as far as the picture connection, and shows nothing.
        for (var i = 0; i < 5; i++)
        {
            _iPad.Return();
            _iPad.TakeOffer();
            _iPad.Drop();
            _iPad.Pass(6_000);
        }

        Assert.Equal(MirrorState.Away, Server.MirrorState);
        // 5 times 3,001 ms and 6 s are over.
        _iPad.Pass(Minute - (5 * 9_001) - 1);
        Assert.True(Server.IsMirroring);
        _iPad.Pass(1);

        Assert.False(Server.IsMirroring);
    }

    [Fact]
    public void A_drop_after_the_picture_was_back_has_a_minute_of_its_own()
    {
        for (var i = 0; i < 3; i++)
        {
            _iPad.Drop();
            _iPad.Pass(50_000);
            _iPad.Return();
            _iPad.TakeOffer();
            _iPad.Show();
        }

        Assert.Equal(MirrorState.Running, Server.MirrorState);
    }

    [Fact]
    public void Connecting_again_stretches_neither_the_ten_minutes_before_the_pause_nor_those_after_it()
    {
        var pictures = 0;
        for (var i = 0; i < 10; i++)
        {
            _iPad.Drop();
            _iPad.Return();
            _iPad.TakeOffer();
            if (_iPad.Sends(Picture))
                pictures++;
            else
                _iPad.GoDark();
            _iPad.Pass((2 * Minute) - 3_001);
        }

        // Exactly 20 minutes without a touch, and pictures only in the first 10.
        Assert.Equal(5, pictures);
        Assert.Equal(MirrorState.None, Server.MirrorState);
    }

    [Fact]
    public void An_iPad_that_comes_back_to_a_pause_stays_dark_and_its_first_touch_draws_nothing()
    {
        _iPad.Pass(10 * Minute);
        _iPad.GoDark();
        _iPad.Drop();
        _iPad.Return();
        Assert.True(Server.IsMirroring);
        _iPad.Sink.States.Clear();

        // Before the page has heard that it is paused.
        _iPad.TakeOffer();
        Assert.False(_iPad.Sends(Picture));
        _iPad.Stroke();

        Assert.Empty(_iPad.Sink.States);
        _iPad.Show();
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
    }

    [Fact]
    public void A_picture_connection_that_is_lost_alone_is_offered_again()
    {
        var before = _iPad.Mirroring;
        LosePictures();
        Assert.Equal(MirrorState.Away, Server.MirrorState);

        _iPad.TakeOffer();
        _iPad.Show();

        Assert.NotSame(before, _iPad.Mirroring);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
    }

    /// <summary>The iPad doesn't ask again for an offer that was refused because all places were taken.</summary>
    [Fact]
    public void The_next_offer_waits_for_the_place_of_the_lost_connection_and_only_that_one_gives_it_back()
    {
        _iPad.KeepsPlace = true;
        LosePictures();
        _iPad.TakeOffer();
        _iPad.Show();
        var lost = _iPad.Mirroring;
        LosePictures();

        _iPad.Pass(1_000);
        lost.PlaceIsBack(new object());
        _iPad.Pass(1_000);
        Assert.Empty(_iPad.Offers());
        Assert.Equal(MirrorState.Away, Server.MirrorState);

        lost.PlaceIsBack(_iPad.Connection);
        Server.Tick();
        _iPad.TakeOffer();
        _iPad.Show();
        Assert.Equal(MirrorState.Running, Server.MirrorState);
    }

    /// <summary>Each connection hangs and keeps its place for good.</summary>
    [Fact]
    public void Places_that_never_come_back_cost_three_seconds_each_and_do_not_stretch_the_minute()
    {
        _iPad.KeepsPlace = true;
        LosePictures();
        var offers = 0;
        for (var tick = 1; tick < 600; tick++)
        {
            if (Server.CurrentMirroring is { CanBind: true })
            {
                _iPad.TakeOffer();
                _iPad.Mirroring.End();
                offers++;
            }

            _iPad.Pass(100);
            Assert.Equal(MirrorState.Away, Server.MirrorState);
        }

        // Noticed with the next tick, and offered again 3 s after that.
        Assert.InRange(offers, 19, 20);
        _iPad.Pass(100);
        Assert.Equal(MirrorState.None, Server.MirrorState);
        Assert.False(Server.IsMirroring);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_pen_stays_away_until_an_iPad_that_is_back_has_shown_a_picture(bool isPicturesOnly)
    {
        if (isPicturesOnly)
        {
            // As when the page was hidden for a moment.
            LosePictures();
        }
        else
        {
            _iPad.Drop();
            _iPad.Return();
        }

        _iPad.Sink.States.Clear();
        _iPad.Stroke();
        _iPad.TakeOffer();
        _iPad.Pencil(PenPhase.Down);
        Assert.Empty(_iPad.Sink.States);

        _iPad.Show();
        // The rest of a stroke that began without a picture.
        _iPad.Pencil(PenPhase.Move);
        _iPad.Pencil(PenPhase.Up);
        Assert.Equal(0, _iPad.Contacts);
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
    }

    [Theory]
    [InlineData("tap", true)]
    [InlineData("tap", false)]
    [InlineData("tool", true)]
    [InlineData("tool", false)]
    [InlineData("view", true)]
    [InlineData("view", false)]
    public void Taps_tools_and_moves_of_the_view_are_dropped_too_until_the_picture_is_back(
        string what, bool isPicturesOnly)
    {
        if (isPicturesOnly)
        {
            LosePictures();
        }
        else
        {
            _iPad.Drop();
            _iPad.Return();
        }

        var view = _iPad.Pen.View;
        SendIt();
        _iPad.TakeOffer();
        _iPad.Pass(500);
        SendIt();
        Assert.Equal(0, _iPad.Keyboard.Sent);
        Assert.Same(view, _iPad.Pen.View);

        _iPad.Show();
        _iPad.Pass(500);
        SendIt();
        Assert.Equal(what == "view" ? 0 : 1, _iPad.Keyboard.Sent);
        Assert.Equal(what == "view", !ReferenceEquals(view, _iPad.Pen.View));

        void SendIt()
        {
            var now = (ulong)_iPad.World.NowMicros;
            _iPad.Client!.Send(Server, seq => what switch
            {
                "tap" => new Message.ButtonEvent(seq, now, ButtonKind.TwoFingerTap, ButtonPhase.Ended),
                "tool" => new Message.ToolEvent(seq, now, ToolId.Undo, ButtonPhase.Ended),
                _ => new Message.WantedView(seq, now, 0.5f, 0.5f, 0.5f),
            });
        }
    }

    [Fact]
    public void The_pen_is_held_from_the_moment_the_pictures_connection_closes_before_any_tick()
    {
        _iPad.Pencil(PenPhase.Down);
        Assert.Equal(1, _iPad.Contacts);
        var lifts = _iPad.Sink.Lifts;

        _iPad.Mirroring.End();
        // The open stroke is lifted, and nothing after it lands.
        _iPad.Pencil(PenPhase.Move);
        Assert.Equal(lifts + 1, _iPad.Sink.Lifts);
        _iPad.Stroke();

        Assert.Equal(1, _iPad.Contacts);
    }

    [Fact]
    public void The_pen_is_free_before_any_tick_when_mirroring_itself_ended()
    {
        // As a client that does what no iPad does: the yes is over, not only the connection.
        _iPad.Mirroring.Stop();

        _iPad.Stroke();

        Assert.Equal(2, _iPad.Contacts);
    }

    [Fact]
    public void A_connection_that_closes_before_its_first_picture_holds_nothing()
    {
        _iPad.Finger(MirrorSignalKind.Stop);
        Assert.True(Server.AnswerMirroring(Server.AskToMirror()!, show: true));
        _iPad.TakeOffer();
        _iPad.Sink.States.Clear();

        _iPad.Mirroring.End();
        _iPad.Stroke();

        Assert.Equal(2, _iPad.Contacts);
    }

    [Fact]
    public void The_pen_is_free_again_as_soon_as_mirroring_ends_while_the_iPad_is_away()
    {
        LosePictures();
        _iPad.Stroke();
        Assert.Equal(0, _iPad.Contacts);

        _iPad.Finger(MirrorSignalKind.Stop);
        _iPad.Stroke();

        Assert.Equal(2, _iPad.Contacts);
    }

    [Fact]
    public void Offers_that_a_hidden_page_lets_run_out_neither_end_the_minute_nor_stretch_it()
    {
        LosePictures();
        var offers = _iPad.Offers().Count;
        for (var second = 0; second < 59; second++)
        {
            _iPad.Pass(1_000);
            offers += _iPad.Offers().Count;
            Assert.Equal(MirrorState.Away, Server.MirrorState);
        }

        // Each lasts 10 s, and the next one comes with the tick after it.
        Assert.Equal(6, offers);
        _iPad.Pass(1_000);
        Assert.Equal(MirrorState.None, Server.MirrorState);
        Assert.False(Server.IsMirroring);
    }

    [Fact]
    public void A_picture_connection_that_always_fails_is_offered_once_a_second_for_a_minute()
    {
        var offers = 0;
        for (var i = 0; i < 700; i++)
        {
            Server.CurrentMirroring?.End();
            _iPad.Pass(100);
            offers += _iPad.Offers().Count;
        }

        Assert.InRange(offers, 50, 60);
        Assert.Equal(MirrorState.None, Server.MirrorState);
    }

    [Theory]
    [InlineData("after a drop")]
    [InlineData("after a drop during a pause")]
    [InlineData("after a drop during a pause, touched")]
    [InlineData("after the pictures' connection was lost")]
    [InlineData("after a second drop")]
    public void The_sign_never_says_that_the_iPad_is_gone_while_a_picture_can_leave(string when)
    {
        if (when.Contains("pause", StringComparison.Ordinal))
            _iPad.Reach(MirrorState.Paused);
        if (when == "after the pictures' connection was lost")
        {
            _iPad.Pass(2_000);
            _iPad.Mirroring.End();
            _iPad.Pass(100);
        }
        else
        {
            _iPad.Drop();
            _iPad.Return();
        }

        if (when == "after a second drop")
        {
            _iPad.TakeOffer();
            _iPad.Drop();
            Assert.Equal(MirrorState.Away, Server.MirrorState);
            _iPad.Return();
        }

        // The offer is taken, and no picture has been answered yet.
        _iPad.TakeOffer();
        if (when.EndsWith("touched", StringComparison.Ordinal))
            _iPad.Finger();

        var isSent = _iPad.Sends(Picture, answers: false);
        Assert.Equal(when != "after a drop during a pause", isSent);
        Assert.Equal(isSent ? MirrorState.Running : MirrorState.Paused, Server.MirrorState);
    }

    [Fact]
    public void An_iPad_that_takes_each_offer_and_shows_nothing_still_has_only_a_minute()
    {
        _iPad.Drop();
        _iPad.Return();
        _iPad.TakeOffer();

        for (var second = 0; second < 59; second++)
        {
            _iPad.Pass(1_000);
            Assert.True(_iPad.Sends(KeepAlive));
        }

        Assert.Equal(MirrorState.Running, Server.MirrorState);
        _iPad.Pass(1_000);
        Assert.Equal(MirrorState.None, Server.MirrorState);
    }

    [Fact]
    public void Without_a_picture_after_the_touch_the_connection_counts_as_lost_and_the_pen_stays_away()
    {
        _iPad.Reach(MirrorState.Paused);
        _iPad.Sink.States.Clear();
        _iPad.Finger();

        // Twice, because the second connection has its own 3 s.
        for (var i = 0; i < 2; i++)
        {
            var blind = _iPad.Mirroring;
            _iPad.Pass(2_900);
            Assert.True(_iPad.Sends(KeepAlive));
            Assert.False(blind.IsEnded);
            _iPad.Pass(200);
            Assert.True(blind.IsEnded);
            _iPad.Stroke();
            _iPad.Pass(1_000);
            _iPad.TakeOffer();
        }

        _iPad.Stroke();
        Assert.Empty(_iPad.Sink.States);
        _iPad.Show();
        _iPad.Pass(5_000);
        _iPad.Stroke();
        Assert.Equal(2, _iPad.Contacts);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
    }

    [Fact]
    public void Without_any_picture_after_the_touch_it_ends_within_about_a_minute()
    {
        _iPad.Reach(MirrorState.Paused);
        _iPad.Finger();

        for (var second = 0; second < 64; second++)
        {
            _iPad.Pass(1_000);
            if (Server.CurrentMirroring is { CanBind: true })
                _iPad.TakeOffer();
        }

        Assert.Equal(MirrorState.None, Server.MirrorState);
    }

    [Fact]
    public void The_pen_and_a_finger_start_nothing_without_a_yes()
    {
        Server.StopPictures();
        _iPad.Pass(1_000);

        _iPad.Finger();
        _iPad.Stroke();
        _iPad.Pass(2_000);

        Assert.Empty(_iPad.Offers());
        Assert.Equal(MirrorState.None, Server.MirrorState);
    }

    /// <summary>Only the pictures' connection closes, and the server's next tick notices.</summary>
    private void LosePictures()
    {
        _iPad.Pass(2_000);
        _iPad.Mirroring.End();
        _iPad.Pass(100);
    }
}
