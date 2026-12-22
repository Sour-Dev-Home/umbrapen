using System.Net;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

public sealed class RemoteBudgetsTests
{
    private const long Ms = World.Ms;

    private readonly World _world = new();

    private RemoteBudgets Budgets(ListenerLimits? limits = null) => new(_world, limits ?? new ListenerLimits());

    private static IPAddress Address(int i) => new([10, 0, (byte)(i >> 8), (byte)i]);

    private static int Count(RemoteBudgets budgets, IPAddress address, int tries) =>
        Enumerable.Range(0, tries).Count(_ => budgets.TryTakeUnproven(address));

    [Fact]
    public void One_address_gets_a_burst_and_then_a_steady_rate()
    {
        var budgets = Budgets();

        Assert.Equal(40, Count(budgets, Address(1), 100));
        _world.NowMicros += 500 * Ms;

        Assert.Equal(20, Count(budgets, Address(1), 100));
        Assert.Equal(40, Count(budgets, Address(2), 100));
    }

    [Fact]
    public void All_addresses_together_are_limited_too()
    {
        var budgets = Budgets();

        var taken = Enumerable.Range(0, 40).Sum(i => Count(budgets, Address(i), 40));

        Assert.Equal(1000, taken);
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff:ffff:ffff:ffff", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("fe80::1%3", "fe80::2%3", true)]
    [InlineData("192.168.1.10", "::ffff:192.168.1.10", true)]
    [InlineData("192.168.1.10", "192.168.1.11", false)]
    [InlineData("0.0.0.1", "::1", false)]
    public void An_ipv6_link_prefix_counts_as_one_sender(string first, string second, bool same) =>
        Assert.Equal(
            same, RemoteBudgets.Group(IPAddress.Parse(first)) == RemoteBudgets.Group(IPAddress.Parse(second)));

    [Fact]
    public void The_memory_is_bounded_and_keeps_whoever_has_something_open()
    {
        var budgets = Budgets(new ListenerLimits { MaxConnectionsPerAddress = 1 });
        Assert.True(budgets.TryConnect(Address(0)));

        for (var i = 1; i < 10_000; i++)
        {
            _world.NowMicros += 1 * Ms;
            budgets.TryTakeUnproven(Address(i));
        }

        Assert.Equal(RemoteBudgets.MaxRemotes, budgets.Remotes);
        Assert.False(budgets.TryConnect(Address(0)));
        budgets.Disconnected(Address(0));
        Assert.True(budgets.TryConnect(Address(0)));
    }

    [Fact]
    public async Task Several_threads_share_the_limits()
    {
        var budgets = Budgets();
        var taken = 0;
        var connected = 0;

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                if (budgets.TryTakeUnproven(Address(i % 50)))
                    Interlocked.Increment(ref taken);
                if (budgets.TryConnect(Address(1000)))
                    Interlocked.Increment(ref connected);
            }
        })));

        Assert.Equal(1000, taken);
        Assert.Equal(12, connected);
    }
}
