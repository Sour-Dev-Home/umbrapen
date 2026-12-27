using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>An iPad that connects after a lock or a sleep has ended the wait, and before the connection has looked.</summary>
public sealed partial class WaitingTests
{
    [Theory]
    [InlineData("a lock")]
    [InlineData("a lock without a message")]
    [InlineData("another user")]
    [InlineData("a sleep")]
    [InlineData("a sleep without a message")]
    [InlineData("a sleep without a message, after a tick")]
    public void An_iPad_that_connects_after_the_user_has_gone_is_sent_away_at_the_next_look(string what)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);
        UserGoes(what);

        var late = Client(DeviceId);
        _world.Activate(_server, late);
        // The control: it did get in.
        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        _connection.Tick();

        Closed();
        Assert.Null(_server.Status.ConnectedKeyId);
        // It may be the user's own, and the Safari page forgets its key after a goodbye.
        Assert.DoesNotContain(late.Messages(), message => message is Message.Bye);
        // As if none had come: the window must say why it is gone.
        Assert.Equal(WaitEnd.Interrupted, _connection.LastEnd);

        // Not after unlocking either, but with the next click.
        _world.IsOpen = true;
        _server.Resumed();
        Later(5);
        Closed();
        Assert.Single(_network.Opened);
        Assert.Null(_connection.StartWaiting());
        IsWaiting();
        Connect(DeviceId);
        Later(2);
        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        Assert.True(_connection.IsOpen);
    }

    [Theory]
    [InlineData("it was here less than two minutes ago")]
    [InlineData("the late message of an unlock")]
    [InlineData("the late message that the PC woke up")]
    [InlineData("it was connected before the lock")]
    public void An_iPad_that_may_connect_then_stays(string why)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);
        switch (why)
        {
            case "it was here less than two minutes ago":
                Connect(DeviceId);
                Later(1);
                _server.Disconnect(ByeReason.None);
                Later(10);
                _connection.StartWaiting();
                Hear(Lock);
                break;
            case "the late message of an unlock":
                Hear(Unlock);
                break;
            case "the late message that the PC woke up":
                _server.Resumed();
                break;
            default:
                // Its connection broke in the same second, so it comes with a new one.
                Connect(DeviceId);
                Hear(Lock);
                break;
        }

        Connect(DeviceId);
        // Shorter than the 3 s of silence that end a session.
        Later(2);

        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        Assert.Equal((true, false), (_connection.IsOpen, _connection.IsWaiting));
        Assert.Single(_network.Opened);
    }

    /// <summary>The server has its own thread, so an iPad can come while the connection looks.</summary>
    [Theory]
    [InlineData("before the look")]
    [InlineData("during the look")]
    public void An_iPad_that_connects_during_the_look_after_a_lock_does_not_stay(string locked)
    {
        Pair(DeviceId);
        var clock = new HeardClock(_world);
        using var connection = new Connection(_server, _store, clock, _network.Parts(_server), _lost.Add);
        connection.StartWaiting();
        if (locked == "before the look")
            Hear(Lock);
        var hasConnected = false;
        // The look has read how the server is, and works out whether the wait goes on.
        clock.OnAsked = () =>
        {
            clock.OnAsked = null;
            if (locked == "during the look")
                Hear(Lock);
            Connect(DeviceId);
            hasConnected = _server.Status.ConnectedKeyId is not null;
        };

        connection.Tick();
        connection.Tick();

        Assert.True(hasConnected);
        Assert.Null(_server.Status.ConnectedKeyId);
        Assert.Equal((false, 0, false), (connection.IsOpen, _network.OpenPorts, connection.IsWaiting));
    }

    [Fact]
    public void Stop_does_not_keep_an_iPad_that_connected_after_a_sleep()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);
        UserGoes("a sleep without a message");
        Connect(DeviceId);

        _connection.StopWaiting();

        Closed();
        Assert.Null(_server.Status.ConnectedKeyId);
        // The user ended it, so there is nothing to explain.
        Assert.Equal(WaitEnd.None, _connection.LastEnd);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_lock_while_the_port_opens_sends_only_an_iPad_away_that_came_after_it(bool isAfter)
    {
        Pair(DeviceId);
        var client = Client(DeviceId);
        _network.OnListen = () =>
        {
            _network.OnListen = null;
            if (isAfter)
                Hear(Lock);
            _world.Activate(_server, client);
            if (!isAfter)
                Hear(Lock);
        };

        Assert.Null(_connection.StartWaiting());
        _connection.Tick();

        Assert.Equal(
            (!isAfter, !isAfter), (_connection.IsOpen, _server.Status.ConnectedKeyId is not null));
        Assert.DoesNotContain(client.Messages(), message => message is Message.Bye);
    }

    [Fact]
    public void The_port_closes_for_a_late_iPad_also_when_the_pen_cannot_be_lifted()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);
        UserGoes("a lock");
        Connect(DeviceId);
        _world.PenFails = true;

        Assert.ThrowsAny<Exception>(_connection.Tick);

        _world.PenFails = false;
        Closed();
        Assert.Null(_server.Status.ConnectedKeyId);
    }

    /// <summary>The look after it took each paired iPad for a new one, which has 2 minutes to connect.</summary>
    [Fact]
    public void News_of_a_sleep_while_the_port_opens_gives_no_other_iPad_two_minutes()
    {
        Pair(DeviceId);
        Pair([.. Enumerable.Repeat((byte)8, 16)]);
        _network.OnListen = () =>
        {
            _network.OnListen = null;
            Connect(DeviceId);
            _server.Resumed();
        };
        Assert.Null(_connection.StartWaiting());
        _connection.Tick();
        Assert.True(_connection.IsOpen);

        _server.Disconnect(ByeReason.None);
        Assert.True(_store.Remove(DeviceId));
        _connection.Tick();

        Closed();
    }

    /// <summary>
    /// The port was open for an iPad that was connected when the PC fell asleep. Gone for over 2 minutes means a click
    /// (ADR 0012), whoever comes first after waking.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void After_a_long_sleep_no_iPad_gets_in_without_a_click(bool isAnother, bool hasLookedBeforeTheTick)
    {
        byte[] other = [.. Enumerable.Repeat((byte)8, 16)];
        Pair(DeviceId);
        Pair(other);
        ConnectedBeforeASleepOf(minutes: 10);
        if (hasLookedBeforeTheTick)
        {
            // It finds the session from before the sleep, which nobody has ended yet.
            Assert.NotNull(_server.Status.ConnectedKeyId);
            _connection.Tick();
            _server.Tick();
        }

        var client = Client(isAnother ? other : DeviceId);
        _world.Activate(_server, client);
        Assert.NotNull(_server.Status.ConnectedKeyId);
        _connection.Tick();

        Closed();
        Assert.Null(_server.Status.ConnectedKeyId);
        Assert.DoesNotContain(client.Messages(), message => message is Message.Bye);
        Assert.Equal(WaitEnd.Interrupted, _connection.LastEnd);
        Later(5);
        Closed();
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void After_a_sleep_of_a_minute_the_iPad_comes_back_without_a_click()
    {
        Pair(DeviceId);
        ConnectedBeforeASleepOf(minutes: 1);

        Connect(DeviceId);
        Later(2);

        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        Assert.Equal((true, WaitEnd.None), (_connection.IsOpen, _connection.LastEnd));
        Assert.Single(_network.Opened);
    }

    /// <summary>It is seen once a second, so its session may be as old as it likes.</summary>
    [Fact]
    public void A_session_that_goes_on_through_a_lock_stays()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        var client = Client(DeviceId);
        _world.Activate(_server, client);
        for (var second = 0; second < 200; second++)
        {
            if (second == 100)
                Hear(Lock);
            Later(1);
            foreach (var ping in client.Messages().OfType<Message.Ping>())
                _world.Answer(_server, client, ping);
        }

        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        Assert.True(_connection.IsOpen);
    }

    [Theory]
    [InlineData("the code still shows", true)]
    [InlineData("the code ran out before the look", true)]
    [InlineData("a lock had deleted the code", false)]
    [InlineData("the code was cancelled before", false)]
    public void Beside_a_code_an_iPad_stays_only_if_the_code_let_it_in(string what, bool stays)
    {
        Pair(DeviceId);
        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());
        Later(1);
        if (what == "a lock had deleted the code")
            Hear(Lock);
        else if (what == "the code was cancelled before")
            _server.HidePairingCode();

        Connect(DeviceId);
        if (what == "the code ran out before the look")
            _server.HidePairingCode();
        _connection.Tick();

        Assert.Equal((stays, stays), (_connection.IsOpen, _server.Status.ConnectedKeyId is not null));
        // Who cancels a code knows why.
        Assert.Equal(
            what == "a lock had deleted the code" ? WaitEnd.Interrupted : WaitEnd.None, _connection.LastEnd);
    }

    /// <summary>
    /// Found by a day in random order: one iPad had just gone, another one came in its 2 minutes, and then the first one
    /// was removed. Once a look has seen that, a removed one lets nobody in any more.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Removing_the_iPad_that_was_here_does_not_cut_the_one_that_has_just_come(bool isJustRemoved)
    {
        byte[] other = [.. Enumerable.Repeat((byte)8, 16)];
        Pair(DeviceId);
        Pair(other);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        _server.Disconnect(ByeReason.None);
        Later(10);

        if (!isJustRemoved)
        {
            // A wait keeps the port open past that look, and a lock ends it.
            Assert.Null(_connection.StartWaiting());
            Assert.True(_store.Remove(DeviceId));
            Later(1);
            Hear(Lock);
        }

        Connect(other);
        if (isJustRemoved)
            Assert.True(_store.Remove(DeviceId));
        _connection.Tick();

        Assert.Equal(
            (isJustRemoved, isJustRemoved), (_connection.IsOpen, _server.Status.ConnectedKeyId is not null));
    }

    /// <summary>Whoever clicks "Add iPad" and "Cancel" in the same second doesn't cut the one that has just come.</summary>
    [Fact]
    public void An_iPad_that_the_wait_let_in_stays_after_a_code_that_was_cancelled_at_once()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(1);
        Connect(DeviceId);

        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());
        _server.HidePairingCode();
        Later(2);

        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        Assert.True(_connection.IsOpen);
    }

    /// <summary>A connection that was accepted before the port closed can still bring a session.</summary>
    [Fact]
    public void An_iPad_that_slips_in_while_the_port_closes_hears_no_goodbye_either()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(1);
        UserGoes("a lock");
        Connect(DeviceId);
        var second = Client(DeviceId);
        _network.OnClose = () => _world.Activate(_server, second);

        _connection.Tick();

        Closed();
        Assert.Null(_server.Status.ConnectedKeyId);
        Assert.DoesNotContain(second.Messages(), message => message is Message.Bye);
    }

    [Fact]
    public void An_iPad_that_slips_in_while_the_port_closes_for_news_of_a_sleep_keeps_its_key()
    {
        Pair(DeviceId);
        var client = Client(DeviceId);
        _network.OnListen = () =>
        {
            _network.OnListen = null;
            _server.Resumed();
        };
        _network.OnClose = () =>
        {
            _network.OnClose = null;
            _world.Activate(_server, client);
        };

        Assert.Null(_connection.StartWaiting());

        Closed();
        Assert.True(_connection.IsWaiting);
        Assert.DoesNotContain(client.Messages(), message => message is Message.Bye);
    }

    /// <summary>The port was open before the click, for that iPad.</summary>
    [Fact]
    public void A_lock_during_the_click_leaves_the_two_minutes_of_an_iPad_alone()
    {
        Pair(DeviceId);
        Action? onFind = null;
        using var connection = WithLooks(() => onFind?.Invoke());
        connection.StartWaiting();
        Connect(DeviceId);
        connection.Tick();
        _server.Disconnect(ByeReason.None);
        connection.Tick();
        // The look when the port opens, and not the one of the click.
        var looks = 0;
        onFind = () =>
        {
            if (++looks == 2)
                Hear(Lock);
        };

        Assert.Null(connection.StartWaiting());

        Assert.Equal((true, false, WaitEnd.Interrupted), (connection.IsOpen, connection.IsWaiting, connection.LastEnd));
        Connect(DeviceId);
        connection.Tick();
        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.True(connection.IsOpen);
        Assert.Single(_network.Opened);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(600, false)]
    public void An_iPad_that_was_paired_just_before_a_sleep_has_its_two_minutes_only(int secondsAsleep, bool stays)
    {
        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());
        Later(1);
        Pair(DeviceId);
        _server.HidePairingCode();
        _world.NowMicros += secondsAsleep * 1_000 * World.Ms;

        Connect(DeviceId);
        _connection.Tick();

        Assert.Equal((stays, stays), (_connection.IsOpen, _server.Status.ConnectedKeyId is not null));
    }

    // With the server's last tick and the connection's last look right before it.
    private void ConnectedBeforeASleepOf(int minutes)
    {
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        Assert.False(_connection.IsWaiting);
        _world.NowMicros += minutes * 60_000 * World.Ms;
    }

    private void UserGoes(string what)
    {
        switch (what)
        {
            case "a lock":
                Hear(Lock);
                break;
            case "a lock without a message":
                _world.IsOpen = false;
                _server.Tick();
                break;
            case "another user":
                Hear(0x2); // WTS_CONSOLE_DISCONNECT
                break;
            case "a sleep":
                _server.Suspending();
                break;
            default:
                _world.NowMicros += 60_000 * World.Ms;
                if (what.EndsWith("a tick", StringComparison.Ordinal))
                    _server.Tick();
                break;
        }
    }
}
