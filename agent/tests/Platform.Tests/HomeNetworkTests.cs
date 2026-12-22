using System.Net;

namespace Umbrapen.Platform.Tests;

public class HomeNetworkTests
{
    private static readonly NetworkAdapter Home =
        new(IsLan: true, HasRouter: true, NetworkCategory.Private, IPAddress.Parse("192.168.1.20"), 24);

    [Fact]
    public void The_private_network_with_a_router_is_chosen()
    {
        var virtualSwitch = Home with { HasRouter = false, Address = IPAddress.Parse("172.20.0.1") };
        var tunnel = Home with { IsLan = false, Address = IPAddress.Parse("10.8.0.2") };

        Assert.Equal(new HomeNetwork.Found(Home), HomeNetwork.Choose([virtualSwitch, tunnel, Home]));
    }

    [Theory]
    [InlineData(NetworkCategory.Public)]
    [InlineData(NetworkCategory.Domain)]
    [InlineData(null)]
    public void A_network_that_is_not_private_is_never_chosen(NetworkCategory? category) =>
        Assert.Equal(new HomeNetwork.NotPrivate(), HomeNetwork.Choose([Home with { Category = category }]));

    [Fact]
    public void A_public_network_beside_the_private_one_changes_nothing()
    {
        var vpn = Home with { Category = NetworkCategory.Public, Address = IPAddress.Parse("10.8.0.2") };

        Assert.Equal(new HomeNetwork.Found(Home), HomeNetwork.Choose([vpn, Home]));
    }

    [Fact]
    public void Without_a_network_there_is_nothing_to_make_private() =>
        Assert.Equal(new HomeNetwork.None(), HomeNetwork.Choose([Home with { HasRouter = false }]));

    [Fact]
    public void Among_several_private_networks_none_is_guessed()
    {
        var vpn = Home with { Address = IPAddress.Parse("10.8.0.2") };

        Assert.Equal(new HomeNetwork.Several(), HomeNetwork.Choose([Home, vpn]));
    }

    [Fact]
    public void Windows_answers_for_every_adapter_that_is_up()
    {
        var adapters = NetworkReader.Read();

        Assert.NotEmpty(adapters);
        var loopback = Assert.Single(adapters, a => a.Address.Equals(IPAddress.Loopback));
        Assert.False(loopback.IsLan);
        Assert.Null(loopback.Category);
        // Windows names a network for every adapter with a router. If this fails, the ids don't match any more.
        Assert.DoesNotContain(adapters, a => a is { IsLan: true, HasRouter: true, Category: null });
    }
}
