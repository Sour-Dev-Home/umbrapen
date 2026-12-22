using System.Net;

namespace Umbrapen.Network.Tests;

public sealed class LocalSubnetTests
{
    private static LocalSubnet Subnet(string address, int prefixLength) =>
        new([(IPAddress.Parse(address), prefixLength)]);

    [Theory]
    [InlineData("192.168.1.10", 24, "192.168.1.200", true)]
    [InlineData("192.168.1.10", 24, "192.168.2.10", false)]
    [InlineData("10.1.2.3", 20, "10.1.15.255", true)]
    [InlineData("10.1.2.3", 20, "10.1.16.0", false)]
    [InlineData("192.168.1.10", 32, "192.168.1.10", true)]
    [InlineData("192.168.1.10", 32, "192.168.1.11", false)]
    [InlineData("192.168.1.10", 16, "192.168.200.1", true)]
    [InlineData("192.168.1.10", 16, "2001:db8::1", false)]
    [InlineData("192.168.1.10", 24, "::ffff:192.168.1.20", true)]
    [InlineData("192.168.1.10", 24, "::ffff:192.168.2.20", false)]
    [InlineData("::ffff:192.168.1.10", 120, "192.168.1.20", true)]
    [InlineData("2001:db8:1::5", 64, "2001:db8:1::ffff", true)]
    [InlineData("2001:db8:1::5", 64, "2001:db8:2::5", false)]
    [InlineData("2001:db8:1::5", 128, "2001:db8:1::5", true)]
    [InlineData("2001:db8:1::5", 128, "2001:db8:1::6", false)]
    [InlineData("2001:db8:1::5", 64, "192.168.1.20", false)]
    [InlineData("fe80::1%3", 64, "fe80::2%3", true)]
    [InlineData("fe80::1%3", 64, "fe80::2%4", false)]
    [InlineData("fe80::1%3", 64, "fe80::2", false)]
    [InlineData("fe80::1", 64, "fe80::2", false)]
    [InlineData("2001:db8:1::5", 64, "2001:db8:1::6%7", false)]
    // Addresses that can't be a sender's, each inside the subnet's own prefix.
    [InlineData("0.0.1.1", 16, "0.0.0.0", false)]
    [InlineData("255.255.0.1", 16, "255.255.255.255", false)]
    [InlineData("224.0.0.5", 16, "224.0.0.1", false)]
    [InlineData("::1", 64, "::", false)]
    [InlineData("ff02::5", 64, "ff02::1", false)]
    public void Says_whether_a_sender_is_local(string address, int prefixLength, string remote, bool expected) =>
        Assert.Equal(expected, Subnet(address, prefixLength).Contains(IPAddress.Parse(remote)));

    [Fact]
    public void Any_of_the_adapters_addresses_will_do_and_none_means_nobody()
    {
        var two = new LocalSubnet([(IPAddress.Parse("10.0.0.1"), 24), (IPAddress.Parse("192.168.1.1"), 24)]);

        Assert.True(two.Contains(IPAddress.Parse("192.168.1.9")));
        Assert.False(two.Contains(null));
        Assert.False(new LocalSubnet([]).Contains(IPAddress.Loopback));
    }

    [Theory]
    [InlineData("192.168.1.10", -1)]
    [InlineData("192.168.1.10", 33)]
    [InlineData("2001:db8::1", 129)]
    [InlineData("::ffff:192.168.1.10", 95)]
    public void A_prefix_that_it_cannot_judge_is_refused(string address, int prefixLength) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Subnet(address, prefixLength));

    [Theory]
    [InlineData("192.168.1.10", 0)]
    [InlineData("10.0.0.1", 8)]
    [InlineData("192.168.1.10", 15)]
    [InlineData("::ffff:192.168.1.10", 111)]
    [InlineData("2001:db8::1", 0)]
    [InlineData("2001:db8::1", 63)]
    public void A_prefix_too_short_for_a_home_network_is_refused(string address, int prefixLength) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Subnet(address, prefixLength));
}
