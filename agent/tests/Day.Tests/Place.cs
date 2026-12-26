using System.Net;
using System.Runtime.InteropServices;
using Umbrapen.App.Tests;
using Umbrapen.Platform;

namespace Umbrapen.Day.Tests;

/// <summary>What Windows says about the network, with our own answer to whether the port may be open there.</summary>
/// <param name="Name">For the list of steps.</param>
/// <param name="Listens">The adapter to listen on, or null where the port must stay closed.</param>
/// <param name="Read">What Windows says, or what it throws.</param>
internal sealed record Place(string Name, NetworkAdapter? Listens, Func<NetworkFacts> Read)
{
    private static readonly NetworkAdapter Vpn = new(
        "vpn", Index: 9, IsLan: false, HasRouter: false, Category: null, NetworkId: null,
        IPAddress.Parse("100.90.1.2"), 32);

    public static readonly Place Home = At("at home", TestNetwork.Home);

    /// <summary>The port may be open there, but it is another place each time (N5).</summary>
    public static readonly Place[] Others =
    [
        At("at home with a new address", TestNetwork.Home with { Address = IPAddress.Parse("192.168.1.77") }),
        At("in another home", TestNetwork.Home with
        {
            Address = IPAddress.Parse("10.0.0.5"), NetworkId = new Guid("22222222-2222-2222-2222-222222222222"),
        }),
        At("in another network with the same address", TestNetwork.Home with
        {
            NetworkId = new Guid("33333333-3333-3333-3333-333333333333"),
        }),
        At("at home with another mask", TestNetwork.Home with { PrefixLength = 25 }),
    ];

    /// <summary>All its traffic goes through a VPN, which changes nothing at home (N3).</summary>
    public static readonly Place HomeWithVpn = new("at home with a VPN", TestNetwork.Home, () => Facts(
        [TestNetwork.Home, Vpn], new NetworkRoute(Vpn.Index, 0, 0), new NetworkRoute(Vpn.Index, 0x8000_0000, 1)));

    /// <summary>The port must stay closed there (N1 to N4 and N6).</summary>
    public static readonly Place[] Closed =
    [
        Shut("without a network"),
        Shut("on a public network", TestNetwork.Home with { Category = NetworkCategory.Public }),
        Shut("on a company's network", TestNetwork.Home with { Category = NetworkCategory.Domain }),
        Shut("on two private networks", TestNetwork.Home, TestNetwork.Home with
        {
            Id = "cable", Index = 8, Address = IPAddress.Parse("10.1.1.5"),
        }),
        Shut("beside an adapter with the same addresses", TestNetwork.Home, Vpn with
        {
            Address = IPAddress.Parse("192.168.1.200"), PrefixLength = 28,
        }),
        new("beside a VPN with a route into the home", null, () => Facts(
            [TestNetwork.Home, Vpn], new NetworkRoute(Vpn.Index, 0xC0A8_0100, 24))),
        Shut("with an address that is no home's", TestNetwork.Home with { Address = IPAddress.Parse("100.64.3.4") }),
        Shut("in a network that is too large", TestNetwork.Home with
        {
            Address = IPAddress.Parse("10.0.0.5"), PrefixLength = 8,
        }),
        Shut("in a network without an id", TestNetwork.Home with { NetworkId = null }),
        new("where Windows lists no route", null, () => new NetworkFacts([TestNetwork.Home], new HashSet<int>(), [])),
        new("where Windows doesn't answer", null, () => throw Marshal.GetExceptionForHR(unchecked((int)0x800706BA))!),
        new("where Windows denies access", null, () => throw new UnauthorizedAccessException()),
    ];

    private static Place At(string name, NetworkAdapter adapter) => new(name, adapter, () => Facts([adapter]));

    private static Place Shut(string name, params NetworkAdapter[] adapters) => new(name, null, () => Facts(adapters));

    private static NetworkFacts Facts(NetworkAdapter[] adapters, params NetworkRoute[] more)
    {
        var usual = TestNetwork.Facts(adapters);
        return usual with { Routes = [.. usual.Routes, .. more] };
    }
}
