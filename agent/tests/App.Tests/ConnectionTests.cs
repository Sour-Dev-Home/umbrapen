using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>When the port is open (ADR 0012), with the real server and store and a pretended network.</summary>
public sealed class ConnectionTests : IDisposable
{
    private const long Second = 1_000 * World.Ms;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly World _world = new();
    private readonly TestNetwork _network = new();
    private readonly List<ConnectionProblem> _lost = [];
    private readonly DeviceStore _store;
    private readonly SessionServer _server;
    private readonly Connection _connection;
    private TestClient? _client;

    public ConnectionTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        _server = new SessionServer(_store, _world, _world, _world);
        _connection = new Connection(_server, _store, _world, _network.Parts(_server), _lost.Add);
    }

    public static TheoryData<Exception, string> Failures => new()
    {
        { new IOException("in use"), nameof(ConnectionProblem.PortTaken) },
        { new SocketException((int)SocketError.AccessDenied), nameof(ConnectionProblem.PortTaken) },
        { new FileNotFoundException(), nameof(ConnectionProblem.NoPage) },
        { new DirectoryNotFoundException(), nameof(ConnectionProblem.NoPage) },
        { new ArgumentOutOfRangeException(), nameof(ConnectionProblem.NoNetwork) },
    };

    public void Dispose()
    {
        _server.Dispose();
        _connection.Dispose();
        _store.Dispose();
        _client?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Nothing_listens_until_a_device_is_added()
    {
        Later(1);
        Assert.Empty(_network.Opened);

        var ready = Assert.IsType<PairingStart.Ready>(_connection.StartPairing());

        Assert.StartsWith("http://192.168.1.20:47810/#", ready.Link, StringComparison.Ordinal);
        Assert.Equal([TestNetwork.Home.Address], _network.Opened);
        Later(1);
        Assert.True(_connection.IsOpen);
    }

    [Theory]
    [InlineData(nameof(HomeNetwork.None), nameof(ConnectionProblem.NoNetwork))]
    [InlineData(nameof(HomeNetwork.NotPrivate), nameof(ConnectionProblem.NotPrivate))]
    [InlineData(nameof(HomeNetwork.Several), nameof(ConnectionProblem.SeveralNetworks))]
    public void Without_one_private_network_nothing_listens(string network, string problem)
    {
        _network.Network = network switch
        {
            nameof(HomeNetwork.None) => new HomeNetwork.None(),
            nameof(HomeNetwork.NotPrivate) => new HomeNetwork.NotPrivate(),
            _ => new HomeNetwork.Several(),
        };

        Refuses(problem);
        Assert.Empty(_network.Opened);
    }

    [Theory]
    [InlineData(FirewallAccess.Missing, nameof(ConnectionProblem.FirewallMissing))]
    [InlineData(FirewallAccess.OtherRules, nameof(ConnectionProblem.FirewallOther))]
    public void Without_exactly_the_firewall_rule_nothing_listens(FirewallAccess access, string problem)
    {
        _network.Firewall = access;

        Refuses(problem);
        Assert.Empty(_network.Opened);
    }

    [Theory]
    [MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public void A_listener_that_cannot_start_is_explained(Exception failure, string problem)
    {
        _network.OnListen = () => throw failure;

        Refuses(problem);
    }

    [Theory]
    [InlineData(unchecked((int)0x800706D9))] // The service doesn't run.
    [InlineData(unchecked((int)0x80070005))] // Access denied.
    public void Windows_not_answering_counts_as_a_no(int result)
    {
        var failure = Marshal.GetExceptionForHR(result)!;
        var parts = _network.Parts(_server);
        using var noNetwork = new Connection(
            _server, _store, _world, parts with { FindNetwork = () => throw failure }, _lost.Add);
        using var noFirewall = new Connection(
            _server, _store, _world, parts with { AskFirewall = () => throw failure }, _lost.Add);

        Assert.Equal(new PairingStart.Refused(ConnectionProblem.NoNetwork), noNetwork.StartPairing());
        Assert.Equal(new PairingStart.Refused(ConnectionProblem.FirewallMissing), noFirewall.StartPairing());
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void A_network_that_changes_during_the_start_closes_the_port_again()
    {
        _network.OnListen = () => _network.Network = new HomeNetwork.NotPrivate();

        Refuses(nameof(ConnectionProblem.NetworkChanged));
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void Leaving_the_code_closes_the_port()
    {
        _connection.StartPairing();

        _server.HidePairingCode();
        Later(1);

        Closed();
    }

    [Fact]
    public void An_expired_code_closes_the_port()
    {
        _connection.StartPairing();

        Later(119);
        Assert.True(_connection.IsOpen);
        Later(2);

        Closed();
    }

    [Fact]
    public void Pausing_closes_the_port_even_with_a_device()
    {
        _connection.StartPairing();
        Connect();
        Later(1);

        _server.Pause();
        Later(1);

        Closed();
    }

    [Fact]
    public void A_device_that_is_gone_for_two_minutes_closes_the_port()
    {
        _connection.StartPairing();
        Connect();
        Later(1);
        _server.Disconnect(ByeReason.Finished);
        _server.HidePairingCode();

        Later(119);
        Assert.True(_connection.IsOpen);
        Later(2);

        Closed();
    }

    [Fact]
    public void A_device_that_was_just_paired_gets_time_to_connect()
    {
        _connection.StartPairing();
        Assert.True(((IDeviceKeys)_store).TryAdd(new byte[16], new byte[32], "iPad"));
        _server.HidePairingCode();

        Later(119);
        Assert.True(_connection.IsOpen);
        Later(120);

        Closed();
    }

    [Fact]
    public void A_device_that_pairs_again_gets_the_full_time()
    {
        _connection.StartPairing();
        Connect();
        Later(1);
        _server.Disconnect(ByeReason.Finished);
        Later(100);
        _connection.StartPairing();
        Later(90);
        Assert.True(((IDeviceKeys)_store).TryAdd(new byte[16], new byte[32], "iPad"));
        _server.HidePairingCode();

        Later(119);
        Assert.True(_connection.IsOpen);
        Later(2);

        Closed();
    }

    [Fact]
    public void Nothing_waits_for_a_removed_device()
    {
        _connection.StartPairing();
        Connect();
        Later(1);
        _server.HidePairingCode();

        Assert.True(_store.Remove(Enumerable.Repeat((byte)7, 16).ToArray()));
        _server.Disconnect(ByeReason.DeviceRemoved);
        Later(1);

        Closed();
    }

    [Fact]
    public void A_pause_between_two_checks_still_closes_the_port()
    {
        _connection.StartPairing();
        Connect();
        Later(1);

        _server.Pause();
        _connection.CloseSoon();
        _server.Resume();
        Later(1);

        Closed();
        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());
        Later(1);
        Assert.True(_connection.IsOpen);
    }

    [Fact]
    public void A_new_code_right_after_a_pause_does_not_bring_the_old_device_back()
    {
        _connection.StartPairing();
        Connect();
        Later(1);
        _server.Pause();
        _connection.CloseSoon();
        _server.Resume();

        _connection.StartPairing();
        _server.HidePairingCode();
        Later(1);

        Closed();
    }

    [Fact]
    public void An_unexpected_error_closes_the_port_and_is_passed_on()
    {
        var fails = false;
        var parts = _network.Parts(_server);
        using var connection = new Connection(
            _server, _store, _world,
            parts with { FindNetwork = () => fails ? throw new InvalidCastException() : _network.Network }, _lost.Add);
        connection.StartPairing();
        fails = true;

        Assert.Throws<InvalidCastException>(connection.Tick);

        Assert.Equal((false, 0), (connection.IsOpen, _network.OpenPorts));
        Assert.Equal([ConnectionProblem.NetworkChanged], _lost);
    }

    [Fact]
    public void The_secret_link_is_not_printed()
    {
        var ready = Assert.IsType<PairingStart.Ready>(_connection.StartPairing());

        Assert.DoesNotContain("http", ready.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_network_that_changes_closes_the_port_and_says_so(bool isOtherAddress)
    {
        _connection.StartPairing();
        _network.Network = isOtherAddress
            ? new HomeNetwork.Found(TestNetwork.Home with { Address = IPAddress.Parse("192.168.1.21") })
            : new HomeNetwork.NotPrivate();

        _connection.Tick();

        Assert.Equal((false, 0), (_connection.IsOpen, _network.OpenPorts));
        Assert.Equal([ConnectionProblem.NetworkChanged], _lost);
        _connection.Tick();
        Assert.Single(_lost);
    }

    [Fact]
    public void A_second_code_uses_the_open_port()
    {
        var first = _connection.StartPairing();
        var second = _connection.StartPairing();

        Assert.NotEqual(first, second);
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void A_second_code_after_a_change_of_address_uses_the_new_one()
    {
        _connection.StartPairing();
        var other = TestNetwork.Home with { Address = IPAddress.Parse("192.168.1.21") };
        _network.Network = new HomeNetwork.Found(other);

        var ready = Assert.IsType<PairingStart.Ready>(_connection.StartPairing());

        Assert.StartsWith("http://192.168.1.21:47810/#", ready.Link, StringComparison.Ordinal);
        Assert.Equal(1, _network.OpenPorts);
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);
    }

    [Fact]
    public void Quitting_closes_the_port_for_good()
    {
        _connection.StartPairing();

        _connection.Dispose();

        Closed();
        Assert.Throws<ObjectDisposedException>(() => _connection.StartPairing());
    }

    /// <summary>Time goes by with a check every second, as in the app.</summary>
    private void Later(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _world.NowMicros += Second;
            _connection.Tick();
        }
    }

    private void Refuses(string problem)
    {
        var refused = Assert.IsType<PairingStart.Refused>(_connection.StartPairing());
        Assert.Equal(problem, refused.Why.ToString());
        Assert.Equal((false, 0), (_connection.IsOpen, _network.OpenPorts));
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
    }

    private void Closed()
    {
        Assert.Equal((false, 0), (_connection.IsOpen, _network.OpenPorts));
        Assert.Empty(_lost);
    }

    private void Connect()
    {
        byte[] keyId = [.. Enumerable.Repeat((byte)7, 16)];
        Assert.True(((IDeviceKeys)_store).TryAdd(keyId, new byte[32], "iPad"));
        _client = new TestClient(keyId, new byte[32]);
        _world.Activate(_server, _client);
    }
}
