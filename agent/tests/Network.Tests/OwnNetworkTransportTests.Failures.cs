using System.Diagnostics;
using System.Net.Sockets;

namespace Umbrapen.Network.Tests;

/// <summary>An accept that keeps failing. A stranger may be the cause, so it never closes the port (S3b).</summary>
public sealed partial class OwnNetworkTransportTests
{
    [Fact]
    public async Task Accepting_that_keeps_failing_goes_on_once_a_second_and_is_told_once()
    {
        const int Failures = 100;
        var time = new RushingTime();
        await using var accepting = await Accepting.StartAsync(time: time);
        Fail(accepting, Failures);
        var next = accepting.NextAsync();
        await Listening.Eventually(() => accepting.Port.Accepts > Failures);
        Assert.True(accepting.Transport.IsBroken);

        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
        Assert.Equal(Failures + 1, accepting.Port.Accepts);
        // Nine times 100 ms, then every try a second after the last.
        Assert.Equal(TimeSpan.FromSeconds((9 * 0.1) + (Failures - 9)), time.Waited);
        await Listening.Eventually(() => accepting.Broken > 0);
        Assert.Equal(1, accepting.Broken);
        Assert.False(accepting.Port.IsClosed);
    }

    [Fact]
    public async Task The_first_connection_ends_the_broken_state_and_the_next_one_is_told_again()
    {
        await using var accepting = await Accepting.StartAsync(time: new RushingTime());
        for (var round = 1; round <= 2; round++)
        {
            Fail(accepting, 10);
            var next = accepting.NextAsync();
            await Listening.Eventually(() => accepting.Broken == round);
            Assert.True(accepting.Transport.IsBroken);

            // Also one that is refused: it shows that Windows gives connections again.
            using var outsider = await accepting.ConnectAsync(Listening.Outsider);
            await Listening.Eventually(() => accepting.Transport.TurnedAway == round);
            Assert.False(accepting.Transport.IsBroken);

            using var iPad = await accepting.ConnectAsync(Listening.IPad);
            await using var connection = await next;
            Assert.Equal(Listening.IPad, From(connection));
        }
    }

    [Fact]
    public async Task A_broken_port_closes_without_waiting_for_its_next_try()
    {
        await using var accepting = await Accepting.StartAsync();
        Fail(accepting, 1_000);
        var next = accepting.NextAsync();
        await Listening.Eventually(() => accepting.Transport.IsBroken);
        var took = Stopwatch.StartNew();

        accepting.Transport.StopAccepting();

        Assert.Null(await next);
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(0.7), $"The end took {took.Elapsed}");
    }

    private static void Fail(Accepting accepting, int times)
    {
        for (var i = 0; i < times; i++)
            accepting.Port.Instead.Enqueue(OrderedPort.Fails(SocketError.ConnectionAborted));
    }
}
