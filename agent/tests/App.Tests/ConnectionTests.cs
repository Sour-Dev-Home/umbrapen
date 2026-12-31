using System.Buffers.Text;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Umbrapen.Core.Protocol;
using Umbrapen.Network;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>When the port is open (ADR 0012), with the real server and store and a pretended network.</summary>
public sealed class ConnectionTests : IDisposable
{
    private const long Second = 1_000 * World.Ms;
    private static readonly byte[] DeviceId = [.. Enumerable.Repeat((byte)7, 16)];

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
        _server = new SessionServer(_store, _world, _world, _world, _world);
        _connection = new Connection(_server, _store, _world, _network.Parts(_server), _lost.Add);
    }

    public static TheoryData<Exception, string> Failures => new()
    {
        { new IOException("in use"), nameof(ConnectionProblem.PortTaken) },
        { new SocketException((int)SocketError.AccessDenied), nameof(ConnectionProblem.PortTaken) },
        { new FileNotFoundException(), nameof(ConnectionProblem.MissingFile) },
        { new DirectoryNotFoundException(), nameof(ConnectionProblem.MissingFile) },
        // A DLL of another version, and one that is damaged. The first is an IOException too.
        { new FileLoadException(), nameof(ConnectionProblem.MissingFile) },
        { new BadImageFormatException(), nameof(ConnectionProblem.MissingFile) },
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
    [InlineData(nameof(HomeNetwork.InTheWay), nameof(ConnectionProblem.OtherNetworkInTheWay))]
    [InlineData(nameof(HomeNetwork.NotHome), nameof(ConnectionProblem.NotHomeNetwork))]
    [InlineData(nameof(HomeNetwork.Unclear), nameof(ConnectionProblem.NetworkUnclear))]
    public void Without_one_private_network_nothing_listens(string network, string problem)
    {
        _network.Network = network switch
        {
            nameof(HomeNetwork.None) => new HomeNetwork.None(),
            nameof(HomeNetwork.NotPrivate) => new HomeNetwork.NotPrivate(),
            nameof(HomeNetwork.InTheWay) => new HomeNetwork.InTheWay(),
            nameof(HomeNetwork.NotHome) => new HomeNetwork.NotHome(),
            nameof(HomeNetwork.Unclear) => new HomeNetwork.Unclear(),
            _ => new HomeNetwork.Several(),
        };

        Refuses(problem);
        Assert.Empty(_network.Opened);
    }

    [Theory]
    [InlineData(FirewallAccess.Missing, nameof(ConnectionProblem.FirewallMissing))]
    [InlineData(FirewallAccess.MissingInStore, nameof(ConnectionProblem.FirewallMissingInStore))]
    [InlineData(FirewallAccess.OtherRules, nameof(ConnectionProblem.FirewallOther))]
    [InlineData(FirewallAccess.OtherRulesInStore, nameof(ConnectionProblem.FirewallOtherInStore))]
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

        Assert.Equal(new PairingStart.Refused(ConnectionProblem.NetworkUnclear), noNetwork.StartPairing());
        Assert.Equal(new PairingStart.Refused(ConnectionProblem.FirewallUnclear), noFirewall.StartPairing());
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
    public void A_device_that_is_gone_for_ten_minutes_closes_the_port()
    {
        _connection.StartPairing();
        Connect();
        Later(1, isServerTicking: true);
        _server.Disconnect(ByeReason.Finished);
        _server.HidePairingCode();

        Later(599, isServerTicking: true);
        Assert.True(_connection.IsOpen);
        Later(2, isServerTicking: true);

        Closed();
    }

    [Fact]
    public void A_device_that_was_just_paired_gets_time_to_connect()
    {
        _connection.StartPairing();
        Assert.True(((IDeviceKeys)_store).TryAdd(new byte[16], new byte[32], "iPad"));
        _server.HidePairingCode();

        // With the server's ticks, so that the longer time could apply if it were given.
        Later(119, isServerTicking: true);
        Assert.True(_connection.IsOpen);
        Later(120, isServerTicking: true);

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
        // Or its own 10 minutes would hold the port open past what this is about.
        Assert.True(_store.Remove(Enumerable.Repeat((byte)7, 16).ToArray()));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pause_without_an_iPad_closes_the_port_for_good(bool isNewCodeMade)
    {
        _connection.StartPairing();
        Connect();
        Later(1);
        _server.Disconnect(ByeReason.Finished);

        Pause();
        Resume();
        if (isNewCodeMade)
        {
            _connection.StartPairing();
            _server.HidePairingCode();
        }

        Later(1);

        Closed();
    }

    [Fact]
    public void The_iPad_that_a_pause_sent_away_can_come_back_for_two_minutes()
    {
        PauseWithDevice();
        Later(600);
        Closed();

        Resume();
        Assert.False(_connection.IsOpen);
        Later(1);
        Assert.Equal([TestNetwork.Home.Address, TestNetwork.Home.Address], _network.Opened);
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        Later(119);
        Assert.True(_connection.IsOpen);
        Later(1);
        Closed();

        // Its time is over, so another pause doesn't give it more.
        Pause();
        Resume();
        Later(1);
        Closed();
    }

    [Fact]
    public void An_iPad_that_came_back_keeps_the_port_open()
    {
        PauseWithDevice();
        Resume();
        Later(1);

        Reconnect();
        Later(1);
        _server.Disconnect(ByeReason.Finished);

        // Gone by itself this time, so the next pause sends nobody away.
        Later(100);
        Assert.True(_connection.IsOpen);
        Pause();
        Resume();
        Later(1);
        Closed();
    }

    [Fact]
    public void A_short_pause_leaves_the_iPad_that_is_already_back_alone()
    {
        _connection.StartPairing();
        Connect();
        Later(1);

        Pause();
        Resume();
        Reconnect();
        Later(1);

        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void A_second_pause_before_the_iPad_is_back_does_not_forget_it()
    {
        PauseWithDevice();
        Resume();
        Later(1);

        Pause();
        Later(1);
        Closed();
        Resume();
        Later(1);

        Assert.True(_connection.IsOpen);
    }

    [Fact]
    public void Pausing_again_before_the_port_is_open_keeps_it_closed()
    {
        PauseWithDevice();

        Resume();
        Pause();
        Later(5);

        Closed();
        Assert.Single(_network.Opened);
    }

    [Fact]
    public void An_iPad_removed_during_the_pause_opens_nothing()
    {
        PauseWithDevice();
        Assert.True(_store.Remove(DeviceId));

        Resume();
        Later(1);

        Closed();
        Assert.Single(_network.Opened);
    }

    [Theory]
    [InlineData("public", nameof(ConnectionProblem.NotPrivate))]
    [InlineData("other address", nameof(ConnectionProblem.NetworkChanged))]
    [InlineData("other network", nameof(ConnectionProblem.NetworkChanged))]
    [InlineData("firewall", nameof(ConnectionProblem.FirewallMissing))]
    public void After_a_pause_the_port_opens_only_as_it_was(string change, string problem)
    {
        PauseWithDevice();
        if (change == "firewall")
            _network.Firewall = FirewallAccess.Missing;
        else if (change == "public")
            _network.Network = new HomeNetwork.NotPrivate();
        else if (change == "other network")
            _network.Network = new HomeNetwork.Found(TestNetwork.Home with { NetworkId = Guid.NewGuid() });
        else
            _network.Network = new HomeNetwork.Found(TestNetwork.Home with { Address = IPAddress.Parse("192.168.1.21") });

        Resume();
        Later(5);

        Assert.Equal((false, 0), (_connection.IsOpen, _network.OpenPorts));
        Assert.Single(_network.Opened);
        Assert.Equal(problem, Assert.Single(_lost).ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_iPad_that_lost_its_chance_is_not_let_back_by_the_next_pause(bool isNewCodeAsked)
    {
        PauseWithDevice();
        Resume();
        if (!isNewCodeAsked)
            Later(1);
        _network.Network = new HomeNetwork.NotPrivate();
        if (isNewCodeAsked)
            Assert.IsType<PairingStart.Refused>(_connection.StartPairing());
        Later(1);
        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        var opened = _network.Opened.Count;

        Pause();
        Resume();
        Later(1);

        Assert.False(_connection.IsOpen);
        Assert.Equal(opened, _network.Opened.Count);
    }

    [Fact]
    public void Leaving_a_new_code_after_a_pause_still_lets_the_iPad_back()
    {
        PauseWithDevice();
        Resume();

        _connection.StartPairing();
        _server.HidePairingCode();

        Later(119);
        Assert.True(_connection.IsOpen);
        Later(1);
        Closed();
    }

    [Fact]
    public void Nothing_opens_after_quitting()
    {
        PauseWithDevice();
        Resume();

        _connection.Dispose();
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

    /// <summary>N5 and N6: from one look at the real rules to the closed port, with only one thing changed.</summary>
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("adapter", false)]
    [InlineData("network", false)]
    [InlineData("subnet", false)]
    [InlineData("address", false)] // With the same mask.
    [InlineData("overlap", false)]
    [InlineData("route", false)]
    [InlineData("VPN for all traffic", true)]
    [InlineData("no answer", false)]
    public void One_look_that_differs_closes_the_port(string change, bool staysOpen)
    {
        var home = TestNetwork.Home;
        var vpn = new NetworkAdapter("vpn", 9, false, false, null, null, IPAddress.Parse("10.8.0.2"), 24);
        var facts = TestNetwork.Facts(home);
        var pc = new PcAddresses();
        using var connection = new Connection(
            _server, _store, _world,
            _network.Parts(_server) with { FindNetwork = () => ConnectionParts.Look(() => facts ?? throw new NetworkInformationException(1168), pc) },
            _lost.Add);
        Assert.IsType<PairingStart.Ready>(connection.StartPairing());

        facts = change switch
        {
            "nothing" => TestNetwork.Facts(home with { }),
            "adapter" => TestNetwork.Facts(home with { Id = "another" }),
            "network" => TestNetwork.Facts(home with { NetworkId = Guid.NewGuid() }),
            "subnet" => TestNetwork.Facts(home with { PrefixLength = 25 }),
            "address" => TestNetwork.Facts(home with { Address = IPAddress.Parse("192.168.1.21") }),
            "overlap" => TestNetwork.Facts(home, vpn with { Address = IPAddress.Parse("192.168.1.200") }),
            "route" => TestNetwork.Facts(home, vpn) with { Routes = [new(7, 0, 0), new(9, 0xC0A8_0100, 24)] },
            "VPN for all traffic" => TestNetwork.Facts(home, vpn),
            _ => null!,
        };
        connection.Tick();

        Assert.Equal((staysOpen, staysOpen ? 1 : 0), (connection.IsOpen, _network.OpenPorts));
        Assert.Equal(staysOpen ? [] : [ConnectionProblem.NetworkChanged], _lost);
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
    public void A_new_code_opens_a_new_port_when_the_open_one_takes_no_connections()
    {
        _connection.StartPairing();
        _network.IsBroken = true;

        Assert.IsType<PairingStart.Ready>(_connection.StartPairing());

        Assert.Equal((2, 1), (_network.Opened.Count, _network.OpenPorts));
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);
    }

    [Fact]
    public void The_count_of_refused_senders_goes_on_from_port_to_port()
    {
        _connection.StartPairing();
        _network.RefuseFromOutside(3);
        _network.RefuseFromThePc();
        Assert.Equal(new RefusedSenders(4, 3), _connection.Refused);
        // While it closes, none counts twice.
        RefusedSenders? closing = null;
        _network.OnClose = () => closing = _connection.Refused;

        _server.HidePairingCode();
        Later(1);

        Assert.False(_connection.IsOpen);
        Assert.Equal((new RefusedSenders(4, 3), new RefusedSenders(4, 3)), (closing, _connection.Refused));
        _connection.StartPairing();
        _network.RefuseFromOutside();
        Assert.Equal(new RefusedSenders(5, 4), _connection.Refused);
        _server.HidePairingCode();
        Later(1);
        Assert.Equal((false, new RefusedSenders(5, 4)), (_connection.IsOpen, _connection.Refused));
    }

    /// <summary>The window reads it while the port closes on another thread.</summary>
    [Fact]
    public void Who_reads_the_count_while_ports_close_never_sees_a_sender_twice_or_none()
    {
        // Enough that the two threads also meet on a PC where they share a core with others.
        const int Ports = 1_000_000;
        var isOver = false;
        // Senders that are about to be refused, and those that have been. Apart only while one comes in, so that at a
        // close a count of one too many shows as well as one too few.
        long coming = 0;
        long before = 0;
        string? wrong = null;
        using var isReading = new ManualResetEventSlim();
        var reader = new Thread(() =>
        {
            while (!Volatile.Read(ref isOver) && wrong is null)
            {
                var least = Volatile.Read(ref before);
                var count = _connection.Refused.All;
                var most = Volatile.Read(ref coming);
                if (count < least || count > most)
                    wrong = $"{count}, and not {least} to {most}";
                isReading.Set();
            }
        });
        // No picture of a code: drawing one for each port took nearly all of this test's time, and none is looked at.
        var noPicture = new DrawingImage();
        noPicture.Freeze();
        _network.OnDraw = (_, _) => noPicture;
        _connection.StartPairing();
        reader.Start();
        // The ports close quickly: on a busy PC they could all be over before the reader has had a turn.
        isReading.Wait(TestContext.Current.CancellationToken);

        for (var i = 1; i <= Ports && reader.IsAlive; i++)
        {
            Volatile.Write(ref coming, i);
            _network.RefuseFromThePc();
            Volatile.Write(ref before, i);
            _server.HidePairingCode();
            _connection.Tick();
            _connection.StartPairing();
        }

        Volatile.Write(ref isOver, true);
        reader.Join();
        Assert.Null(wrong);
        Assert.Equal(Ports, _connection.Refused.All);
    }

    [Fact]
    public void An_iPad_that_draws_keeps_a_port_that_takes_no_connections()
    {
        _connection.StartPairing();
        Connect();
        _network.IsBroken = true;

        Later(300);

        Assert.Single(_network.Opened);
        Assert.Equal((true, 1), (_connection.IsOpen, _network.OpenPorts));
        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.Empty(_lost);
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
    public void Without_a_look_for_over_5_seconds_the_port_takes_nobody_new()
    {
        // From the first moment, and between two looks.
        _network.OnListen = () => Assert.True(_network.IsWatched());
        _connection.StartPairing();
        Later(3);
        Assert.True(_network.IsWatched());

        _world.NowMicros += 5 * Second;
        Assert.True(_network.IsWatched());
        _world.NowMicros++;
        Assert.False(_network.IsWatched());

        _connection.Tick();

        Assert.True(_network.IsWatched());
        Assert.True(_connection.IsOpen);
    }

    /// <summary>
    /// The connection is from before, so the accept no longer decides. A look that Windows holds up is one that is
    /// missing here.
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void No_session_begins_later_than_5_seconds_after_the_last_look(int pastTheLimitUs, bool isLetIn)
    {
        Assert.True(((IDeviceKeys)_store).TryAdd(DeviceId, new byte[32], "iPad"));
        _connection.StartWaiting();
        Later(3, isServerTicking: true);
        // The server's ticks go on while a look hangs.
        for (var turn = 0; turn < 49; turn++)
        {
            _world.NowMicros += Second / 10;
            _server.Tick();
        }

        using var iPad = new TestClient(DeviceId, new byte[32]) { IsWatched = _network.IsWatched };
        iPad.Shake(_server);

        _world.NowMicros += (Second / 10) + pastTheLimitUs;
        iPad.Send(_server, Hello);
        Assert.Equal(isLetIn, _server.Status.ConnectedKeyId is not null);

        // The first look that ends lets the same iPad in, by the Hello that it sends every 250 ms.
        _world.NowMicros += Second / 4;
        _connection.Tick();
        iPad.Send(_server, Hello);
        Assert.NotNull(_server.Status.ConnectedKeyId);
        Assert.Equal(1, _server.Status.Sessions);
    }

    private static Message.Hello Hello(uint seq) => new(seq, 0, 0, ClientKind.Native, 0, 100, 100);

    [Fact]
    public void A_look_that_waits_for_Windows_lets_nobody_new_in_and_nobody_waits_for_it()
    {
        _connection.StartPairing();
        Later(1);
        using var isAsking = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();
        _network.OnFind = () =>
        {
            isAsking.Set();
            Assert.True(answer.Wait(TimeSpan.FromMinutes(1), CancellationToken.None));
        };
        var look = new Thread(_connection.Tick) { IsBackground = true };
        look.Start();
        Assert.True(isAsking.Wait(TimeSpan.FromMinutes(1), CancellationToken.None));

        _world.NowMicros += 6 * Second;
        Assert.False(_network.IsWatched());

        _network.OnFind = null;
        answer.Set();
        Assert.True(look.Join(TimeSpan.FromMinutes(1)));
        // What it found is from before Windows' answer: only the next look knows what happened since.
        Assert.False(_network.IsWatched());
        _connection.Tick();
        Assert.True(_network.IsWatched());
    }

    [Fact]
    public void A_look_that_failed_does_not_count()
    {
        _connection.StartPairing();
        _world.NowMicros += 6 * Second;
        _network.OnFind = () => throw new InvalidOperationException("Nobody expects this");

        Assert.Throws<InvalidOperationException>(_connection.Tick);

        Assert.False(_network.IsWatched());
        Assert.False(_connection.IsOpen);
    }

    [Fact]
    public void The_codes_secret_is_erased_as_soon_as_it_is_drawn()
    {
        QrSecret? lent = null;
        _network.OnDraw = (port, secret) =>
        {
            lent = secret;
            Assert.Contains(secret.Secret, part => part != 0);
            return DrawnCode.Draw(port, secret);
        };

        var ready = Assert.IsType<PairingStart.Ready>(_connection.StartPairing());

        Assert.All(lent!.Secret, part => Assert.Equal(0, part));
        // The server has its own, so the drawn code still works.
        Scan(ready.Link);
        Assert.Equal("Ready", ready.ToString());
    }

    [Fact]
    public void A_code_that_could_not_be_drawn_is_erased_and_pairs_nobody()
    {
        var link = "";
        QrSecret? lent = null;
        _network.OnDraw = (port, secret) =>
        {
            lent = secret;
            link = new PairingStart.Ready(DrawnCode.Draw(port, secret)).Link;
            throw new InvalidOperationException("No picture today");
        };

        Assert.Throws<InvalidOperationException>(() => _connection.StartPairing());

        Assert.All(lent!.Secret, part => Assert.Equal(0, part));
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        Assert.Throws<InvalidOperationException>(() => Scan(link));
        _connection.Tick();
        Closed();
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
    /// <param name="isServerTicking">
    /// With the server's ticks too, 10 a second. Without them the client, which sends nothing, is never timed out,
    /// and the PC counts as stalled.
    /// </param>
    private void Later(int seconds, bool isServerTicking = false)
    {
        for (var i = 0; i < seconds; i++)
        {
            for (var turn = 0; turn < 10; turn++)
            {
                _world.NowMicros += Second / 10;
                if (isServerTicking)
                    _server.Tick();
            }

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

    /// <summary>An iPad that read this. Without an answer it throws.</summary>
    private void Scan(string link)
    {
        var content = Base64Url.DecodeFromChars(link.AsSpan(link.IndexOf('#') + 1));
        using var client = new TestClient(content[1..17], content[17..]);
        _server.Receive(client.Init, client);
        if (client.Received.Count == 0)
            throw new InvalidOperationException("No answer");
        client.Finish(client.Received[^1]);
    }

    private void Connect()
    {
        Assert.True(((IDeviceKeys)_store).TryAdd(DeviceId, new byte[32], "iPad"));
        Reconnect();
    }

    /// <summary>With the key it already has.</summary>
    private void Reconnect()
    {
        _client?.Dispose();
        _client = new TestClient(DeviceId, new byte[32]);
        _world.Activate(_server, _client);
    }

    private void PauseWithDevice()
    {
        _connection.StartPairing();
        Connect();
        Later(1);
        Pause();
        Later(1);
        Closed();
    }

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
