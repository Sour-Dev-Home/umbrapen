using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Umbrapen.Core;

namespace Umbrapen.Network.Tests;

/// <summary>The whole listener, and senders of other networks (docs/own-network-check.md).</summary>
public sealed class OwnNetworkTests
{
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10); // It aims at 2 s; the rest is for a slow CI machine.

    private static ListenerLimits Patient => new() { HeadersTimeout = Never, KeepAliveTimeout = Never };

    private static IPAddress Device(int number) => IPAddress.Parse($"127.0.0.{number}");

    /// <summary>Asks for the page on a connection that stays open. False when it was closed instead.</summary>
    private static async Task<bool> IsServedAsync(Listening listening, TcpClient tcp)
    {
        try
        {
            var stream = tcp.GetStream();
            await stream.WriteAsync(
                Encoding.ASCII.GetBytes($"GET / HTTP/1.1\r\nHost: {listening.Listener.Host}\r\n\r\n"),
                Listening.Patience());
            return await stream.ReadAsync(new byte[4096], Listening.Patience()) > 0;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            return false;
        }
    }

    [Fact]
    public async Task Connections_from_outside_leave_every_place_free()
    {
        using var listening = new Listening(Patient);
        var outside = await Task.WhenAll(
            Enumerable.Range(0, 200).Select(_ => listening.ConnectAsync(Listening.Outsider)));

        // All 32 places, 12 for each address at most, while the 200 are still held by their sender.
        for (var i = 0; i < 32; i++)
            Assert.True(await IsServedAsync(listening, await listening.ConnectAsync(Device(2 + (i / 12)))), $"Number {i}");

        Assert.Equal(200, listening.Listener.TurnedAway);
        Assert.Equal(3, listening.Listener.Remotes.Remotes);
        Assert.Equal(200, outside.Length);
    }

    [Fact]
    public async Task Places_come_back_also_from_connections_above_the_limit_of_all()
    {
        using var listening = new Listening(Patient);
        var many = new List<TcpClient>();
        var served = 0;
        // 48 from 4 addresses: each address has its 12, and Kestrel itself closes 16 of them.
        for (var i = 0; i < 48; i++)
        {
            many.Add(await listening.ConnectAsync(Device(2 + (i / 12))));
            served += await IsServedAsync(listening, many[^1]) ? 1 : 0;
        }

        Assert.Equal(32, served);
        foreach (var tcp in many)
            tcp.Dispose();

        // The last address, whose connections were all above the limit, has all its 12 places again.
        var again = new List<TcpClient>();
        var patience = Listening.Patience();
        while (again.Count < 12)
        {
            var tcp = await listening.ConnectAsync(Device(5));
            if (await IsServedAsync(listening, tcp))
                again.Add(tcp);
            else
                await Task.Delay(20, patience); // The listener may not have noticed yet that the others are gone.
        }

        Assert.False(await IsServedAsync(listening, await listening.ConnectAsync(Device(5))));
    }

    [Fact]
    public async Task The_pcs_addresses_can_change_while_the_port_is_open()
    {
        using var listening = new Listening();
        Assert.StartsWith("HTTP/1.1 200", await listening.GetAsync("/"));

        listening.Pc.Set([listening.Address, Listening.IPad]);
        Assert.Equal("", await listening.GetAsync("/"));

        listening.Pc.Set([listening.Address]);
        Assert.StartsWith("HTTP/1.1 200", await listening.GetAsync("/"));
        Assert.Equal(1, listening.Listener.TurnedAway);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.2")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    public void The_way_the_app_opens_the_port_refuses_such_an_address(string address)
    {
        using var listening = new Listening();

        Assert.Throws<ArgumentException>(() => PageListener.Start(
            IPAddress.Parse(address), 0, new LocalSubnet(IPAddress.Loopback, 16), listening.Pc, listening.PageFolder,
            listening.Server, listening.World));
    }

    [Fact]
    public void A_check_for_another_address_is_refused()
    {
        using var listening = new Listening();

        Assert.Throws<ArgumentException>(() => PageListener.Start(
            new IPEndPoint(Device(6), 0), Listening.Check(IPAddress.Loopback), listening.PageFolder, listening.Server,
            listening.World));
    }

    /// <summary>
    /// Runs something when the accept counts a connection: after the check there, and before the one in Kestrel.
    /// </summary>
    private sealed class BetweenTheChecks(IClock clock) : IClock
    {
        public Action? Run { get; set; }

        public long NowMicros
        {
            get
            {
                Run?.Invoke();
                return clock.NowMicros;
            }
        }
    }

    [Fact]
    public async Task The_check_inside_kestrel_works_without_the_one_at_the_accept()
    {
        BetweenTheChecks between = null!;
        using var listening = new Listening(listenerClock: world => between = new BetweenTheChecks(world));
        Assert.StartsWith("HTTP/1.1 200", await listening.GetAsync("/"));

        // The accept lets the iPad through, and only then does its address become one of the PC's.
        between.Run = () => listening.Pc.Set([listening.Address, Listening.IPad]);

        Assert.Equal("", await listening.GetAsync("/"));
        Assert.Equal(0, listening.Listener.TurnedAway);
    }

    [Fact]
    public async Task Nobody_new_gets_in_while_the_pen_is_being_lifted()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();
        await listening.DrawAsync(socket, client);
        string? answer = null;
        listening.World.OnLift = () =>
        {
            try
            {
                answer = Task.Run(() => listening.GetAsync("/")).GetAwaiter().GetResult();
            }
            catch (SocketException)
            {
                answer = ""; // The port is closed already.
            }
        };

        await Task.Run(listening.Listener.Dispose, Listening.Patience()).WaitAsync(Listening.Patience());

        Assert.Equal("", answer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_pen_is_lifted_at_once_whatever_the_port_does_when_it_closes(bool hangs)
    {
        using var release = new ManualResetEventSlim();
        using var listening = new Listening(open: at => new OrderedPort(at)
        {
            Closing = hangs
                ? () => release.Wait(TimeSpan.FromSeconds(30))
                : () => throw new InvalidOperationException("It doesn't close"),
        });
        var (socket, client) = await listening.ActivateAsync();
        await listening.DrawAsync(socket, client);
        var took = Stopwatch.StartNew();
        var lifted = TimeSpan.MaxValue;
        listening.World.OnLift = () => lifted = took.Elapsed;

        await Task.Run(listening.Listener.Dispose, Listening.Patience()).WaitAsync(Listening.Patience());

        Assert.Equal(1, listening.World.Ends);
        Assert.True(lifted < TimeSpan.FromSeconds(1), $"The lift took {lifted}");
        Assert.True(took.Elapsed < Soon, $"Closing took {took.Elapsed}");
        release.Set();
    }

    [Fact]
    public async Task A_strangers_failing_connections_neither_close_the_port_nor_cut_off_the_iPad()
    {
        OrderedPort port = null!;
        var broken = new TaskCompletionSource();
        using var listening = new Listening(open: at => port = new OrderedPort(at), onBroken: broken.SetResult);
        var (socket, client) = await listening.ActivateAsync();
        for (var i = 0; i < 10; i++)
            port.Instead.Enqueue(OrderedPort.Fails(SocketError.ConnectionAborted));
        // It ends the accept that already waits, and then the failures come.
        Assert.StartsWith("HTTP/1.1 200", await listening.GetAsync("/"));
        await broken.Task.WaitAsync(Listening.Patience());
        Assert.True(listening.Listener.IsBroken);

        await listening.DrawAsync(socket, client);
        Assert.StartsWith("HTTP/1.1 200", await listening.GetAsync("/"));

        Assert.False(listening.Listener.IsBroken);
        Assert.False(port.IsClosed);
        Assert.Equal(0, listening.World.Ends);
    }

    /// <summary>
    /// With the port that closes slowly, accepting is between two tries, so that nothing but the closing itself is waited
    /// for.
    /// </summary>
    [Theory]
    [InlineData(false, 100)]
    [InlineData(true, 10)]
    public async Task The_same_port_opens_again_right_after_it_closed(bool closesSlowly, int times)
    {
        // No other test uses this address, so none takes the port meanwhile.
        var address = Device(77);
        using var first = new Listening(address: address);
        var endPoint = new IPEndPoint(address, first.Listener.Port);
        first.Listener.Dispose();

        for (var i = 0; i < times; i++)
        {
            // Or the test would go on inside the accept, and wait there for the listener that waits for that accept.
            var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            OrderedPort Slow(IPEndPoint at)
            {
                var port = new OrderedPort(at) { Closing = () => Thread.Sleep(100) };
                port.Instead.Enqueue(() =>
                {
                    failed.SetResult();
                    return OrderedPort.Fails(SocketError.ConnectionAborted)();
                });
                return port;
            }

            using var listener = PageListener.Start(
                endPoint, Listening.Check(address), first.PageFolder, first.Server, first.World,
                open: closesSlowly ? Slow : null);
            if (closesSlowly)
            {
                await failed.Task.WaitAsync(Listening.Patience());
                continue;
            }

            using var tcp = new TcpClient(new IPEndPoint(Listening.IPad, 0));
            await tcp.ConnectAsync(endPoint, Listening.Patience());
            Assert.True(await IsServedAsync(first, tcp), $"Round {i}");
        }
    }

    [Fact]
    public async Task Who_hears_that_accepting_broke_can_close_the_listener()
    {
        PageListener? listener = null;
        var closed = new TaskCompletionSource();
        OrderedPort port = null!;
        using var listening = new Listening(
            open: at => port = new OrderedPort(at),
            onBroken: () =>
            {
                listener!.Dispose();
                closed.SetResult();
            });
        listener = listening.Listener;
        var (socket, _) = await listening.ActivateAsync();
        for (var i = 0; i < 10; i++)
            port.Instead.Enqueue(OrderedPort.Fails(SocketError.TooManyOpenSockets));

        // It ends the accept that already waits, and then the failures come.
        Assert.StartsWith("HTTP/1.1 200", await listening.GetAsync("/"));

        await closed.Task.WaitAsync(Listening.Patience());
        await Listening.DrainAsync(socket);
        Assert.Equal(1, listening.World.Ends);
    }
}
