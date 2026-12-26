using System.Net;

namespace Umbrapen.Network.Tests;

public sealed class LocalSubnetTests
{
    private static LocalSubnet Subnet(string address, int prefixLength) => new(IPAddress.Parse(address), prefixLength);

    [Theory]
    [InlineData("192.168.1.10", 24, "192.168.1.200", true)]
    [InlineData("192.168.1.10", 24, "192.168.2.10", false)]
    [InlineData("192.168.1.10", 24, "192.168.0.255", false)]
    [InlineData("10.1.2.3", 20, "10.1.15.254", true)]
    [InlineData("10.1.2.3", 20, "10.1.16.0", false)]
    [InlineData("10.1.2.3", 20, "10.1.16.1", false)]
    [InlineData("192.168.1.10", 16, "192.168.200.1", true)]
    [InlineData("192.168.1.10", 16, "192.169.1.10", false)]
    [InlineData("192.168.1.9", 30, "192.168.1.10", true)]
    [InlineData("192.168.1.9", 30, "192.168.1.13", false)]
    // A link in the upper half, where a signed number would be negative.
    [InlineData("223.255.255.10", 24, "223.255.255.254", true)]
    [InlineData("192.168.1.10", 16, "2001:db8::1", false)]
    public void Says_whether_a_sender_is_local(string address, int prefixLength, string remote, bool expected) =>
        Assert.Equal(expected, Subnet(address, prefixLength).Contains(IPAddress.Parse(remote)));

    [Theory]
    [InlineData("192.168.1.10", 24, "192.168.1.0")]
    [InlineData("192.168.1.10", 24, "192.168.1.255")]
    [InlineData("192.168.1.9", 30, "192.168.1.8")]
    [InlineData("192.168.1.9", 30, "192.168.1.11")]
    [InlineData("10.1.2.3", 20, "10.1.0.0")]
    [InlineData("10.1.2.3", 20, "10.1.15.255")]
    public void The_networks_own_address_and_its_broadcast_are_no_senders(string address, int prefixLength, string remote) =>
        Assert.False(Subnet(address, prefixLength).Contains(IPAddress.Parse(remote)));

    [Theory]
    [InlineData("0.0.1.1", 16, "0.0.0.0")]
    [InlineData("0.0.1.1", 16, "0.0.0.5")]
    [InlineData("224.0.0.5", 16, "224.0.0.1")]
    [InlineData("240.0.0.5", 16, "240.0.0.1")]
    [InlineData("255.255.0.1", 16, "255.255.255.255")]
    public void Addresses_that_no_device_has_are_outside_even_in_their_own_subnet(
        string address, int prefixLength, string remote) =>
        Assert.False(Subnet(address, prefixLength).Contains(IPAddress.Parse(remote)));

    [Theory]
    [InlineData("192.168.1.10", -1)]
    [InlineData("192.168.1.10", 0)]
    [InlineData("10.0.0.1", 8)]
    [InlineData("192.168.1.10", 15)]
    [InlineData("192.168.1.10", 31)]
    [InlineData("192.168.1.10", 32)]
    [InlineData("192.168.1.10", 33)]
    public void A_mask_that_no_home_network_has_is_refused(string address, int prefixLength) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Subnet(address, prefixLength));

    [Theory]
    [InlineData("2001:db8:1::5", 64)]
    [InlineData("fe80::1%3", 64)]
    [InlineData("2001:db8:1::5", 24)]
    [InlineData("::ffff:192.168.1.10", 24)]
    [InlineData("::ffff:192.168.1.10", 120)]
    public void An_ipv6_network_is_refused(string address, int prefixLength) =>
        Assert.ThrowsAny<ArgumentException>(() => Subnet(address, prefixLength));
}
