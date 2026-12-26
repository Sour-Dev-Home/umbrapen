using System.Net;

namespace Umbrapen.Network.Tests;

/// <summary>Who may connect, and where the port may be. Nothing here listens.</summary>
public sealed class SenderCheckTests
{
    private const string Own = "192.168.1.10";
    private const string OnAnotherAdapter = "192.168.1.77";

    private static PcAddresses Pc(params string[] addresses)
    {
        var pc = new PcAddresses();
        pc.Set(addresses.Select(IPAddress.Parse));
        return pc;
    }

    private static SenderCheck Check(PcAddresses pc, string own = Own, int prefixLength = 24) =>
        new(IPAddress.Parse(own), new LocalSubnet(IPAddress.Parse(own), prefixLength), pc);

    private static bool Allows(SenderCheck check, string sender) =>
        check.Allows(new IPEndPoint(IPAddress.Parse(sender), 50_000));

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("192.168.2.20", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("192.168.1.255", false)]
    // No device has one of these: the network itself, no address, everybody, and multicast.
    [InlineData("192.168.1.0", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("224.0.0.251", false)]
    // S5: written as IPv6, judged as IPv4. Every other IPv6 sender is outside.
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("::ffff:192.168.2.20", false)]
    [InlineData("::192.168.1.20", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("fe80::1%3", false)]
    [InlineData("::1", false)]
    // S4: any address of this PC, however it is written.
    [InlineData(Own, false)]
    [InlineData("::ffff:192.168.1.10", false)]
    [InlineData(OnAnotherAdapter, false)]
    [InlineData("::ffff:192.168.1.77", false)]
    // S6.
    [InlineData("127.0.0.1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    public void Says_who_may_connect(string sender, bool expected) =>
        Assert.Equal(expected, Allows(Check(Pc(Own, OnAnotherAdapter)), sender));

    /// <summary>What the window may say about somebody who was turned away. Something on the PC is never a "device".</summary>
    [Theory]
    [InlineData("192.168.2.20", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("::ffff:192.168.2.20", true)]
    [InlineData("192.168.1.20", false)]
    [InlineData("::ffff:192.168.1.20", false)]
    // S4, also on another adapter whose subnet isn't ours.
    [InlineData(Own, false)]
    [InlineData("172.20.0.1", false)]
    [InlineData("::ffff:172.20.0.1", false)]
    [InlineData("127.0.0.1", false)]
    // The port is IPv4 only, so nobody can come from there.
    [InlineData("2001:db8::1", false)]
    public void Says_who_is_a_device_on_another_network(string sender, bool expected)
    {
        var check = Check(Pc(Own, "172.20.0.1"));

        Assert.Equal(expected, check.IsOutside(new IPEndPoint(IPAddress.Parse(sender), 50_000)));
        Assert.False(expected && Allows(check, sender));
        Assert.False(check.IsOutside(null));
        // Nothing is said while the PC's own addresses aren't known.
        Assert.False(Check(new PcAddresses()).IsOutside(new IPEndPoint(IPAddress.Parse(sender), 50_000)));
    }

    [Fact]
    public void A_sender_without_an_ip_address_may_not()
    {
        var check = Check(Pc(Own));

        Assert.False(check.Allows(null));
        Assert.False(check.Allows(new DnsEndPoint("192.168.1.20", 50_000)));
    }

    [Fact]
    public void The_pcs_own_address_may_not_even_when_the_list_leaves_it_out() =>
        Assert.False(Allows(Check(Pc(OnAnotherAdapter)), Own));

    [Fact]
    public void Nobody_may_until_the_pcs_addresses_are_known()
    {
        var pc = new PcAddresses();
        var check = Check(pc);
        Assert.False(Allows(check, "192.168.1.20"));

        pc.Set([IPAddress.Parse(Own)]);
        Assert.True(Allows(check, "192.168.1.20"));

        pc.Set([]);
        Assert.False(Allows(check, "192.168.1.20"));
    }

    [Fact]
    public void A_new_address_of_the_pc_counts_at_once()
    {
        var pc = Pc(Own);
        var check = Check(pc);
        Assert.True(Allows(check, OnAnotherAdapter));

        pc.Set([IPAddress.Parse(Own), IPAddress.Parse(OnAnotherAdapter)]);

        Assert.False(Allows(check, OnAnotherAdapter));
    }

    /// <summary>Loopback senders are refused by themselves, not only because they are outside the subnet.</summary>
    [Fact]
    public void A_loopback_sender_may_not_even_in_a_subnet_that_holds_it()
    {
        var subnet = new LocalSubnet(IPAddress.Loopback, 16);

        Assert.False(Allows(new SenderCheck(IPAddress.Parse(Own), subnet, Pc(Own)), "127.0.0.2"));
        Assert.True(Allows(
            new SenderCheck(IPAddress.Loopback, subnet, Pc("127.0.0.1"), loopbackForTests: true), "127.0.0.2"));
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.2")]
    [InlineData("::")]
    [InlineData("::%3")]
    [InlineData("::1")]
    [InlineData("::ffff:0.0.0.0")]
    [InlineData("::ffff:192.168.1.10")]
    [InlineData("fe80::1%3")]
    [InlineData("2001:db8::1")]
    [InlineData("ff02::1")]
    public void Nothing_listens_on_such_an_address(string address) =>
        Assert.Throws<ArgumentException>(() => new SenderCheck(
            IPAddress.Parse(address), new LocalSubnet(IPAddress.Parse(Own), 24), Pc(Own)));

    [Theory]
    [InlineData(Own)]
    [InlineData("0.0.0.0")]
    [InlineData("::1")]
    public void The_tests_own_parameter_opens_nothing_but_the_loopback_address(string address) =>
        Assert.Throws<ArgumentException>(() => new SenderCheck(
            IPAddress.Parse(address), new LocalSubnet(IPAddress.Parse(Own), 24), Pc(Own), loopbackForTests: true));
}
