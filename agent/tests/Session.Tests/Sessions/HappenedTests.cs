using Umbrapen.Core;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>What the server tells the event log of its sessions and of the PC's screen.</summary>
public sealed class HappenedTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] KeyId = new byte[16];

    private readonly List<LogEvent> _told = [];
    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]);
    private readonly TestClient _again = new(KeyId, new byte[32]);

    public HappenedTests()
    {
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
        _server = new SessionServer(_world, _world, _world, _world, _world) { Happened = _told.Add };
    }

    public void Dispose()
    {
        _server.Dispose();
        _client.Dispose();
        _again.Dispose();
    }

    [Theory]
    [InlineData(PenPhase.Down, LogEvent.ConnectionLostWhileDrawing)]
    [InlineData(PenPhase.Move, LogEvent.ConnectionLostWhileDrawing)]
    [InlineData(PenPhase.Up, LogEvent.ConnectionLost)]
    [InlineData(PenPhase.Hover, LogEvent.ConnectionLost)]
    public void A_lost_connection_says_whether_the_Pencil_was_on_the_glass(PenPhase last, LogEvent told)
    {
        _world.Activate(_server, _client);
        _client.Send(_server, _ => _world.PenFrame(10, PenPhase.Down));
        _client.Send(_server, _ => _world.PenFrame(12, last));
        // Late: it says nothing about now.
        _client.Send(_server, _ => _world.PenFrame(11, last == PenPhase.Up ? PenPhase.Down : PenPhase.Up));
        Assert.Equal([LogEvent.Connected], _told);

        Silence();

        Assert.Equal([LogEvent.Connected, told], _told);
    }

    [Fact]
    public void The_same_iPad_again_and_a_goodbye()
    {
        _world.Activate(_server, _client);
        _world.Activate(_server, _again);
        _again.Send(_server, seq => new Message.Bye(seq, 0));

        Assert.Equal(
            [LogEvent.Connected, LogEvent.ConnectionLost, LogEvent.Connected, LogEvent.Disconnected], _told);
    }

    [Fact]
    public void A_pause_and_a_removal_are_said_once_and_not_as_a_lost_connection()
    {
        _world.Activate(_server, _client);
        _server.Pause();
        _server.Pause();
        _server.Resume();
        _server.Resume();
        _world.Activate(_server, _again);
        _server.Remove(KeyId);

        Assert.Equal(
            [LogEvent.Connected, LogEvent.Paused, LogEvent.Resumed, LogEvent.Connected, LogEvent.Removed], _told);
    }

    [Fact]
    public void A_pen_that_is_off_is_said_once_while_an_iPad_is_connected_and_never_without_one()
    {
        _world.IsOpen = false;
        Tick(3);
        _world.IsOpen = true;
        Tick(20);
        _server.Suspending();
        _server.Resumed();
        Tick(20);
        Assert.Empty(_told);

        _world.Activate(_server, _client);
        _world.IsOpen = false;
        Tick(3);
        _server.SessionChanged();
        _world.IsOpen = true;
        Tick(20);
        _server.Suspending();
        _server.Resumed();
        _client.Send(_server, _ => _world.PenFrame(10, PenPhase.Hover));
        Tick(20);

        Assert.Equal(
            [LogEvent.Connected, LogEvent.PenOffLocked, LogEvent.PenBack, LogEvent.PenOffSleep, LogEvent.PenBack],
            _told);
    }

    [Theory]
    [InlineData("drop", LogEvent.ConnectionLost)]
    [InlineData("goodbye", LogEvent.Disconnected)]
    [InlineData("pause", LogEvent.Paused)]
    [InlineData("remove", LogEvent.Removed)]
    public void An_unlock_after_the_iPad_has_gone_is_not_said(string how, LogEvent told)
    {
        _world.Activate(_server, _client);
        _world.IsOpen = false;
        Tick(3);
        switch (how)
        {
            case "drop":
                Silence();
                break;
            case "goodbye":
                _client.Send(_server, seq => new Message.Bye(seq, 0));
                break;
            case "pause":
                _server.Pause();
                break;
            default:
                _server.Remove(KeyId);
                break;
        }

        _world.IsOpen = true;
        Tick(20);

        Assert.Equal([LogEvent.Connected, LogEvent.PenOffLocked, told], _told);
    }

    [Theory]
    [InlineData("tick", false, LogEvent.PenOffSleep)]
    [InlineData("message", false, LogEvent.PenOffSleep)]
    [InlineData("packet", false, LogEvent.PenOffSleep)]
    [InlineData("unlock", false, LogEvent.PenOffSleep)]
    [InlineData("closed port", false, LogEvent.PenOffSleep)]
    [InlineData("tick", true, LogEvent.PenOffLocked)]
    [InlineData("message", true, LogEvent.PenOffLocked)]
    [InlineData("packet", true, LogEvent.PenOffLocked)]
    [InlineData("unlock", true, LogEvent.PenOffLocked)]
    [InlineData("closed port", true, LogEvent.PenOffLocked)]
    public void After_a_sleep_nothing_tells_when_the_PC_woke(string first, bool isLocked, LogEvent told)
    {
        Connect();
        if (isLocked)
        {
            _world.IsOpen = false;
            Tick(3);
        }

        _server.Suspending();
        // Still on its way when the PC goes to sleep.
        _client.Send(_server, _ => _world.PenFrame(20, PenPhase.Down));
        Tick(3);
        WakeAfterHours(first);

        Assert.Equal([LogEvent.Connected, told], _told);
        // The next session says that there was an end, and its own is said as usual.
        _world.Activate(_server, _again);
        Silence();
        Assert.Equal(
            [
                LogEvent.Connected, told, LogEvent.ConnectionLostEarlier, LogEvent.Connected, LogEvent.ConnectionLost,
            ],
            _told);
    }

    /// <summary>Windows announces the sleep, and the iPad says goodbye before the PC sleeps.</summary>
    [Fact]
    public void A_goodbye_just_before_a_sleep_is_not_said_later_as_a_loss()
    {
        Connect();
        _server.Suspending();
        _client.Send(_server, seq => new Message.Bye(seq, 0));
        WakeAfterHours("message");

        _world.Activate(_server, _again);

        Assert.Equal([LogEvent.Connected, LogEvent.PenOffSleep, LogEvent.Connected], _told);
    }

    [Theory]
    [InlineData(4_000, true)]
    [InlineData(4_000, false)]
    [InlineData(2_000, true)]
    [InlineData(2_000, false)]
    public void A_loss_that_a_stall_hid_is_said_once_with_the_next_session(int stallMs, bool isSameIPad)
    {
        byte[] otherId = [.. Enumerable.Repeat((byte)5, 16)];
        Assert.True(_world.TryAdd(otherId, new byte[32], "Other iPad"));
        using var other = new TestClient(otherId, new byte[32]);
        using var third = new TestClient(otherId, new byte[32]);
        Connect();
        _world.NowMicros += stallMs * Ms;
        _server.Tick();
        // Nothing comes from the iPad any more.
        Silence();
        LogEvent[] before = stallMs > 3_000 ? [LogEvent.Connected] : [LogEvent.Connected, LogEvent.PenOffGap];
        Assert.Equal(before, _told);

        _world.Activate(_server, isSameIPad ? _again : other);
        Assert.Equal([.. before, LogEvent.ConnectionLostEarlier, LogEvent.Connected], _told);

        Silence();
        _world.Activate(_server, third);
        Assert.Equal([LogEvent.ConnectionLost, LogEvent.Connected], _told[^2..]);
        Assert.Single(_told, LogEvent.ConnectionLostEarlier);
    }

    [Fact]
    public void A_hidden_loss_is_forgotten_when_the_program_ends()
    {
        Connect();
        _world.NowMicros += 4_000 * Ms;
        _server.Tick();

        _server.Dispose();

        Assert.Equal([LogEvent.Connected], _told);
    }

    [Theory]
    [InlineData("tick")]
    [InlineData("message")]
    [InlineData("packet")]
    [InlineData("unlock")]
    [InlineData("closed port")]
    public void Nor_after_one_that_nothing_told_of(string first)
    {
        Connect();

        WakeAfterHours(first);

        Assert.Equal([LogEvent.Connected], _told);
    }

    [Fact]
    public void An_iPad_that_goes_on_after_a_short_sleep_is_said_as_usual()
    {
        Connect();
        _server.Suspending();
        _world.NowMicros += 2_000 * Ms;
        _server.Resumed();
        Tick(20);
        Assert.Equal([LogEvent.Connected, LogEvent.PenOffSleep], _told);

        _client.Send(_server, _ => _world.PenFrame(30, PenPhase.Down));
        Tick(1);
        Silence();

        Assert.Equal(
            [LogEvent.Connected, LogEvent.PenOffSleep, LogEvent.PenBack, LogEvent.ConnectionLostWhileDrawing], _told);
    }

    [Fact]
    public void A_sleep_that_never_came_hides_nothing_later()
    {
        Connect();
        _server.Suspending();
        for (var i = 0; i < 610; i++)
        {
            _world.NowMicros += 100 * Ms;
            var now = (ulong)_world.NowMicros;
            _client.Send(_server, seq => new Message.Pong(seq, now, now, now));
            _server.Tick();
        }

        Silence();

        Assert.Equal(
            [LogEvent.Connected, LogEvent.PenOffSleep, LogEvent.PenBack, LogEvent.ConnectionLost], _told);
    }

    [Fact]
    public void A_problem_of_the_pen_is_said_once_and_only_while_an_iPad_is_connected()
    {
        _server.SayPenFailed();
        Connect();
        _world.NowMicros += 28_800_000 * Ms;
        _server.SayPenFailed();
        Assert.Equal([LogEvent.Connected], _told);
        _server.Tick();
        _server.SayPenFailed();
        Assert.Equal([LogEvent.Connected], _told);

        _world.Activate(_server, _again);
        _server.SayPenFailed();
        _server.SayPenFailed();

        Assert.Equal(
            [LogEvent.Connected, LogEvent.ConnectionLostEarlier, LogEvent.Connected, LogEvent.PenFailed], _told);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_new_session_hears_of_the_pen_only_what_happens_in_it(bool isStillLocked)
    {
        _world.Activate(_server, _client);
        _world.IsOpen = false;
        Tick(3);
        Silence();
        // Otherwise the pen is only waiting still when the new session begins.
        _world.IsOpen = !isStillLocked;
        _world.Activate(_server, _again);
        Tick(1);
        _world.IsOpen = true;
        Tick(20);

        LogEvent[] inIt = isStillLocked ? [LogEvent.PenOffLocked, LogEvent.PenBack] : [];
        Assert.Equal(
            [LogEvent.Connected, LogEvent.PenOffLocked, LogEvent.ConnectionLost, LogEvent.Connected, .. inIt], _told);
    }

    [Theory]
    [InlineData(true, LogEvent.PairingEnded)]
    [InlineData(false, LogEvent.Paired)]
    public void A_pairing_says_how_it_ended(bool storageFails, LogEvent told)
    {
        _world.StorageFails = storageFails;
        var code = _server.ShowPairingCode();
        using var client = new TestClient(code.KeyId, code.Secret);
        client.Shake(_server);
        client.Send(_server, seq => new Message.DeviceName(seq, "new"));
        client.Received.Clear();
        _server.AnswerPairing(_world.Question!, allow: true);
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));

        Assert.Equal([told], _told);
    }

    /// <summary>Every way in which the PC's screen on the iPad ends has its own reason, and only the first counts.</summary>
    [Theory]
    [InlineData("pause", LogEvent.ScreenPaused)]
    [InlineData("stop on the PC", LogEvent.ScreenStopped)]
    [InlineData("stop on the iPad", LogEvent.ScreenStoppedOnIPad)]
    [InlineData("lock", LogEvent.ScreenLocked)]
    [InlineData("closed desktop", LogEvent.ScreenLocked)]
    [InlineData("sleep", LogEvent.ScreenSleep)]
    [InlineData("missed ticks", LogEvent.ScreenSleep)]
    [InlineData("monitor", LogEvent.ScreenMonitorChanged)]
    [InlineData("unread monitor", LogEvent.ScreenTaken)]
    [InlineData("goodbye", LogEvent.ScreenDisconnected)]
    [InlineData("away", LogEvent.ScreenNotBack)]
    [InlineData("no sign", LogEvent.ScreenSignGone)]
    [InlineData("unused", LogEvent.ScreenUnused)]
    [InlineData("code", LogEvent.ScreenForCode)]
    [InlineData("remove", LogEvent.ScreenRemoved)]
    [InlineData("failure", LogEvent.ScreenFailed)]
    [InlineData("quit", LogEvent.ScreenClosed)]
    public void The_PC_screen_says_why_it_ended(string how, LogEvent told)
    {
        using var iPad = new MirroredIPad();
        var server = iPad.Server;
        server.Happened = _told.Add;
        // The agreement asks the server each time, so it counts for the one that is running too.
        switch (how)
        {
            case "pause":
                server.Pause();
                break;
            case "stop on the PC":
                server.StopPictures();
                break;
            case "stop on the iPad":
                iPad.Finger(MirrorSignalKind.Stop);
                break;
            case "lock":
                server.SessionChanged();
                break;
            case "closed desktop":
                iPad.World.IsOpen = false;
                server.Tick();
                break;
            case "sleep":
                server.Suspending();
                break;
            case "missed ticks":
                iPad.World.NowMicros += 1_100 * Ms;
                server.Tick();
                break;
            case "monitor":
                iPad.World.Reach = Another(iPad.World);
                server.ScreenChanged();
                break;
            case "unread monitor":
                iPad.World.Reach = null;
                server.ScreenChanged();
                break;
            case "goodbye":
                iPad.Client!.Send(server, seq => new Message.Bye(seq, 0));
                break;
            case "away":
                iPad.Drop();
                iPad.Pass(60_000);
                break;
            case "no sign":
                iPad.Pass(5_000, seesSign: false);
                break;
            case "unused":
                iPad.Reach(MirrorState.Paused);
                for (var i = 0; i < 3_600 && !_told.Any(IsScreenEnd); i++)
                {
                    iPad.Pass(1_000);
                    if (server.CurrentMirroring is not null)
                        _ = iPad.Sends(3);
                }

                break;
            case "code":
                server.ShowPairingCode();
                break;
            case "remove":
                server.Remove(MirroredIPad.Id);
                break;
            case "failure":
                iPad.Mirroring.Stop();
                break;
            default:
                server.Dispose();
                break;
        }

        server.StopPictures();
        server.Tick();

        Assert.Equal([told], _told.Where(IsScreenEnd));
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("closed desktop")]
    [InlineData("sleep")]
    [InlineData("missed ticks")]
    [InlineData("monitor")]
    [InlineData("sign")]
    public void What_the_PC_did_while_the_iPad_was_away_is_not_said(string what)
    {
        using var iPad = new MirroredIPad();
        var server = iPad.Server;
        iPad.Drop();
        Assert.True(server.IsMirroringAgreed);
        server.Happened = _told.Add;

        switch (what)
        {
            case "lock":
                server.SessionChanged();
                break;
            case "closed desktop":
                iPad.World.IsOpen = false;
                break;
            case "sleep":
                server.Suspending();
                break;
            case "missed ticks":
                iPad.World.NowMicros += 1_100 * Ms;
                break;
            case "monitor":
                iPad.World.Reach = Another(iPad.World);
                server.ScreenChanged();
                break;
            default:
                server.StopPictures(LogEvent.ScreenSignGone);
                break;
        }

        server.Tick();

        Assert.False(server.IsMirroringAgreed);
        Assert.Empty(_told);
    }

    [Theory]
    [InlineData("tick")]
    [InlineData("message")]
    [InlineData("sign")]
    [InlineData("failure")]
    public void The_PC_screen_does_not_tell_when_the_PC_woke(string first)
    {
        using var iPad = new MirroredIPad();
        var server = iPad.Server;
        server.Happened = _told.Add;
        iPad.World.NowMicros += 28_800_000 * Ms;

        switch (first)
        {
            case "message":
                server.Resumed();
                break;
            case "sign":
                server.StopPictures(LogEvent.ScreenSignGone);
                break;
            case "failure":
                iPad.Mirroring.Stop();
                break;
        }

        server.Tick();

        Assert.False(server.IsMirroringAgreed);
        Assert.Empty(_told);
    }

    [Fact]
    public void The_PC_screen_that_starts_is_said()
    {
        _server.EnableMirroring<NoPictures>(_ => new NoPictures(), () => _world.Reach, signSaysSeen: null);
        Tick(20);
        _world.Activate(_server, _client);
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));

        Assert.True(_server.AnswerMirroring(_server.AskToMirror()!, show: true));

        Assert.Equal([LogEvent.Connected, LogEvent.ScreenStarted], _told);
    }

    private static Core.Pen.MirrorScope Another(World world) =>
        world.Reach!.Value with { Monitor = world.Reach.Value.Monitor with { Device = "two" } };

    private static bool IsScreenEnd(LogEvent what) => what is >= LogEvent.ScreenPaused and <= LogEvent.ScreenClosed;

    private sealed class NoPictures : INamedPictureSource
    {
        public static string WhatItShows => "Nothing.";

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            loss = null;
            return false;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
            throw new InvalidOperationException("No pictures here.");

        public void Clear()
        {
        }

        public void Dispose()
        {
        }
    }

    private void Connect() => _world.Activate(_server, _client);

    // What is first to run when the PC wakes, then everything else. Somebody is there to unlock it.
    private void WakeAfterHours(string first)
    {
        _world.NowMicros += 28_800_000 * Ms;
        switch (first)
        {
            case "message":
                _server.Resumed();
                break;
            case "packet":
                _client.Send(_server, _ => _world.PenFrame(21, PenPhase.Move));
                break;
            case "unlock":
                _server.SessionChanged();
                break;
            case "closed port":
                _server.Disconnect(ByeReason.Finished);
                break;
        }

        _server.Tick();
        _server.Resumed();
        _world.IsOpen = true;
        _server.SessionChanged();
        Tick(20);
        Silence();
    }

    // Until the connection counts as lost.
    private void Silence()
    {
        for (var i = 0; i < 31; i++)
        {
            _world.NowMicros += 100 * Ms;
            _server.Tick();
        }
    }

    private void Tick(int times)
    {
        for (var i = 0; i < times; i++)
            _server.Tick();
    }
}
