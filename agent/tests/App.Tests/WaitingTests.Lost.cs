using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The 10 minutes after an iPad lost its connection or said goodbye (ADR 0012, 2026-12-28).</summary>
public sealed partial class WaitingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_iPad_that_is_back_after_nine_minutes_and_59_seconds_gets_in(bool saysGoodbye)
    {
        LoseTheIPad(saysGoodbye);

        Later(599);
        Assert.True(_connection.IsOpen);
        Connect(DeviceId);
        Later(1);

        Assert.True(_connection.IsOpen);
        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_ten_minutes_the_port_is_closed(bool saysGoodbye)
    {
        LoseTheIPad(saysGoodbye);

        Later(601);

        Closed();
    }

    [Fact]
    public void During_those_ten_minutes_a_key_that_is_not_saved_gets_no_answer()
    {
        LoseTheIPad();
        Later(540);
        var stranger = Client([.. Enumerable.Repeat((byte)9, 16)]);

        _server.Receive(stranger.Init, stranger);

        Assert.True(_connection.IsOpen);
        Assert.Empty(stranger.Received);
    }

    [Fact]
    public void Removing_the_iPad_ends_those_ten_minutes()
    {
        LoseTheIPad();
        Later(300);

        Assert.True(_store.Remove(DeviceId));
        Later(1);

        Closed();
    }

    [Fact]
    public void A_pause_ends_those_ten_minutes_for_good()
    {
        LoseTheIPad();
        Later(300);

        Pause();
        Later(1);
        Closed();
        Resume();
        Later(1);

        Closed();
    }

    [Fact]
    public void A_change_of_network_ends_those_ten_minutes()
    {
        LoseTheIPad();
        Later(300);

        _network.Network = new HomeNetwork.NotPrivate();
        Later(1);

        Assert.Equal((false, 0), (_connection.IsOpen, _network.OpenPorts));
        Assert.Equal([ConnectionProblem.NetworkChanged], _lost);
    }

    [Fact]
    public void Stop_waiting_ends_those_ten_minutes()
    {
        LoseTheIPad();
        Later(300);
        Assert.Null(_connection.StartWaiting());

        _connection.StopWaiting();

        Closed();
    }

    /// <summary>ADR 0012's other row: what a pause sent away has 2 minutes, not 10.</summary>
    [Theory]
    [InlineData(119, true)]
    [InlineData(120, false)]
    public void After_a_pause_it_is_still_two_minutes(int seconds, bool isOpen)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        Pause();
        Later(1);
        Resume();
        _connection.Tick();

        Later(seconds);

        Assert.Equal(isOpen, _connection.IsOpen);
    }

    [Theory]
    [MemberData(nameof(TheUserGoes))]
    public void After_a_lock_or_a_sleep_the_first_two_minutes_still_run(string what)
    {
        LoseTheIPad();
        var lostUs = _world.NowMicros;
        // A stall takes a minute of its own.
        Later(what == "a stall" ? 30 : 60);

        GoAndComeBack(what);
        LaterUntil(lostUs, seconds: 110);
        Assert.True(_connection.IsOpen);
        Connect(DeviceId);
        Later(1);

        Assert.True(_connection.IsOpen);
        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
    }

    [Theory]
    [MemberData(nameof(TheUserGoes))]
    public void After_a_lock_or_a_sleep_the_port_closes_at_two_minutes(string what)
    {
        LoseTheIPad();
        var lostUs = _world.NowMicros;
        Later(what == "a stall" ? 30 : 60);

        GoAndComeBack(what);
        LaterUntil(lostUs, seconds: 130);

        Closed();
    }

    [Theory]
    [MemberData(nameof(TheUserGoes))]
    public void A_lock_or_a_sleep_at_minute_five_closes_the_port_for_good(string what)
    {
        LoseTheIPad();
        Later(300);

        UserGoes(what);
        _connection.Tick();
        Closed();
        Return(what);
        Later(5);

        Closed();
        Assert.Single(_network.Opened);
    }

    [Theory]
    [MemberData(nameof(TheUserGoes))]
    public void An_iPad_that_connects_after_a_lock_at_minute_five_and_before_the_look_is_cut(string what)
    {
        LoseTheIPad();
        Later(300);

        UserGoes(what);
        var client = Client(DeviceId);
        _world.Activate(_server, client);
        Assert.NotNull(_server.Status.ConnectedKeyId);
        _connection.Tick();

        Closed();
        Assert.Null(_server.Status.ConnectedKeyId);
        Assert.DoesNotContain(client.Messages(), message => message is Message.Bye);
    }

    [Fact]
    public void An_iPad_that_is_lost_before_the_pen_is_free_again_has_two_minutes()
    {
        Pair(DeviceId);
        Assert.Null(_connection.StartWaiting());
        Connect(DeviceId);
        Later(1);
        _world.IsOpen = false;
        // Short enough for a client that sends nothing to keep its session.
        Later(1);
        _world.IsOpen = true;
        // A look in the second after the unlock, in which the pen is still off. Nothing is counted after it.
        _world.NowMicros += 100 * World.Ms;
        _server.Tick();
        _connection.Tick();
        Assert.True(_server.Status.IsWithheld);
        Assert.NotNull(_server.Status.ConnectedKeyId);
        _server.Disconnect(ByeReason.None);

        Later(119);
        Assert.True(_connection.IsOpen);
        Later(2);

        Closed();
    }

    public static TheoryData<string> TheUserGoes =>
        ["a lock", "a lock without a message", "another user", "a sleep", "a stall"];

    private void GoAndComeBack(string what)
    {
        UserGoes(what);
        Later(3);
        Return(what);
    }

    private void LaterUntil(long fromUs, int seconds)
    {
        while (_world.NowMicros < fromUs + (seconds * 1_000 * World.Ms))
            Later(1);
    }

    private void Return(string what)
    {
        _world.IsOpen = true;
        if (what is "a lock" or "another user")
            Hear(Unlock);
        else if (what == "a sleep")
            _server.Resumed();
    }

    private void LoseTheIPad(bool saysGoodbye = false)
    {
        Pair(DeviceId);
        Assert.Null(_connection.StartWaiting());
        var client = Client(DeviceId);
        _world.Activate(_server, client);
        _connection.Tick();
        if (saysGoodbye)
            client.Send(_server, seq => new Message.Bye(seq, 0));
        else
            _server.Disconnect(ByeReason.None);
        Assert.Null(_server.Status.ConnectedKeyId);
    }
}
