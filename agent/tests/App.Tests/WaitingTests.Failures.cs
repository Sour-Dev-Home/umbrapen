using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What is left of a wait that failed, was stopped or was called off: nothing.</summary>
public sealed partial class WaitingTests
{
    [Theory]
    [InlineData("network")]
    [InlineData("firewall")]
    public void A_start_that_fails_unexpectedly_opens_nothing_later(string where)
    {
        Pair(DeviceId);
        var failure = new InvalidOperationException("Not from Windows.");
        Exception? now = failure;
        var parts = _network.Parts(_server);
        using var connection = new Connection(
            _server, _store, _world,
            where == "network"
                ? parts with { FindNetwork = () => now is null ? _network.Network : throw now }
                : parts with { AskFirewall = () => now is null ? FirewallAccess.Allowed : throw now },
            _lost.Add);

        AgentWiring.WaitFromTheStart(_server, connection);
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(connection.Tick));
        now = null;
        connection.Tick();

        Assert.Equal((false, null), (connection.IsOpen, connection.WaitsUntilUs));
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void A_start_that_fails_once_the_port_is_open_closes_it()
    {
        Pair(DeviceId);
        var failure = new InvalidOperationException("Not from Windows.");
        using var connection = new Connection(
            _server, _store, _world,
            _network.Parts(_server) with
            {
                FindNetwork = () => _network.Opened.Count == 0 ? _network.Network : throw failure,
            },
            _lost.Add);

        AgentWiring.WaitFromTheStart(_server, connection);
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(connection.Tick));

        Assert.Single(_network.Opened);
        Assert.Equal((false, 0, null), (connection.IsOpen, _network.OpenPorts, connection.WaitsUntilUs));
        connection.Tick();
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void Stop_also_forgets_an_iPad_from_an_earlier_pause()
    {
        ComeBackFromAPauseWithoutTheIPad();
        Assert.Null(_connection.StartWaiting());

        _connection.StopWaiting();
        Closed();
        Pause();
        Later(1);
        Resume();
        Later(1);

        Closed();
    }

    [Fact]
    public void A_lock_before_the_port_is_open_also_forgets_an_iPad_from_an_earlier_pause()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        Pause();
        Later(1);
        Resume();
        // Asked right after unlocking, so the port has to wait, and then there is another lock.
        _server.SessionChanged();
        Assert.Null(_connection.StartWaiting());
        Assert.False(_connection.IsOpen);
        _server.SessionChanged();
        Later(2);
        Closed();

        Pause();
        Later(1);
        Resume();
        Later(1);

        Closed();
    }

    [Fact]
    public void A_program_without_a_listener_does_not_wait_at_the_start()
    {
        Pair(DeviceId);
        _network.Firewall = FirewallAccess.Missing;
        using var connection = new Connection(
            _server, _store, _world, _network.Parts(_server) with { HasListener = false }, _lost.Add);

        AgentWiring.WaitFromTheStart(_server, connection);
        connection.Tick();

        // Nobody is told to run the firewall script or to build a page.
        Assert.Empty(_lost);
        Assert.Equal((false, null), (connection.IsOpen, connection.WaitsUntilUs));
        // Asked for, it says why, as "Add iPad" does.
        Assert.Equal(ConnectionProblem.FirewallMissing, connection.StartWaiting());
    }

    [Fact]
    public void Only_a_development_build_has_a_listener()
    {
#if DEBUG
        const bool expected = true;
#else
        const bool expected = false;
#endif
        Assert.Equal(expected, ConnectionParts.Real(_server, _world, _ => { }).HasListener);
    }

    /// <summary>The port is open for the 2 minutes after a pause, and the iPad hasn't come back.</summary>
    private void ComeBackFromAPauseWithoutTheIPad()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        Pause();
        Later(1);
        Resume();
        Later(1);
        Assert.True(_connection.IsOpen);
    }
}
