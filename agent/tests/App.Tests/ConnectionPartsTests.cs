using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Umbrapen.Network;
using Umbrapen.Network.Tests;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>How the app joins the network, the check of the sender and the real listener.</summary>
public sealed class ConnectionPartsTests : IDisposable
{
    private static readonly IPAddress IPad = IPAddress.Parse("127.0.0.2");

    private static readonly NetworkAdapter Vpn = new(
        "vpn", Index: 9, IsLan: false, HasRouter: false, NetworkCategory.Public, Guid.NewGuid(),
        IPAddress.Parse("10.8.0.2"), 24);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_addresses_of_every_adapter_count_as_the_PCs_own()
    {
        var pc = new PcAddresses();
        var facts = TestNetwork.Facts(Vpn, TestNetwork.Home);

        Assert.Equal(new HomeNetwork.Found(TestNetwork.Home), ConnectionParts.Look(() => facts, pc));

        Assert.True(pc.Contains(Vpn.Address));
        Assert.True(pc.Contains(TestNetwork.Home.Address));

        // Every look replaces the last one's.
        facts = TestNetwork.Facts(TestNetwork.Home);
        ConnectionParts.Look(() => facts, pc);
        Assert.False(pc.Contains(Vpn.Address));
    }

    /// <summary>The two rules about the size of a subnet stand in two projects (N2).</summary>
    [Fact]
    public void The_listener_takes_every_network_that_is_chosen_and_no_other()
    {
        for (var bits = 0; bits <= 32; bits++)
        {
            var adapter = TestNetwork.Home with { PrefixLength = bits };
            var isChosen = HomeNetwork.Choose(TestNetwork.Facts(adapter)) is HomeNetwork.Found;

            var refusal = Record.Exception(() => new LocalSubnet(adapter.Address, bits));

            Assert.True(isChosen == refusal is null, $"/{bits}");
        }
    }

    [Fact]
    public async Task Add_iPad_replaces_a_port_whose_listening_socket_is_dead()
    {
        var world = new World();
        using var store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        using var server = new SessionServer(store, world, world, world, world);
        var pc = new PcAddresses();
        pc.Set([IPAddress.Loopback]);
        var check = new SenderCheck(
            IPAddress.Loopback, new LocalSubnet(IPAddress.Loopback, 16), pc, loopbackForTests: true);
        var ports = new List<OrderedPort>();
        var parts = new ConnectionParts(
            () => new HomeNetwork.Found(TestNetwork.Home),
            () => FirewallAccess.Allowed,
            (_, isWatched) => ConnectionParts.Of(PenListener.Start(
                new IPEndPoint(IPAddress.Loopback, 0), check, server, world, isWatched, open: at =>
                {
                    ports.Add(new OrderedPort(at));
                    return ports[^1];
                })),
            DrawnCode.Draw)
        {
            WaitsAtStart = false,
        };
        using var connection = new Connection(server, store, world, parts, _ => { });
        Assert.StartsWith("HTTP/1.1 404", await AskAsync(connection.StartPairing()), StringComparison.Ordinal);

        // The PC itself and a device on another network, both refused.
        await RefusedAsync(ports[0], IPAddress.Loopback);
        await RefusedAsync(ports[0], IPAddress.Parse("127.1.0.1"));
        Assert.Equal(new RefusedSenders(2, 1), connection.Refused);
        Assert.False(connection.IsBroken);

        ports[0].Die();
        // Ten tries: about a second.
        var patience = Patience();
        while (!connection.IsBroken)
            await Task.Delay(10, patience);

        Assert.StartsWith("HTTP/1.1 404", await AskAsync(connection.StartPairing()), StringComparison.Ordinal);
        // The iPad itself, once nobody has looked for a while. That isn't told as a stranger's try.
        world.NowMicros += Connection.WatchedForUs + 1;
        await RefusedAsync(ports[1], IPad);
        Assert.False(connection.IsBroken);
        Assert.Equal(new RefusedSenders(2, 1), connection.Refused);
        Assert.Equal(2, ports.Count);
        Assert.True(ports[0].IsClosed);
    }

    /// <summary>The wider rule takes away the firewall's layer and none of ours (F2, S1, N1, N3).</summary>
    [Fact]
    public async Task Behind_the_rule_of_a_Store_package_strangers_and_a_network_in_the_way_stay_out()
    {
        const string program = @"X:\Apps\Umbrapen.exe";
        FirewallRule[] rules =
        [
            new(program, IsEnabled: true, IsInbound: true, IsAllow: true, Protocol: 6, "47810", "*", Profiles: 2,
                EdgeTraversal: 0),
        ];
        var package = new OwnPackage("1Quix.Umbrapen", IsFromStore: true);
        var world = new World();
        using var store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        using var server = new SessionServer(store, world, world, world, world);
        var pc = new PcAddresses();
        var check = new SenderCheck(
            IPAddress.Loopback, new LocalSubnet(IPAddress.Loopback, 16), pc, loopbackForTests: true);
        var ports = new List<OrderedPort>();
        var facts = TestNetwork.Facts(TestNetwork.Home);
        var parts = new ConnectionParts(
            () => ConnectionParts.Look(() => facts, pc),
            () => Firewall.Check(rules, program, ConnectionParts.Port, package),
            (_, isWatched) => ConnectionParts.Of(PenListener.Start(
                new IPEndPoint(IPAddress.Loopback, 0), check, server, world, isWatched, open: at =>
                {
                    ports.Add(new OrderedPort(at));
                    return ports[^1];
                })),
            DrawnCode.Draw)
        {
            WaitsAtStart = false,
        };
        using var connection = new Connection(server, store, world, parts, _ => { });
        var inTheWay = TestNetwork.Facts(
            TestNetwork.Home, Vpn with { Address = IPAddress.Parse("192.168.1.200") });
        foreach (var (changed, problem) in new[]
        {
            (inTheWay, ConnectionProblem.OtherNetworkInTheWay),
            (TestNetwork.Facts(TestNetwork.Home with { Category = NetworkCategory.Public }), ConnectionProblem.NotPrivate),
        })
        {
            facts = TestNetwork.Facts(TestNetwork.Home);
            // The control: the iPad gets in.
            Assert.StartsWith("HTTP/1.1 404", await AskAsync(connection.StartPairing()), StringComparison.Ordinal);
            await RefusedAsync(ports[^1], IPAddress.Parse("127.1.0.1"));
            Assert.Equal(ports.Count, connection.Refused.FromOutside);

            facts = changed;
            connection.Tick();
            Assert.False(connection.IsOpen);
            Assert.True(ports[^1].IsClosed);
            Assert.Equal(new PairingStart.Refused(problem), connection.StartPairing());
        }

        Assert.Equal(2, ports.Count);
    }

    private static CancellationToken Patience() => new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;

    /// <summary>Connects from there, and waits until the listener has reset it.</summary>
    private static async Task RefusedAsync(OrderedPort port, IPAddress from)
    {
        using var tcp = new TcpClient(new IPEndPoint(from, 0));
        await tcp.ConnectAsync((IPEndPoint)port.EndPoint, Patience());
        await Assert.ThrowsAsync<IOException>(
            async () => await tcp.GetStream().ReadExactlyAsync(new byte[1], Patience()));
    }

    /// <summary>Asks at the code's address for something that isn't there, from the iPad's.</summary>
    private static async Task<string> AskAsync(PairingStart start)
    {
        var link = new Uri(Assert.IsType<PairingStart.Ready>(start).Link);
        using var tcp = new TcpClient(new IPEndPoint(IPad, 0));
        await tcp.ConnectAsync(IPAddress.Loopback, link.Port, Patience());
        await tcp.GetStream().WriteAsync(
            Encoding.ASCII.GetBytes($"GET / HTTP/1.1\r\nHost: {link.Authority}\r\nConnection: close\r\n\r\n"), Patience());
        using var reader = new StreamReader(tcp.GetStream());
        return await reader.ReadToEndAsync(Patience());
    }
}
