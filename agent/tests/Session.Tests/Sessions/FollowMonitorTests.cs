using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>The server's tick follows the main monitor (ADR 0014, "The view"; ADR 0016, "The agreement").</summary>
public sealed class FollowMonitorTests : IDisposable
{
    private const long Ms = World.Ms;

    private static readonly PenRegion Before = new(0, 0, 1920, 1080);

    private readonly MirroredIPad _iPad = new(followsMonitor: true);
    private readonly List<LogEvent> _told = [];

    public FollowMonitorTests() => Server.Happened = _told.Add;

    private SessionServer Server => _iPad.Server;

    public void Dispose()
    {
        _iPad.Sink.FailsToLift = false;
        _iPad.Dispose();
    }

    [Theory]
    [InlineData(0, 0, 1280, 720, 0)]
    [InlineData(0, 0, 3840, 2160, 0)]
    [InlineData(2560, 360, 1920, 1080, 0)] // A monitor came to the left.
    [InlineData(0, 0, 1080, 1920, 90)]
    public void One_tick_after_a_change_the_pictures_are_over_and_the_iPad_knows_its_new_view(
        int left, int top, int width, int height, int rotationDeg)
    {
        var mirroring = _iPad.Mirroring;
        _iPad.Pencil(PenPhase.Down);
        _iPad.Client!.Messages();
        var wasShown = new List<bool>();
        _iPad.Sink.OnLift = () => wasShown.Add(Server.IsMirroringAgreed || !mirroring.IsEnded);
        var after = Change(left, top, width, height, rotationDeg);

        Server.Tick();

        Assert.Equal([after], _iPad.Sink.Followed);
        // The pictures went first.
        Assert.Equal([false], wasShown);
        Assert.False(Server.IsMirroring);
        Assert.Equal([LogEvent.ScreenMonitorChanged], _told);
        Assert.Equal([true], _iPad.MonitorEnds);
        var shown = Assert.Single(_iPad.Client.Messages().OfType<Message.ShownView>());
        Assert.Equal((width, height, 2), (shown.MonitorWidth, shown.MonitorHeight, shown.Number));
        Assert.Equal(PenView.Start(after, (1920, 1080)), _iPad.Pen.View!.Shown);

        // The rest of the stroke draws nothing, and the next one draws on the new monitor.
        _iPad.Sink.States.Clear();
        _iPad.Pencil(PenPhase.Move);
        Assert.Empty(_iPad.Sink.States);
        _iPad.Pencil(PenPhase.Down);
        Assert.Equal(1, _iPad.Contacts);
        Assert.InRange(_iPad.Sink.States[^1].X, left + (width / 2) - 1, left + (width / 2) + 1);

        // Nothing goes on by itself, and nothing is told again.
        _iPad.Pass(3_000);
        Assert.Empty(_iPad.Offers());
        Assert.Single(_iPad.Sink.Followed);
    }

    [Fact]
    public void An_open_question_ends_its_yes_is_worth_nothing_and_a_new_one_names_the_new_monitor()
    {
        Server.StopPictures();
        Server.Tick();
        var question = Server.AskToMirror()!;
        var after = Change(0, 0, 2560, 1440);

        // Before the tick the pen has the old monitor, so there is nothing to ask about.
        Assert.Null(Server.Reach);
        Server.Tick();

        Assert.False(Server.IsAskingToMirror);
        Assert.False(Server.AnswerMirroring(question, show: true));
        Assert.Empty(_iPad.Offers());
        var next = Server.AskToMirror();
        Assert.NotNull(next);
        Assert.Equal(after, next.Agreed.Area);
        Assert.True(Server.AnswerMirroring(next, show: true));
        _iPad.TakeOffer();
        _iPad.Show();
        _iPad.Pass(1_000);
        Assert.Equal(MirrorState.Running, Server.MirrorState);
    }

    [Fact]
    public void There_and_back_is_noticed_only_when_somebody_looked_in_between()
    {
        var before = _iPad.Monitor;
        _ = Change(0, 0, 1280, 720);
        _iPad.Monitor = before;

        // Between two ticks and two pictures nobody sees it. The monitor is what the user agreed to.
        Server.Tick();
        Assert.True(Server.IsMirroringAgreed);
        Assert.Empty(_iPad.Sink.Followed);

        // The look before a picture and Windows' message do see it, and going back repairs nothing.
        _ = Change(0, 0, 1280, 720);
        Server.LookBeforePicture();
        _iPad.Monitor = before;
        Server.Tick();
        Assert.False(Server.IsMirroring);
        Assert.Equal([LogEvent.ScreenMonitorChanged], _told);
        Assert.Empty(_iPad.Sink.Followed);
    }

    [Fact]
    public void A_yes_that_came_after_the_ticks_look_ends_before_the_pen_moves()
    {
        var before = _iPad.Monitor;
        Mirroring? late = null;
        var wasShown = new List<bool>();
        // Right after the look, before the tick has the lock: the old monitor is back for a moment.
        Server.Happened = what =>
        {
            if (what != LogEvent.ScreenMonitorChanged || late is not null)
                return;
            _iPad.Monitor = before;
            Assert.True(Server.AnswerMirroring(Server.AskToMirror()!, show: true));
            late = Server.CurrentMirroring!;
            _iPad.Pencil(PenPhase.Down);
            _iPad.Sink.OnLift = () => wasShown.Add(Server.IsMirroringAgreed || !late.IsEnded);
        };
        var after = Change(0, 0, 1280, 720);

        Server.Tick();

        Assert.NotNull(late);
        Assert.Equal([false], wasShown);
        Assert.False(Server.IsMirroring);
        Assert.Equal(after, _iPad.Pen.Monitor);
    }

    [Fact]
    public void There_and_back_over_two_ticks_ends_the_pictures_and_gives_two_new_views()
    {
        var before = _iPad.Monitor;
        var first = _iPad.Pen.View!;
        _ = Change(0, 0, 1280, 720);
        Server.Tick();
        _iPad.Monitor = before;

        Server.Tick();

        Assert.False(Server.IsMirroring);
        Assert.Equal(first with { Number = (byte)(first.Number + 2) }, _iPad.Pen.View);
    }

    [Fact]
    public void A_monitor_that_only_turned_upside_down_ends_the_pictures_and_leaves_the_pen()
    {
        var view = _iPad.Pen.View;
        _ = Change(0, 0, 1920, 1080, rotationDeg: 180);

        Server.Tick();

        Assert.False(Server.IsMirroring);
        Assert.Equal([LogEvent.ScreenMonitorChanged], _told);
        Assert.Same(view, _iPad.Pen.View);
        Assert.Null(Server.AskToMirror());
    }

    [Fact]
    public void A_monitor_that_cannot_be_read_changes_nothing_for_the_pen_and_ends_the_pictures()
    {
        var view = _iPad.Pen.View;
        _iPad.Pencil(PenPhase.Down);
        _iPad.Monitor = null;

        Server.Tick();

        Assert.False(Server.IsMirroring);
        Assert.Same(view, _iPad.Pen.View);
        Assert.Empty(_iPad.Sink.Followed);
        _iPad.Pencil(PenPhase.Move);
        Assert.Equal(PenContact.Contact, _iPad.Sink.States[^1].Contact);
        Assert.Null(Server.AskToMirror());
    }

    [Theory]
    [InlineData("tick")]
    [InlineData("message")]
    [InlineData("before a picture")]
    public void One_reading_that_failed_ends_the_pictures_and_is_not_called_a_change(string look)
    {
        var (before, mirroring) = (_iPad.Monitor, _iPad.Mirroring);
        _iPad.Monitor = null;

        Look(look);

        Assert.True(mirroring.IsEnded);
        Assert.False(Server.IsMirroringAgreed);
        Assert.Equal([LogEvent.ScreenTaken], _told);
        Assert.Equal([PictureLoss.Unknown], _iPad.Losses);
        Assert.Empty(_iPad.MonitorEnds);

        // The next one brings nothing back, and says nothing more.
        _iPad.Monitor = before;
        _iPad.Pass(1_000);
        Assert.False(Server.IsMirroring);
        Assert.Equal([LogEvent.ScreenTaken], _told);
        Assert.Single(_iPad.Losses);
    }

    /// <summary>An administrator prompt or a lock: Windows may then say nothing about the monitor either.</summary>
    [Theory]
    [InlineData("tick", false)]
    [InlineData("message", false)]
    [InlineData("before a picture", false)]
    [InlineData("tick", true)]
    [InlineData("before a picture", true)]
    public void An_unreadable_monitor_behind_another_desktop_is_a_lock(string look, bool fails)
    {
        var mirroring = _iPad.Mirroring;
        _iPad.Monitor = null;
        _iPad.World.IsOpen = false;
        if (fails)
            _iPad.World.OnLook = () => throw new InvalidOperationException("The desktop can't be read.");

        var error = Record.Exception(() => Look(look));

        Assert.Equal(fails, error is not null);
        Assert.True(mirroring.IsEnded);
        Assert.Equal(LogEvent.ScreenLocked, _told[0]);
        Assert.DoesNotContain(LogEvent.ScreenTaken, _told);
        Assert.Empty(_iPad.Losses);
        Assert.Empty(_iPad.MonitorEnds);
    }

    [Theory]
    [InlineData("tick")]
    [InlineData("before a picture")]
    public void After_a_gap_a_stale_reading_is_the_gaps_and_no_picture_gets_out(string look)
    {
        // No reading is new enough then, as after a sleep without a message.
        _iPad.World.NowMicros += 1_100 * Ms;
        _iPad.Monitor = null;
        var mirroring = _iPad.Mirroring;
        var couldSend = new List<bool>();
        _iPad.World.OnLook = TryToSend;
        Server.Happened = what =>
        {
            _told.Add(what);
            TryToSend();
        };

        Look(look);

        Assert.Equal(LogEvent.ScreenSleep, _told[0]);
        Assert.NotEmpty(couldSend);
        Assert.DoesNotContain(true, couldSend);
        Assert.True(mirroring.IsEnded);
        Assert.DoesNotContain(LogEvent.ScreenTaken, _told);
        Assert.DoesNotContain(LogEvent.ScreenMonitorChanged, _told);
        Assert.Empty(_iPad.Losses);
        Assert.Empty(_iPad.MonitorEnds);

        void TryToSend() =>
            couldSend.Add(mirroring.TrySeal(World.Picture(), new byte[64], _iPad.World.NowMicros, out _));
    }

    [Fact]
    public void An_unreadable_monitor_while_the_iPad_is_away_is_not_told()
    {
        _iPad.Drop();
        _told.Clear();
        _iPad.Monitor = null;

        Server.Tick();

        Assert.False(Server.IsMirroringAgreed);
        Assert.Empty(_told);
        Assert.Empty(_iPad.Losses);
    }

    [Fact]
    public void Five_seconds_without_a_reading_are_said_once_and_the_pen_goes_on()
    {
        var before = _iPad.Monitor;
        _iPad.Monitor = null;
        Server.Tick();
        _told.Clear();

        _iPad.Pass(4_000);
        Assert.Empty(_told);
        _iPad.Pass(20_000);

        Assert.Equal([LogEvent.MonitorUnread], _told);
        Assert.Equal(Before, _iPad.Pen.Monitor);
        _iPad.Sink.States.Clear();
        _iPad.Pencil(PenPhase.Down);
        Assert.Equal(1, _iPad.Contacts);

        // A reading ends it, and the next time is a new one.
        _iPad.Monitor = before;
        Server.Tick();
        _iPad.Monitor = null;
        _iPad.Pass(4_000);
        Assert.Single(_told);
        _iPad.Pass(2_000);
        Assert.Equal([LogEvent.MonitorUnread, LogEvent.MonitorUnread], _told);
    }

    [Fact]
    public void Readings_that_fail_now_and_then_are_not_said()
    {
        var before = _iPad.Monitor;
        for (var i = 0; i < 5; i++)
        {
            _iPad.Monitor = null;
            _iPad.Pass(4_000);
            _iPad.Monitor = before;
            _iPad.Pass(1_000);
        }

        Assert.DoesNotContain(LogEvent.MonitorUnread, _told);
    }

    [Fact]
    public void A_reading_that_throws_counts_as_none()
    {
        Server.Monitor = _ => throw new InvalidOperationException("No reading.");

        for (var i = 0; i < 60; i++)
        {
            _iPad.World.NowMicros += 100 * Ms;
            Assert.Throws<InvalidOperationException>(Server.Tick);
            var now = (ulong)_iPad.World.NowMicros;
            _iPad.Client!.Send(Server, seq => new Message.Pong(seq, now, now, now));
        }

        Assert.Equal([LogEvent.ScreenTaken, LogEvent.MonitorUnread], _told);
    }

    /// <summary>A line about the PC at such a time would tell when somebody was at it.</summary>
    [Theory]
    [InlineData("away")]
    [InlineData("locked")]
    [InlineData("a gap")]
    public void The_time_without_a_reading_is_not_said_while(string what)
    {
        if (what == "away")
            _iPad.Drop();
        _iPad.World.IsOpen = what != "locked";
        _iPad.Monitor = null;
        Server.Tick();

        if (what == "a gap")
        {
            // Nobody read anything meanwhile. The iPad was heard since.
            _iPad.World.NowMicros += 20_000 * Ms;
            var now = (ulong)_iPad.World.NowMicros;
            _iPad.Client!.Send(Server, seq => new Message.Pong(seq, now, now, now));
            _iPad.Pass(1_000);
        }
        else
        {
            _iPad.Pass(20_000);
        }

        Assert.DoesNotContain(LogEvent.MonitorUnread, _told);

        // It still holds when the iPad can draw again, and is said then.
        if (what == "away")
            _iPad.Return();
        _iPad.World.IsOpen = true;
        if (what != "a gap")
        {
            _iPad.Pass(12_000);
            Assert.Single(_told, LogEvent.MonitorUnread);
        }
    }

    private void Look(string look)
    {
        switch (look)
        {
            case "tick":
                Server.Tick();
                break;
            case "message":
                Server.ScreenChanged();
                break;
            default:
                Server.LookBeforePicture();
                break;
        }
    }

    [Fact]
    public void A_pen_that_cannot_be_lifted_keeps_its_monitor_until_the_next_tick()
    {
        _iPad.Pencil(PenPhase.Down);
        var view = _iPad.Pen.View;
        _iPad.Sink.FailsToLift = true;
        var after = Change(0, 0, 1280, 720);

        Assert.Throws<InvalidOperationException>(Server.Tick);

        Assert.False(Server.IsMirroring);
        Assert.Equal(Before, _iPad.Pen.Monitor);
        Assert.Same(view, _iPad.Pen.View);
        Assert.Empty(_iPad.Sink.Followed);
        _iPad.Sink.FailsToLift = false;
        Server.Tick();
        Assert.Equal(after, _iPad.Pen.Monitor);
        Assert.Equal([after], _iPad.Sink.Followed);
        Assert.Equal([LogEvent.ScreenMonitorChanged], _told);
    }

    [Fact]
    public void An_iPad_that_is_away_is_no_reason_to_tell_anybody()
    {
        _iPad.Drop();
        _told.Clear();
        var after = Change(0, 0, 1280, 720);

        Server.Tick();

        Assert.False(Server.IsMirroring);
        Assert.Empty(_iPad.MonitorEnds);
        Assert.Empty(_told);
        Assert.Equal(after, _iPad.Pen.Monitor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pen_that_is_off_comes_back_as_late_as_ever(bool changes)
    {
        Server.SessionChanged();
        if (changes)
            _ = Change(0, 0, 1280, 720);

        var ticks = 0;
        while (!_told.Contains(LogEvent.PenBack))
        {
            Assert.True(++ticks < 100);
            _iPad.World.NowMicros += 100 * Ms;
            Server.Tick();
            if (!_told.Contains(LogEvent.PenBack))
            {
                _iPad.Pencil(PenPhase.Down);
                Assert.Equal(0, _iPad.Contacts);
            }
        }

        Assert.Equal(10, ticks);
        Assert.Equal(changes, _iPad.Pen.Monitor != Before);
    }

    [Fact]
    public void A_pause_stays_one_and_the_pen_follows_all_the_same()
    {
        Server.Pause();
        var after = Change(0, 0, 1280, 720);

        Server.Tick();

        Assert.True(Server.Status.IsPaused);
        Assert.Equal(after, _iPad.Pen.Monitor);
        Assert.Null(_iPad.Pen.View);
    }

    [Fact]
    public void A_server_that_is_gone_follows_nothing()
    {
        Server.Dispose();
        _ = Change(0, 0, 1280, 720);

        Server.Tick();

        Assert.Equal(Before, _iPad.Pen.Monitor);
        Assert.Empty(_iPad.Sink.Followed);
    }

    [Fact]
    public void With_mirroring_off_and_no_iPad_the_pen_follows_too()
    {
        var world = new World();
        var after = new PenRegion(0, 0, 1280, 720);
        using var server = new SessionServer(world, world, world, world, world)
        {
            Monitor = penMonitor => MonitorLook.Of(new MonitorPlace("one", after, 0), penMonitor),
        };

        server.Tick();

        Assert.Equal(after, world.Monitor);
        Assert.Null(server.Pictures);
    }

    private PenRegion Change(int left, int top, int width, int height, int rotationDeg = 0)
    {
        var edges = new PenRegion(left, top, width, height);
        _iPad.Monitor = new MonitorPlace("one", edges, rotationDeg);
        return edges;
    }
}
