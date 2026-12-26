using System.Globalization;
using System.Net;

namespace Umbrapen.Platform.Tests;

/// <summary>The rules N1 to N4 and N6 of <c>docs/own-network-check.md</c>, on made-up PCs.</summary>
public class HomeNetworkTests
{
    private const int LoopbackIndex = 1;
    private const int HomeIndex = 7;
    private const int OtherIndex = 9;
    private const int DownIndex = 12;

    private static readonly NetworkAdapter Loopback = new(
        "loopback", LoopbackIndex, IsLan: false, HasRouter: false, Category: null, NetworkId: null,
        IPAddress.Loopback, 8);

    private static readonly NetworkAdapter Home = new(
        "home", HomeIndex, IsLan: true, HasRouter: true, NetworkCategory.Private,
        new Guid("11111111-1111-1111-1111-111111111111"), IPAddress.Parse("192.168.1.20"), 24);

    /// <summary>A VPN's or a virtual machine's adapter, somewhere else.</summary>
    private static readonly NetworkAdapter Other = new(
        "other", OtherIndex, IsLan: false, HasRouter: false, Category: null, NetworkId: null,
        IPAddress.Parse("10.8.0.2"), 24);

    [Fact]
    public void The_private_network_with_a_router_is_chosen()
    {
        var virtualSwitch = Other with { IsLan = true, Index = 11, Address = IPAddress.Parse("172.20.0.1") };

        Assert.Equal(new HomeNetwork.Found(Home), Choose([virtualSwitch, Other, Home]));
    }

    [Theory]
    [InlineData(NetworkCategory.Public)]
    [InlineData(NetworkCategory.Domain)]
    [InlineData(null)]
    public void A_network_that_is_not_private_is_never_chosen(NetworkCategory? category) =>
        Assert.Equal(new HomeNetwork.NotPrivate(), Choose([Home with { Category = category }]));

    [Fact]
    public void A_public_network_beside_the_private_one_changes_nothing()
    {
        var vpn = Other with { IsLan = true, HasRouter = true, Category = NetworkCategory.Public };

        Assert.Equal(new HomeNetwork.Found(Home), Choose([vpn, Home]));
    }

    [Fact]
    public void Without_a_network_there_is_nothing_to_make_private() =>
        Assert.Equal(new HomeNetwork.None(), Choose([Home with { HasRouter = false }]));

    [Theory]
    [InlineData("10.8.0.2")]
    [InlineData("192.168.1.21")] // Cable and Wi-Fi at home (N7): the text for several networks, not for one in the way.
    [InlineData("100.64.0.2")]
    public void Among_several_private_networks_none_is_guessed(string address)
    {
        var second = Home with { Id = "second", Index = OtherIndex, Address = IPAddress.Parse(address) };

        Assert.Equal(new HomeNetwork.Several(), Choose([Home, second]));
    }

    [Theory]
    [InlineData("9.255.255.255", false)]
    [InlineData("10.0.0.1", true)]
    [InlineData("10.255.255.254", true)]
    [InlineData("11.0.0.1", false)]
    [InlineData("172.15.255.254", false)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.254", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.167.255.254", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("192.168.255.254", true)]
    [InlineData("192.169.0.1", false)]
    [InlineData("100.64.0.1", false)] // Tailscale (docs/raw-sources/tailscale-address-range.md).
    [InlineData("169.254.1.1", false)] // No router gave an address.
    [InlineData("127.0.0.1", false)]
    [InlineData("203.0.113.5", false)] // The internet (RFC 5737).
    public void Only_a_home_address_is_listened_on(string address, bool isHome)
    {
        var one = Home with { Address = IPAddress.Parse(address) };

        Assert.Equal(isHome ? new HomeNetwork.Found(one) : new HomeNetwork.NotHome(), Choose([one]));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(8, false)]
    [InlineData(15, false)]
    [InlineData(16, true)]
    [InlineData(24, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    [InlineData(32, false)]
    [InlineData(255, false)] // What Windows gives for an unknown one.
    public void Only_a_subnet_as_large_as_a_home_network_will_do(int prefixLength, bool isHome)
    {
        var one = Home with { PrefixLength = prefixLength };

        Assert.Equal(isHome ? new HomeNetwork.Found(one) : new HomeNetwork.NotHome(), Choose([one]));
    }

    [Theory]
    [InlineData("10.8.0.2", 24, false)] // A VPN with addresses of its own.
    [InlineData("172.20.0.1", 20, false)] // A virtual machine network beside it.
    [InlineData("192.168.2.1", 24, false)]
    [InlineData("192.168.0.255", 24, false)]
    [InlineData("192.168.1.77", 24, true)] // A VPN with the same range.
    [InlineData("192.168.1.1", 28, true)] // A virtual machine network inside.
    [InlineData("192.168.200.1", 16, true)] // One around it.
    [InlineData("192.168.1.255", 32, true)]
    [InlineData("10.8.0.2", 32, false)] // Point to point.
    [InlineData("192.168.1.90", 32, true)] // Point to point, with an address of the home network.
    [InlineData("10.8.0.2", 0, true)] // It says that everything is on its link.
    [InlineData("10.8.0.2", 255, true)] // Windows doesn't know.
    public void Another_adapter_with_the_same_addresses_keeps_the_port_closed(
        string address, int prefixLength, bool isInTheWay)
    {
        var other = Other with { Address = IPAddress.Parse(address), PrefixLength = prefixLength };

        // Its routes are left out, so that only the address can tell.
        Expect(isInTheWay, new NetworkFacts([Loopback, other, Home], Down(), UsualRoutes(Loopback, Home)));
    }

    /// <summary>It can't be told whose the routes are then, and two adapters are two whatever their numbers say.</summary>
    [Fact]
    public void Two_adapters_with_the_same_index_keep_the_port_closed()
    {
        var beside = Other with { Index = HomeIndex };
        var overlapping = beside with { Address = IPAddress.Parse("192.168.1.77") };

        Assert.Equal(new HomeNetwork.InTheWay(), Choose([Home, overlapping]));
        Assert.Equal(new HomeNetwork.Unclear(), Choose([Home, beside]));
    }

    [Theory]
    [InlineData("0.0.0.0/0", false)] // A VPN that takes all traffic, in the two usual ways.
    [InlineData("0.0.0.0/1 128.0.0.0/1", false)]
    [InlineData("192.168.0.0/16", false)] // Shorter than the home network: Windows prefers the home adapter.
    [InlineData("192.168.0.0/23", false)]
    [InlineData("192.168.2.0/24", false)]
    [InlineData("192.168.1.0/24", true)] // Two routes of equal length.
    [InlineData("192.168.1.0/25", true)]
    [InlineData("192.168.1.128/25", true)]
    [InlineData("192.168.1.0/32", true)]
    [InlineData("192.168.1.44/32", true)]
    [InlineData("192.168.1.255/32", true)]
    [InlineData("0.0.0.0/0 10.0.0.0/8 192.168.1.44/32", true)] // One among others.
    [InlineData("224.0.0.0/4 255.255.255.255/32", false)] // What every adapter has.
    public void Another_adapters_route_into_the_home_network_keeps_the_port_closed(string routes, bool isInTheWay)
    {
        var added = routes.Split(' ').Select(route => Route(OtherIndex, route)).ToList();
        var usual = UsualRoutes(Loopback, Other, Home);

        Expect(isInTheWay, new NetworkFacts([Loopback, Other, Home], Down(), [.. added, .. usual]));
        Expect(isInTheWay, new NetworkFacts([Loopback, Other, Home], Down(), [.. usual, .. added]));
        // An adapter that came up between Windows' two answers, or one without an IPv4 address.
        Expect(isInTheWay, new NetworkFacts([Loopback, Home], Down(), [.. usual, .. added]));
        // Nothing arrives through one that is down, but Windows may still list its routes.
        Expect(false, new NetworkFacts([Loopback, Home], Down(OtherIndex), [.. usual, .. added]));
        // The home adapter's own may be anything.
        Expect(false, new NetworkFacts(
            [Loopback, Home], Down(), [.. UsualRoutes(Loopback, Home), .. added.Select(r => r with { AdapterIndex = HomeIndex })]));
    }

    [Fact]
    public void Routes_that_do_not_know_the_adapter_are_no_answer()
    {
        // An empty list, or one whose numbers don't fit the adapters: nobody could tell whose routes are in the way.
        Assert.Equal(new HomeNetwork.Unclear(), HomeNetwork.Choose(new([Loopback, Home], Down(), [])));
        Assert.Equal(
            new HomeNetwork.Unclear(), HomeNetwork.Choose(new([Loopback, Home], Down(), UsualRoutes(Loopback))));
    }

    /// <summary>Whoever's route it is, and wherever it stands: such a list can't be trusted (N6).</summary>
    [Theory]
    [InlineData(HomeIndex, 33)]
    [InlineData(HomeIndex, 255)]
    [InlineData(HomeIndex, -1)]
    [InlineData(OtherIndex, 33)]
    [InlineData(OtherIndex, 255)]
    [InlineData(DownIndex, 255)]
    [InlineData(99, 255)]
    public void An_impossible_length_in_the_routes_is_no_answer(int index, int length)
    {
        var usual = UsualRoutes(Loopback, Other, Home);
        var impossible = new NetworkRoute(index, 0x0B00_0000, length);
        var inTheWay = Route(OtherIndex, "192.168.1.0/24");
        foreach (var routes in new List<NetworkRoute>[]
        {
            [impossible, .. usual], [.. usual, impossible], [impossible, inTheWay, .. usual], [inTheWay, .. usual, impossible],
        })
        {
            Assert.Equal(
                new HomeNetwork.Unclear(),
                HomeNetwork.Choose(new([Loopback, Other, Home], Down(DownIndex), routes)));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void A_network_without_one_id_is_no_answer(string? id) =>
        Assert.Equal(
            new HomeNetwork.Unclear(), Choose([Home with { NetworkId = id is null ? null : Guid.Parse(id) }]));

    [Fact]
    public void Thousands_of_routes_change_nothing_and_cost_no_memory()
    {
        // What a VPN sets that leaves some networks out.
        var many = Enumerable.Range(0, 20_000).Select(i => new NetworkRoute(OtherIndex, 0x0B00_0000u + ((uint)i << 8), 24));
        var facts = new NetworkFacts(
            [Loopback, Other, Home], Down(), [.. many, .. UsualRoutes(Loopback, Other, Home)]);
        Expect(false, facts);

        var before = GC.GetAllocatedBytesForCurrentThread();
        HomeNetwork.Choose(facts);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4_000);

        Expect(true, facts with { Routes = [.. facts.Routes, Route(OtherIndex, "192.168.1.64/26")] });
    }

    [Fact]
    public void An_adapter_on_two_networks_is_private_only_when_both_are_and_has_no_id()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var home = new WindowsNetwork(NetworkCategory.Private, a);

        Assert.Equal(home, home.With(home));
        Assert.Equal(new(NetworkCategory.Private, null), home.With(new(NetworkCategory.Private, b)));
        Assert.Equal(new(NetworkCategory.Public, null), home.With(new(NetworkCategory.Public, b)));
        Assert.Equal(new(NetworkCategory.Public, null), new WindowsNetwork(NetworkCategory.Public, b).With(home));
        Assert.Null(home.With(new(NetworkCategory.Private, b)).With(home).Id);
    }

    private static void Expect(bool isInTheWay, NetworkFacts facts) =>
        Assert.Equal(isInTheWay ? new HomeNetwork.InTheWay() : new HomeNetwork.Found(Home), HomeNetwork.Choose(facts));

    private static HomeNetwork Choose(NetworkAdapter[] adapters) =>
        HomeNetwork.Choose(new([Loopback, .. adapters], Down(), UsualRoutes([Loopback, .. adapters])));

    private static HashSet<int> Down(params int[] indexes) => [.. indexes];

    /// <summary>
    /// What Windows sets by itself for each address: its subnet, the address, the subnet's last address, multicast and
    /// broadcast; and the default route to a router.
    /// </summary>
    private static List<NetworkRoute> UsualRoutes(params NetworkAdapter[] adapters)
    {
        var routes = new List<NetworkRoute>();
        foreach (var one in adapters)
        {
            var range = Ipv4Range.Of(one);
            routes.Add(new(one.Index, range.First, one.PrefixLength));
            routes.Add(new(one.Index, Ipv4Range.Number(one.Address), 32));
            routes.Add(new(one.Index, range.Last, 32));
            routes.Add(Route(one.Index, "224.0.0.0/4"));
            routes.Add(Route(one.Index, "255.255.255.255/32"));
            if (one.HasRouter)
                routes.Add(Route(one.Index, "0.0.0.0/0"));
        }

        return routes;
    }

    private static NetworkRoute Route(int index, string text)
    {
        var parts = text.Split('/');
        return new(
            index, Ipv4Range.Number(IPAddress.Parse(parts[0])), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }
}
