using System.IO;
using System.Net;
using Umbrapen.Core;
using Umbrapen.Platform;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>
/// The 10 minutes for an iPad that is already paired (ADR 0018), with the real server and store and a pretended network.
/// </summary>
public sealed partial class WaitingTests : IDisposable
{
    private const int TenMinutes = 600;
    private static readonly byte[] DeviceId = [.. Enumerable.Repeat((byte)7, 16)];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly World _world = new();
    private readonly TestNetwork _network = new();
    private readonly List<ConnectionProblem> _lost = [];
    private readonly List<TestClient> _clients = [];
    private readonly DeviceStore _store;
    private readonly SessionServer _server;
    private readonly Connection _connection;

    public WaitingTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        _server = new SessionServer(_store, _world, _world, _world, _world);
        _connection = new Connection(_server, _store, _world, _network.Parts(_server), _lost.Add);
    }

    public void Dispose()
    {
        _server.Dispose();
        _connection.Dispose();
        _store.Dispose();
        _clients.ForEach(c => c.Dispose());
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_start_opens_the_port_for_a_paired_iPad()
    {
        Pair(DeviceId);

        AgentWiring.WaitFromTheStart(_server, _connection);
        // Not on the window's thread, which Windows could hold up.
        Assert.Empty(_network.Opened);
        Later(1);

        IsWaiting();
        Assert.Equal([TestNetwork.Home.Address], _network.Opened);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_paired_iPad_nothing_opens(bool isStart)
    {
        if (isStart)
            AgentWiring.WaitFromTheStart(_server, _connection);
        else
            Assert.Null(_connection.StartWaiting());
        // Pairing one later doesn't start it either.
        Pair(DeviceId);
        Later(2);

        Closed();
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void A_slow_start_does_not_count_as_a_sleep()
    {
        Pair(DeviceId);
        _world.NowMicros += 5_000 * World.Ms;

        AgentWiring.WaitFromTheStart(_server, _connection);
        Later(2);

        IsWaiting();
    }

    [Fact]
    public void A_start_while_the_PC_is_locked_opens_nothing_also_not_after_unlocking()
    {
        Pair(DeviceId);
        _world.IsOpen = false;

        AgentWiring.WaitFromTheStart(_server, _connection);
        Later(3);
        Assert.Empty(_network.Opened);
        _world.IsOpen = true;
        Later(5);

        Closed();
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void Connect_iPad_opens_a_new_port_when_the_open_one_takes_no_connections()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        _network.IsBroken = true;
        // Not by itself: a stranger may be the cause, and it may pass.
        Later(5);
        Assert.Single(_network.Opened);

        Assert.Null(_connection.StartWaiting());

        Assert.Equal(2, _network.Opened.Count);
        IsWaiting();
    }

    [Fact]
    public void Right_after_unlocking_the_port_waits_for_the_desktop_to_stay_open()
    {
        Pair(DeviceId);
        _server.SessionChanged();

        Assert.Null(_connection.StartWaiting());
        Assert.Empty(_network.Opened);
        _connection.Tick();
        Assert.Empty(_network.Opened);
        Later(1);

        IsWaiting();
    }

    /// <summary>
    /// The lock ended a code whose port is still open when the user presses "Connect iPad". It closes as always, and the
    /// wait begins once the desktop has stayed open, as if the port had been closed at the click.
    /// </summary>
    [Fact]
    public void Right_after_unlocking_with_the_port_still_open_the_click_is_not_forgotten()
    {
        ClickRightAfterUnlocking();

        _connection.Tick();
        Closed();
        Later(1);

        IsWaiting();
        Assert.Equal(_world.NowMicros + 600_000_000, _connection.WaitsUntilUs);
        Assert.Equal(2, _network.Opened.Count);
        Later(TenMinutes - 1);
        IsWaiting();
        Later(1);
        Closed();
    }

    [Theory]
    [InlineData("pause", false)]
    [InlineData("pause", true)]
    [InlineData("last iPad removed", false)]
    [InlineData("last iPad removed", true)]
    [InlineData("stop", false)]
    [InlineData("stop", true)]
    [InlineData("lock", false)]
    [InlineData("lock", true)]
    public void What_ends_a_wait_ends_one_that_has_not_begun(string what, bool isPortClosed)
    {
        ClickRightAfterUnlocking();
        if (isPortClosed)
            _connection.Tick();

        switch (what)
        {
            case "pause":
                Pause();
                Later(1);
                Resume();
                break;
            case "last iPad removed":
                Assert.True(_store.Remove(DeviceId));
                Later(2);
                // The wait was for the one that was there.
                Pair(DeviceId);
                break;
            case "stop":
                _connection.StopWaiting();
                break;
            default:
                _server.SessionChanged();
                break;
        }

        Later(5);

        Closed();
        Assert.Single(_network.Opened);
    }

    /// <summary>The PC was back before the click, and only the word of it came later.</summary>
    [Theory]
    [InlineData("a stall", false)]
    [InlineData("a stall", true)]
    [InlineData("the message that the PC woke up", false)]
    [InlineData("the message that the PC woke up", true)]
    public void News_of_a_sleep_that_was_over_does_not_take_the_click_away(string news, bool isAtOnce)
    {
        Pair(DeviceId);
        _world.NowMicros += 3_000 * World.Ms;
        if (news != "a stall")
            _server.Tick();
        Assert.Null(_connection.StartWaiting());
        if (!isAtOnce)
            _world.NowMicros += 900 * World.Ms;

        if (news == "a stall")
            _server.Tick();
        else
            _server.Resumed();
        _connection.Tick();

        // As after every sleep: closed until the pen is free again.
        Closed();
        Later(2);
        IsWaiting();
        Later(TenMinutes - 2);
        IsWaiting();
        Later(3);
        Closed();
    }

    [Fact]
    public void The_message_that_the_PC_woke_up_ends_a_wait_that_has_long_begun()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(71);

        _server.Resumed();
        _connection.Tick();
        Closed();
        Later(5);

        Closed();
        Assert.Equal(WaitEnd.Interrupted, _connection.LastEnd);
    }

    /// <summary>
    /// Nobody can tell whether this stall was over at the click or whether the PC fell asleep right after it.
    /// </summary>
    [Fact]
    public void A_stall_that_goes_on_for_over_a_second_after_the_click_ends_it()
    {
        Pair(DeviceId);
        _world.NowMicros += 3_000 * World.Ms;
        Assert.Null(_connection.StartWaiting());
        _world.NowMicros += 1_001 * World.Ms;

        Later(5);

        Closed();
        Assert.Equal(WaitEnd.Interrupted, _connection.LastEnd);
        Assert.Empty(_network.Opened);
    }

    /// <summary>The server ticks on, and only the connection hangs, before or while it opens the port.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_click_opens_nothing_much_later(bool isWhileOpening)
    {
        ClickRightAfterUnlocking();
        _connection.Tick();
        Closed();
        if (isWhileOpening)
            _network.OnListen = () => _world.NowMicros += 71_000 * World.Ms;

        for (var turn = 0; turn < (isWhileOpening ? 10 : 710); turn++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
        }

        _connection.Tick();

        Closed();
        Assert.Equal(WaitEnd.NotReady, _connection.LastEnd);
        Later(5);
        Closed();
    }

    /// <summary>The click has to wait because the connection hangs in a call of Windows.</summary>
    [Fact]
    public void A_lock_while_the_click_waits_for_the_connection_ends_it()
    {
        Pair(DeviceId);
        using var isAsked = new ManualResetEventSlim();
        var clock = new HeardClock(_world);
        using var connection = new Connection(_server, _store, clock, _network.Parts(_server), _lost.Add);
        var click = new Thread(() => connection.StartWaiting());
        _network.OnListen = () =>
        {
            _network.OnListen = null;
            clock.OnAsked = isAsked.Set;
            click.Start();
            isAsked.Wait(TimeSpan.FromSeconds(2));
            _server.SessionChanged();
            for (var turn = 0; turn < 10; turn++)
                _server.Tick();
        };

        connection.StartPairing();
        Assert.True(click.Join(TimeSpan.FromSeconds(10)));

        Assert.Equal((WaitEnd.Interrupted, false), (connection.LastEnd, connection.IsWaiting));
        Assert.Equal(0, _network.OpenPorts);
    }

    private sealed class HeardClock(IClock clock) : IClock
    {
        public Action? OnAsked { get; set; }

        public long NowMicros
        {
            get
            {
                var now = clock.NowMicros;
                OnAsked?.Invoke();
                return now;
            }
        }
    }

    [Fact]
    public void The_port_closes_after_exactly_ten_minutes()
    {
        Pair(DeviceId);
        Assert.Null(_connection.StartWaiting());
        IsWaiting();
        Assert.Equal(_world.NowMicros + 600_000_000, _connection.WaitsUntilUs);

        _world.NowMicros += 599_999_999;
        _connection.Tick();
        IsWaiting();
        _world.NowMicros += 1;
        _connection.Tick();

        Closed();
    }

    [Fact]
    public void Pressing_again_gives_ten_minutes_more_with_the_same_port()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(400);

        Assert.Null(_connection.StartWaiting());
        Later(TenMinutes - 1);

        IsWaiting();
        Assert.Single(_network.Opened);
        Later(1);
        Closed();
    }

    [Fact]
    public void A_paired_iPad_connects_and_then_the_time_after_a_lost_connection_applies()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);

        Connect(DeviceId);
        Assert.Equal(DeviceId, _server.Status.ConnectedKeyId);
        _connection.Tick();
        Assert.Null(_connection.WaitsUntilUs);
        Assert.True(_connection.IsOpen);

        _server.Disconnect(ByeReason.None);
        Later(599);
        Assert.True(_connection.IsOpen);
        Later(1);
        Closed();
    }

    [Fact]
    public void An_iPad_that_connects_in_the_last_moment_stays()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        // With the server's ticks: without them it would be a sleep, which ends the wait.
        Later(TenMinutes - 1);
        _world.NowMicros += 999_999;
        Connect(DeviceId);
        _world.NowMicros += 1;

        _connection.Tick();

        Assert.True(_connection.IsOpen);
        Assert.NotNull(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void An_iPad_connects_to_an_agent_that_was_started_again()
    {
        Pair(DeviceId);
        _store.Dispose();
        using var store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        using var server = new SessionServer(store, _world, _world, _world, _world);
        using var connection = new Connection(server, store, _world, _network.Parts(server), _lost.Add);

        AgentWiring.WaitFromTheStart(server, connection);
        connection.Tick();
        Assert.True(connection.IsOpen);
        var client = Client(DeviceId);
        _world.Activate(server, client);

        Assert.Equal(DeviceId, server.Status.ConnectedKeyId);
    }

    [Fact]
    public void An_unknown_key_gets_no_answer_and_nobody_is_asked()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        var stranger = Client([.. Enumerable.Repeat((byte)9, 16)]);

        _server.Receive(stranger.Init, stranger);

        Assert.Empty(stranger.Received);
        Assert.Null(_world.Question);
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        Later(1);
        IsWaiting();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_last_code_gets_no_answer_used_or_not(bool isUsed)
    {
        Pair(DeviceId);
        _connection.StartPairing();
        var secret = _server.ShowPairingCode();
        using var user = new TestClient(secret.KeyId.ToArray(), secret.Secret.ToArray());
        if (isUsed)
        {
            user.Shake(_server);
            user.Send(_server, seq => new Umbrapen.Core.Protocol.Message.DeviceName(seq, "iPad"));
            _server.AnswerPairing(_world.Question!, allow: false);
        }

        using var late = new TestClient(secret.KeyId.ToArray(), secret.Secret.ToArray());
        _server.Receive(late.Init, late);
        Assert.Equal(isUsed ? PacketKind.Refused : PacketKind.HandshakeReply, (PacketKind)late.Received[^1][0]);
        late.Received.Clear();

        Assert.Null(_connection.StartWaiting());
        _server.Receive(late.Init, late);

        Assert.Empty(late.Received);
        IsWaiting();
    }

    [Fact]
    public void A_removed_iPad_gets_no_answer_and_the_last_one_ends_the_wait()
    {
        byte[] other = [.. Enumerable.Repeat((byte)8, 16)];
        Pair(DeviceId);
        Pair(other);
        _connection.StartWaiting();

        Assert.True(_store.Remove(DeviceId));
        var removed = Client(DeviceId);
        _server.Receive(removed.Init, removed);
        Assert.Empty(removed.Received);
        Later(1);
        IsWaiting();

        Assert.True(_store.Remove(other));
        Later(1);
        Closed();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pause_ends_the_wait_and_resuming_does_not_bring_it_back(bool isShort)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);

        Pause();
        if (!isShort)
        {
            Later(1);
            Closed();
        }

        Resume();
        Later(1);

        Closed();
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void A_short_pause_leaves_only_the_two_minutes_of_the_iPad_from_before_it()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        Pause();
        Resume();
        Later(1);
        // Not back yet, and the user presses "Connect iPad" and then pauses again.
        Assert.Null(_connection.StartWaiting());

        Pause();
        Resume();
        Later(1);

        Assert.True(_connection.IsOpen);
        Assert.Null(_connection.WaitsUntilUs);
        Later(120);
        Closed();
    }

    [Fact]
    public void Connect_iPad_right_after_resuming_is_not_undone_by_the_pause()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Pause();
        Resume();

        Assert.Null(_connection.StartWaiting());
        Later(2);

        IsWaiting();
    }

    [Fact]
    public void Nothing_opens_while_paused()
    {
        Pair(DeviceId);
        Pause();
        Later(1);

        Assert.Null(_connection.StartWaiting());
        Later(1);
        Resume();
        Later(1);

        Closed();
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void A_pause_during_the_start_opens_nothing_not_even_for_a_moment()
    {
        Pair(DeviceId);
        AgentWiring.WaitFromTheStart(_server, _connection);

        // The connection hears of a pause a moment after the server.
        _server.Pause();
        _connection.Tick();
        _connection.Pause(null);
        Later(1);
        Resume();
        Later(1);

        Closed();
        Assert.Empty(_network.Opened);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("lock without a message")]
    [InlineData("short lock")]
    [InlineData("sleep")]
    [InlineData("sleep without a message")]
    public void A_lock_or_a_sleep_ends_the_wait_for_good(string what)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Later(5);

        switch (what)
        {
            case "lock":
                _server.SessionChanged();
                break;
            case "lock without a message":
                _world.IsOpen = false;
                Later(1);
                break;
            case "short lock":
                // Over before the next check looks.
                _server.SessionChanged();
                for (var turn = 0; turn < 10; turn++)
                    _server.Tick();
                Assert.False(_server.Status.IsWithheld);
                break;
            case "sleep":
                _server.Suspending();
                break;
            default:
                _world.NowMicros += 60_000 * World.Ms;
                _server.Tick();
                break;
        }

        _connection.Tick();
        Closed();
        _world.IsOpen = true;
        _server.Resumed();
        Later(5);
        Closed();
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void A_lock_leaves_the_two_minutes_after_a_lost_connection_alone()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        Later(1);
        _server.Disconnect(ByeReason.None);
        Later(10);
        _connection.StartWaiting();

        _server.SessionChanged();
        Later(1);

        Assert.Null(_connection.WaitsUntilUs);
        Assert.True(_connection.IsOpen);
        Later(110);
        Closed();
    }

    [Theory]
    [InlineData("public", nameof(ConnectionProblem.NotPrivate))]
    [InlineData("none", nameof(ConnectionProblem.NoNetwork))]
    [InlineData("several", nameof(ConnectionProblem.SeveralNetworks))]
    [InlineData("firewall", nameof(ConnectionProblem.FirewallMissing))]
    [InlineData("other rules", nameof(ConnectionProblem.FirewallOther))]
    public void It_needs_the_same_network_and_firewall_as_Add_iPad(string change, string problem)
    {
        Pair(DeviceId);
        switch (change)
        {
            case "public":
                _network.Network = new HomeNetwork.NotPrivate();
                break;
            case "none":
                _network.Network = new HomeNetwork.None();
                break;
            case "several":
                _network.Network = new HomeNetwork.Several();
                break;
            case "firewall":
                _network.Firewall = FirewallAccess.Missing;
                break;
            default:
                _network.Firewall = FirewallAccess.OtherRules;
                break;
        }

        Assert.Equal(problem, _connection.StartWaiting().ToString());
        AgentWiring.WaitFromTheStart(_server, _connection);
        Later(3);

        Assert.Equal(problem, Assert.Single(_lost).ToString());
        Assert.Equal((false, null), (_connection.IsOpen, _connection.WaitsUntilUs));
        Assert.Empty(_network.Opened);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_network_that_changes_ends_the_wait_and_says_so(bool isOtherAddress)
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        _network.Network = isOtherAddress
            ? new HomeNetwork.Found(TestNetwork.Home with { Address = IPAddress.Parse("192.168.1.21") })
            : new HomeNetwork.NotPrivate();

        Later(2);

        Assert.Equal((false, 0, null), (_connection.IsOpen, _network.OpenPorts, _connection.WaitsUntilUs));
        Assert.Equal([ConnectionProblem.NetworkChangedWhileWaiting], _lost);
    }

    [Fact]
    public void A_network_that_changes_while_the_port_opens_closes_it_again()
    {
        Pair(DeviceId);
        _network.OnListen = () => _network.Network = new HomeNetwork.NotPrivate();

        Assert.Equal(ConnectionProblem.NetworkChangedWhileWaiting, _connection.StartWaiting());

        Closed();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Add_iPad_ends_the_wait_and_works_as_always(bool isStart)
    {
        Pair(DeviceId);
        if (isStart)
            AgentWiring.WaitFromTheStart(_server, _connection);
        else
            _connection.StartWaiting();

        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());
        Assert.Null(_connection.WaitsUntilUs);
        Later(1);
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);
        Assert.Single(_network.Opened);
        _server.HidePairingCode();
        Later(1);

        Closed();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stop_closes_the_port_at_once(bool isStart)
    {
        Pair(DeviceId);
        if (isStart)
            AgentWiring.WaitFromTheStart(_server, _connection);
        else
            _connection.StartWaiting();

        _connection.StopWaiting();
        Closed();
        Later(2);

        Closed();
    }

    /// <summary>The wait was over when the iPad came, so nothing says later that the lock ended it.</summary>
    [Fact]
    public void A_lock_right_after_an_iPad_has_connected_leaves_it_alone()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);

        _server.SessionChanged();
        _connection.Tick();

        Assert.True(_connection.IsOpen);
        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.Equal((WaitEnd.None, false), (_connection.LastEnd, _connection.IsWaiting));
    }

    [Fact]
    public void Stop_leaves_an_iPad_that_has_just_connected_alone()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);

        _connection.StopWaiting();
        _connection.Tick();

        Assert.True(_connection.IsOpen);
        Assert.NotNull(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void While_an_iPad_is_connected_nothing_changes()
    {
        Pair(DeviceId);
        _connection.StartWaiting();
        Connect(DeviceId);
        _connection.Tick();

        Assert.Null(_connection.StartWaiting());

        Assert.Null(_connection.WaitsUntilUs);
        Assert.NotNull(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void Quitting_ends_the_wait()
    {
        Pair(DeviceId);
        _connection.StartWaiting();

        _connection.Dispose();
        _connection.Tick();

        Closed();
        Assert.Throws<ObjectDisposedException>(() => _connection.StartWaiting());
    }

    private void ClickRightAfterUnlocking()
    {
        Pair(DeviceId);
        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());
        Later(1);
        _server.SessionChanged();

        Assert.Null(_connection.StartWaiting());
        Assert.True(_connection.IsOpen);
        Assert.Null(_connection.WaitsUntilUs);
    }

    /// <summary>Time goes by with the app's own ticks: 10 a second for the server, one for the connection.</summary>
    private void Later(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            for (var turn = 0; turn < 10; turn++)
            {
                _world.NowMicros += 100 * World.Ms;
                _server.Tick();
            }

            _connection.Tick();
        }
    }

    private void IsWaiting()
    {
        Assert.NotNull(_connection.WaitsUntilUs);
        Assert.Equal((true, 1), (_connection.IsOpen, _network.OpenPorts));
        Assert.Empty(_lost);
    }

    private void Closed()
    {
        Assert.Equal((false, 0, null), (_connection.IsOpen, _network.OpenPorts, _connection.WaitsUntilUs));
        Assert.Empty(_lost);
    }

    private void Pair(byte[] keyId) => Assert.True(((IDeviceKeys)_store).TryAdd(keyId, new byte[32], "iPad"));

    private TestClient Client(byte[] keyId)
    {
        var client = new TestClient(keyId, new byte[32]);
        _clients.Add(client);
        return client;
    }

    private void Connect(byte[] keyId) => _world.Activate(_server, Client(keyId));

    /// <summary>In the window's order.</summary>
    private void Pause()
    {
        var connected = _server.Status.ConnectedKeyId;
        _server.Pause();
        _connection.Pause(connected);
    }

    private void Resume()
    {
        _server.Resume();
        _connection.Resume();
    }
}
