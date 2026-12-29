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

    /// <summary>
    /// A connection whose request isn't finished, which holds its place. A finished one is answered and closed, and Kestrel
    /// doesn't count a WebSocket among its connections any more.
    /// </summary>
    private sealed class Holder(TcpClient tcp)
    {
        private readonly NetworkStream _stream = tcp.GetStream();
        private Task<bool> _answer = Task.FromResult(false);

        /// <summary>Whether it was closed without an answer.</summary>
        public bool IsRefused => _answer.IsCompleted;

        public static async Task<Holder> StartAsync(Listening listening, IPAddress from)
        {
            var holder = new Holder(await listening.ConnectAsync(from));
            holder._answer = holder.ReadAsync();
            await holder.WriteAsync("GET / HTTP/1.1\r\nHost: evil.example\r\nConnection: close\r\n");
            return holder;
        }

        /// <summary>Ends the request. False when the connection was closed instead of answered.</summary>
        public async Task<bool> FinishAsync()
        {
            await WriteAsync("\r\n");
            return await _answer;
        }

        /// <summary>Waits until it is answered, or closed instead: false.</summary>
        public Task<bool> EndAsync() => _answer;

        private async Task WriteAsync(string text)
        {
            try
            {
                await _stream.WriteAsync(Encoding.ASCII.GetBytes(text), Listening.Patience());
            }
            catch (IOException)
            {
                // Refused, as the reading says.
            }
        }

        private async Task<bool> ReadAsync()
        {
            try
            {
                return await _stream.ReadAsync(new byte[4096], Listening.Patience()) > 0;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task Connections_from_outside_leave_every_place_free()
    {
        using var listening = new Listening(Patient);
        var outside = await Task.WhenAll(
            Enumerable.Range(0, 200).Select(_ => listening.ConnectAsync(Listening.Outsider)));

        // All 32 places, 12 for each address at most, while the 200 are still held by their sender.
        var inside = new List<Holder>();
        for (var i = 0; i < 32; i++)
            inside.Add(await Holder.StartAsync(listening, Device(2 + (i / 12))));
        foreach (var holder in inside)
            Assert.True(await holder.FinishAsync());

        Assert.Equal(200, listening.Listener.TurnedAway);
        Assert.Equal(3, listening.Listener.Remotes.Remotes);
        Assert.Equal(200, outside.Length);
    }

    [Fact]
    public async Task Places_come_back_also_from_connections_above_the_limit_of_all()
    {
        using var listening = new Listening(Patient);
        // 48 from 4 addresses: each address has its 12, and Kestrel itself closes 16 of them.
        var many = new List<Holder>();
        for (var i = 0; i < 48; i++)
            many.Add(await Holder.StartAsync(listening, Device(2 + (i / 12))));
        await Listening.Eventually(() => many.Count(one => one.IsRefused) == 16);
        // The others hold all places until they are answered, which closes them.
        var answered = 0;
        foreach (var holder in many.Where(one => !one.IsRefused).ToList())
            answered += await holder.FinishAsync() ? 1 : 0;
        Assert.Equal(32, answered);

        // Each address has all its 12 places again, also one whose connections were above the limit.
        var patience = Listening.Patience();
        while (!await HasItsPlacesAsync())
            await Task.Delay(20, patience); // The listener may not have noticed yet that the others are gone.

        async Task<bool> HasItsPlacesAsync()
        {
            var again = new List<Holder>();
            for (var i = 0; i < 12; i++)
                again.Add(await Holder.StartAsync(listening, Device(5)));
            var tooMany = await Holder.StartAsync(listening, Device(5));
            Assert.False(await tooMany.EndAsync());
            var isAnswered = true;
            foreach (var holder in again)
                isAnswered &= await holder.FinishAsync();
            return isAnswered;
        }
    }

    [Fact]
    public async Task The_pcs_addresses_can_change_while_the_port_is_open()
    {
        using var listening = new Listening();
        Assert.StartsWith("HTTP/1.1 404", await listening.GetAsync("/"));

        listening.Pc.Set([listening.Address, Listening.IPad]);
        Assert.Equal("", await listening.GetAsync("/"));

        listening.Pc.Set([listening.Address]);
        Assert.StartsWith("HTTP/1.1 404", await listening.GetAsync("/"));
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

        Assert.Throws<ArgumentException>(() => PenListener.Start(
            IPAddress.Parse(address), 0, new LocalSubnet(IPAddress.Loopback, 16), listening.Pc, listening.Server,
            listening.World, () => true));
    }

    [Fact]
    public void A_check_for_another_address_is_refused()
    {
        using var listening = new Listening();

        Assert.Throws<ArgumentException>(() => PenListener.Start(
            new IPEndPoint(Device(6), 0), Listening.Check(IPAddress.Loopback), listening.Server, listening.World,
            () => true));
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
        Assert.StartsWith("HTTP/1.1 404", await listening.GetAsync("/"));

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
        using var listening = new Listening(open: at => port = new OrderedPort(at));
        var (socket, client) = await listening.ActivateAsync();
        for (var i = 0; i < 10; i++)
            port.Instead.Enqueue(OrderedPort.Fails(SocketError.ConnectionAborted));
        // It ends the accept that already waits, and then the failures come.
        Assert.StartsWith("HTTP/1.1 404", await listening.GetAsync("/"));
        await Listening.Eventually(() => listening.Listener.IsBroken);

        await listening.DrawAsync(socket, client);
        Assert.StartsWith("HTTP/1.1 404", await listening.GetAsync("/"));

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

            using var listener = PenListener.Start(
                endPoint, Listening.Check(address), first.Server, first.World, () => true,
                open: closesSlowly ? Slow : null);
            if (closesSlowly)
            {
                await failed.Task.WaitAsync(Listening.Patience());
                continue;
            }

            // It has the first one's address and port.
            Assert.StartsWith("HTTP/1.1 404", await first.GetAsync("/"));
        }
    }
}
