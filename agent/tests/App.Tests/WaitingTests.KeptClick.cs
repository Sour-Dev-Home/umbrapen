using System.Net;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What may happen between "Connect iPad" and the open port.</summary>
public sealed partial class WaitingTests
{
    private const int Lock = 0x7; // WTS_SESSION_LOCK
    private const int Unlock = DesktopWatch.Unlock;
    private static readonly HomeNetwork Elsewhere =
        new HomeNetwork.Found(TestNetwork.Home with { Address = IPAddress.Parse("192.168.1.21") });

    [Theory]
    [InlineData("a lock")]
    [InlineData("a stall")]
    public void The_end_of_a_wait_is_forgotten_once_an_iPad_has_come(string what)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        _server.Disconnect(ByeReason.None);
        Later(2);
        Assert.Null(_connection.StartWaiting());
        Later(2);
        if (what == "a lock")
            Hear(Lock);
        else
            _world.NowMicros += 3_000 * World.Ms;
        Later(2);
        Assert.Equal((WaitEnd.Interrupted, true), (_connection.LastEnd, _connection.IsOpen));

        Connect(DeviceId);
        Later(5);
        Assert.Equal(WaitEnd.None, _connection.LastEnd);
        _server.Disconnect(ByeReason.None);
        Later(125);

        Closed();
        Assert.Equal(WaitEnd.None, _connection.LastEnd);
        Assert.Single(_network.Opened);
    }

    /// <summary>The user unlocked the PC and clicked, and only then does the message arrive.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(60)]
    public void The_late_message_of_an_unlock_only_puts_the_click_off(int secondsAfter)
    {
        Pair(DeviceId);
        Assert.Null(_connection.StartWaiting());
        Later(secondsAfter);

        Hear(Unlock);
        _connection.Tick();

        // As after every lock: closed until the desktop has stayed open.
        Closed();
        Assert.True(_connection.IsWaiting);
        Later(2);
        IsWaiting();
        Later(TenMinutes - 2);
        IsWaiting();
        Later(3);
        Closed();
    }

    [Theory]
    [InlineData(Lock)]
    [InlineData(Unlock, Lock)]
    [InlineData(Lock, Unlock)]
    // To and from the console or a remote desktop, and one that is new to us.
    [InlineData(0x1)]
    [InlineData(0x2)]
    [InlineData(0x3)]
    [InlineData(0x4)]
    [InlineData(0xFF)]
    public void Every_other_message_about_the_session_ends_the_click(params int[] kinds)
    {
        Pair(DeviceId);
        // Also before the port is open.
        _server.Resumed();
        Assert.Null(_connection.StartWaiting());

        foreach (var kind in kinds)
            Hear(kind);
        Later(5);

        Closed();
        Assert.Equal((WaitEnd.Interrupted, false), (_connection.LastEnd, _connection.IsWaiting));
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void An_unlock_over_70_seconds_after_the_click_ends_the_wait()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(71);

        Hear(Unlock);
        Later(5);

        Closed();
        Assert.Equal((WaitEnd.Interrupted, false), (_connection.LastEnd, _connection.IsWaiting));
    }

    [Fact]
    public void A_locked_desktop_after_the_message_of_an_unlock_ends_the_click()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Hear(Unlock);

        _world.IsOpen = false;
        Later(1);
        _world.IsOpen = true;
        Later(5);

        Closed();
        Assert.Equal(WaitEnd.Interrupted, _connection.LastEnd);
    }

    [Theory]
    [InlineData("a click while the pen is off")]
    [InlineData("a click whose port was open")]
    [InlineData("a start whose port was open")]
    public void Another_network_ends_a_click_that_waits_for_the_pen(string what)
    {
        Pair(DeviceId);
        if (what == "a click while the pen is off")
        {
            _server.Resumed();
            Assert.Null(_connection.StartWaiting());
        }
        else
        {
            if (what == "a start whose port was open")
                AgentWiring.WaitFromTheStart(_server, _connection);
            else
                _connection.StartWaiting();
            Later(5);
            _server.Resumed();
            _connection.Tick();
        }

        Closed();
        Assert.True(_connection.IsWaiting);
        var before = _network.Opened.Count;
        _network.Network = Elsewhere;
        Later(5);

        Assert.Equal([ConnectionProblem.NetworkChangedWhileWaiting], _lost);
        Assert.Equal((false, false, 0), (_connection.IsOpen, _connection.IsWaiting, _network.OpenPorts));
        Assert.Equal(before, _network.Opened.Count);
    }

    /// <summary>As the Wi-Fi right after a sleep: nothing to compare with, so the checks of every opening decide.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_a_network_at_the_click_the_one_at_the_opening_counts(bool isThereThen)
    {
        Pair(DeviceId);
        _server.Resumed();
        _network.Network = new HomeNetwork.None();
        Assert.Null(_connection.StartWaiting());

        if (isThereThen)
            _network.Network = Elsewhere;
        Later(2);

        if (isThereThen)
            IsWaiting();
        else
            Assert.Equal([ConnectionProblem.NoNetwork], _lost);
        Assert.Equal(isThereThen, _connection.IsWaiting);
    }

    [Fact]
    public void A_pause_while_the_port_opens_closes_it_at_once()
    {
        Pair(DeviceId);
        _network.OnListen = _server.Pause;

        Assert.Null(_connection.StartWaiting());

        Closed();
        Assert.Equal((WaitEnd.None, false), (_connection.LastEnd, _connection.IsWaiting));
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void News_of_a_sleep_while_the_port_opens_closes_it_and_keeps_the_click()
    {
        Pair(DeviceId);
        _network.OnListen = () =>
        {
            _network.OnListen = null;
            _server.Resumed();
        };

        Assert.Null(_connection.StartWaiting());

        Closed();
        Assert.True(_connection.IsWaiting);
        Assert.Single(_network.Opened);
        Later(2);
        IsWaiting();
        Assert.Equal(2, _network.Opened.Count);
    }

    /// <summary>The port was open before the click, for an iPad that lost its connection.</summary>
    [Fact]
    public void News_of_a_sleep_during_a_click_leaves_the_two_minutes_of_an_iPad_alone()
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
                _server.Resumed();
        };

        Assert.Null(connection.StartWaiting());

        Assert.Equal((true, true, null), (connection.IsOpen, connection.IsWaiting, connection.WaitsUntilUs));
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        connection.Tick();
        Assert.NotNull(connection.WaitsUntilUs);
        Assert.Single(_network.Opened);
    }

    /// <summary>Closing the new port would say goodbye to it, and it then forgets its key.</summary>
    [Fact]
    public void News_of_a_sleep_leaves_an_iPad_alone_that_connects_while_the_port_opens()
    {
        Pair(DeviceId);
        var looks = 0;
        using var connection = WithLooks(() =>
        {
            // At the click, before the port opens, and once it is open.
            if (++looks != 3)
                return;
            Connect(DeviceId);
            _server.Resumed();
        });

        Assert.Null(connection.StartWaiting());

        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.True(connection.IsOpen);
        connection.Tick();
        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.Equal((true, false), (connection.IsOpen, connection.IsWaiting));
        Assert.Single(_network.Opened);
    }

    [Theory]
    [InlineData("before the lock")]
    [InlineData("after the lock")]
    public void The_end_of_a_wait_is_no_news_after_a_visit_that_no_look_saw(string when)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(1);

        if (when == "before the lock")
            Visit();
        Hear(Lock);
        _connection.Tick();
        if (when == "after the lock")
        {
            Assert.Equal(WaitEnd.Interrupted, _connection.LastEnd);
            Visit();
        }

        Later(2);
        Closed();
        Assert.Equal((WaitEnd.None, false), (_connection.LastEnd, _connection.IsWaiting));

        void Visit()
        {
            Connect(DeviceId);
            _server.Disconnect(ByeReason.None);
        }
    }

    [Fact]
    public void A_wait_that_had_begun_never_says_that_the_PC_was_not_ready()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(69);
        _server.Resumed();
        _connection.Tick();
        Closed();
        Assert.True(_connection.IsWaiting);

        for (var turn = 0; turn < 15; turn++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
            if (turn == 5)
                _server.Resumed();
        }

        _connection.Tick();

        Closed();
        Assert.Equal((WaitEnd.Interrupted, false), (_connection.LastEnd, _connection.IsWaiting));
    }

    /// <summary>A connection that does this at each of its looks at the network.</summary>
    private Connection WithLooks(Action onFind) => new(
        _server, _store, _world,
        _network.Parts(_server) with
        {
            FindNetwork = () =>
            {
                onFind();
                return _network.Network;
            },
        },
        _lost.Add);

    private void Hear(int kind) =>
        DesktopWatch.Pass(DesktopWatch.SessionChange, kind, _server, error => Assert.Fail(error.ToString()));
}
