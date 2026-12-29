using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.AspNetCore.Connections;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>The accept alone, without Kestrel: what it hands on, what it refuses, and what can't end it.</summary>
public sealed partial class OwnNetworkTransportTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10); // It aims at 1 s; the rest is for a slow CI machine.

    /// <summary>One port with its transport, whose accepts the test asks for as Kestrel does.</summary>
    private sealed class Accepting : IAsyncDisposable
    {
        private int _broken;
        private bool _wasBroken;

        private Accepting(ListenerLimits limits, Func<IPEndPoint, OrderedPort> open, TimeProvider time)
        {
            Remotes = new RemoteBudgets(new World(), limits);
            Pc.Set([IPAddress.Loopback]);
            Transport = new OwnNetworkTransport(
                Listening.Check(IPAddress.Loopback, Pc), Remotes,
                at =>
                {
                    Port = open(at);
                    Port.OnAccept = Look;
                    return Port;
                },
                time,
                () => IsWatched);
        }

        // At each try, one after another: after a failure there is always one more.
        private void Look()
        {
            if (Transport.IsBroken && !_wasBroken)
                Interlocked.Increment(ref _broken);
            _wasBroken = Transport.IsBroken;
        }

        public OwnNetworkTransport Transport { get; }

        public OrderedPort Port { get; private set; } = null!;

        public RemoteBudgets Remotes { get; }

        public PcAddresses Pc { get; } = new();

        /// <summary>Whether somebody still looks if the port may be open.</summary>
        public bool IsWatched { get; set; } = true;

        /// <summary>How often the port became broken.</summary>
        public int Broken => Volatile.Read(ref _broken);

        public static async Task<Accepting> StartAsync(
            ListenerLimits? limits = null, Func<IPEndPoint, OrderedPort>? open = null, TimeProvider? time = null)
        {
            var accepting = new Accepting(
                limits ?? new ListenerLimits(), open ?? (at => new OrderedPort(at)), time ?? TimeProvider.System);
            await accepting.Transport.BindAsync(new IPEndPoint(IPAddress.Loopback, 0));
            return accepting;
        }

        public Task<ConnectionContext?> NextAsync() =>
            Transport.AcceptAsync().AsTask().WaitAsync(Listening.Patience());

        public async Task<Socket> ConnectAsync(IPAddress from)
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.Bind(new IPEndPoint(from, 0));
            await socket.ConnectAsync(Transport.EndPoint, Listening.Patience());
            return socket;
        }

        public async ValueTask DisposeAsync() => await Transport.DisposeAsync();
    }

    private static IPAddress? From(ConnectionContext? connection) => (connection?.RemoteEndPoint as IPEndPoint)?.Address;

    /// <summary>What the other side sees: null for a close in good order, or the error.</summary>
    private static async Task<SocketError?> EndOfAsync(Socket socket)
    {
        try
        {
            Assert.Equal(0, await socket.ReceiveAsync(new byte[1], Listening.Patience()));
            return null;
        }
        catch (SocketException error)
        {
            return error.SocketErrorCode;
        }
    }

    [Fact]
    public async Task Only_a_sender_of_the_own_network_is_handed_on_and_takes_a_place()
    {
        await using var accepting = await Accepting.StartAsync();
        var next = accepting.NextAsync();
        using var outside = await accepting.ConnectAsync(Listening.Outsider);
        using var pc = await accepting.ConnectAsync(IPAddress.Loopback);
        await EndOfAsync(outside);
        await EndOfAsync(pc);
        Assert.False(next.IsCompleted);
        Assert.Equal(0, accepting.Remotes.Remotes);
        Assert.Equal(2, accepting.Transport.TurnedAway);
        // The other one is on this PC (S4).
        Assert.Equal(1, accepting.Transport.TurnedAwayFromOutside);

        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
        Assert.Equal(1, accepting.Remotes.Remotes);
        Assert.Equal(2, accepting.Transport.TurnedAway);
    }

    [Fact]
    public async Task A_refused_sender_is_reset_and_gets_no_answer()
    {
        await using var accepting = await Accepting.StartAsync(new ListenerLimits { MaxConnectionsPerAddress = 0 });
        var next = accepting.NextAsync();
        using var outside = await accepting.ConnectAsync(Listening.Outsider);
        using var tooMany = await accepting.ConnectAsync(Listening.IPad);

        Assert.Equal(SocketError.ConnectionReset, await EndOfAsync(outside));
        Assert.Equal(SocketError.ConnectionReset, await EndOfAsync(tooMany));
        Assert.False(next.IsCompleted);
        Assert.Equal(1, accepting.Transport.TurnedAway);
    }

    [Fact]
    public async Task While_nobody_looks_after_the_port_the_iPad_is_reset_too_and_takes_no_place()
    {
        await using var accepting = await Accepting.StartAsync();
        accepting.IsWatched = false;
        var next = accepting.NextAsync();
        using (var early = await accepting.ConnectAsync(Listening.IPad))
            Assert.Equal(SocketError.ConnectionReset, await EndOfAsync(early).WaitAsync(Listening.Patience()));
        Assert.False(next.IsCompleted);
        Assert.Equal(0, accepting.Remotes.Remotes);
        Assert.Equal(0, accepting.Transport.TurnedAway);

        accepting.IsWatched = true;
        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
    }

    /// <summary>A socket whose address is right and whose settings fail: only TCP has "no delay".</summary>
    private static Socket WithoutSettings()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        socket.Connect(new IPEndPoint(Listening.IPad, 9));
        return socket;
    }

    private static Socket Gone()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Dispose();
        return socket;
    }

    [Fact]
    public async Task An_error_of_one_socket_closes_that_one_and_accepting_goes_on()
    {
        await using var accepting = await Accepting.StartAsync(new ListenerLimits { MaxConnectionsPerAddress = 1 });
        Assert.Throws<ObjectDisposedException>(() => Gone().RemoteEndPoint);
        List<Socket> bad = [.. Enumerable.Range(0, 30).Select(i => i % 2 == 0 ? Gone() : WithoutSettings())];
        Assert.Throws<SocketException>(() => bad[1].NoDelay = true);
        foreach (var socket in bad)
            accepting.Port.Instead.Enqueue(() => Task.FromResult(socket));
        var next = accepting.NextAsync();

        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        // The only place of this address: each failure has given it back.
        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
        Assert.Empty(accepting.Port.Instead);
        Assert.All(bad, socket => Assert.True(socket.SafeHandle.IsClosed));
        Assert.Equal(0, accepting.Broken);
    }

    [Fact]
    public async Task A_check_that_throws_refuses_that_socket_and_accepting_goes_on()
    {
        await using var accepting = await Accepting.StartAsync();
        // The check has no way to fail that a test could order, so its list is gone for a while.
        var all = typeof(PcAddresses).GetField("_all", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(all);
        all.SetValue(accepting.Pc, null);
        Assert.Throws<NullReferenceException>(() => accepting.Pc.Contains(Listening.IPad));
        var next = accepting.NextAsync();

        using (var refused = await accepting.ConnectAsync(Listening.IPad))
        {
            var error = await Assert.ThrowsAsync<SocketException>(
                () => refused.ReceiveAsync(new byte[1]).WaitAsync(Listening.Patience()));
            Assert.Equal(SocketError.ConnectionReset, error.SocketErrorCode);
        }

        Assert.False(next.IsCompleted);
        accepting.Pc.Set([IPAddress.Loopback]);
        using var iPad = await accepting.ConnectAsync(Listening.IPad);
        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
        Assert.Equal(0, accepting.Broken);
    }

    [Fact]
    public async Task A_failing_accept_is_tried_again_after_a_while()
    {
        await using var accepting = await Accepting.StartAsync();
        // Two runs of 9 with a connection between them: only 10 in a row are too many.
        for (var i = 0; i < 9; i++)
            accepting.Port.Instead.Enqueue(OrderedPort.Fails(SocketError.NoBufferSpaceAvailable));
        accepting.Port.Instead.Enqueue(() => Task.FromResult(Gone()));
        for (var i = 0; i < 9; i++)
            accepting.Port.Instead.Enqueue(OrderedPort.Fails(SocketError.TooManyOpenSockets));
        var took = Stopwatch.StartNew();
        var next = accepting.NextAsync();

        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
        // 18 times 100 ms, less what a timer of Windows may be early.
        Assert.True(took.Elapsed > TimeSpan.FromSeconds(1.5), $"It took {took.Elapsed}");
        Assert.Equal(0, accepting.Broken);
    }

    [Fact]
    public async Task A_connection_that_was_reset_while_it_waited_is_no_failure()
    {
        await using var accepting = await Accepting.StartAsync();
        for (var i = 0; i < 1_000; i++)
            accepting.Port.Instead.Enqueue(OrderedPort.Fails(SocketError.ConnectionReset));
        var took = Stopwatch.StartNew();
        var next = accepting.NextAsync();

        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        await using var connection = await next;
        Assert.Equal(Listening.IPad, From(connection));
        Assert.True(took.Elapsed < Soon, $"It took {took.Elapsed}"); // With a wait for each, 100 s.
    }

    /// <summary>What Windows really reports, both when nobody accepts yet and while the accept waits.</summary>
    [Theory]
    [InlineData("127.1.0.1")]
    [InlineData("127.0.0.3")]
    public async Task Real_connections_that_reset_at_once_do_not_close_the_port(string from)
    {
        const int Waiting = 200;
        const int Meanwhile = 1_000;
        await using var accepting = await Accepting.StartAsync();

        async Task ResetAsync(int count)
        {
            for (var i = 0; i < count; i++)
                (await accepting.ConnectAsync(IPAddress.Parse(from))).Close(timeout: 0);
        }

        await ResetAsync(Waiting);
        var handedOn = Task.Run(async () =>
        {
            // As Kestrel does, until the port closes or the iPad comes.
            while (await accepting.NextAsync() is { } connection)
            {
                if (From(connection)!.Equals(Listening.IPad))
                    return connection;
                await connection.DisposeAsync();
            }

            return null;
        });
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ResetAsync(Meanwhile / 4)));
        using var iPad = await accepting.ConnectAsync(Listening.IPad);

        await using var connection = await handedOn.WaitAsync(Listening.Patience());

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{accepting.Port.Accepts} accepts, {accepting.Transport.TurnedAway} turned away, errors: "
            + string.Join(", ", accepting.Port.Errors));
        Assert.NotNull(connection);
        Assert.All(accepting.Port.Errors.Keys, error => Assert.Equal(SocketError.ConnectionReset, error));
        Assert.Equal(0, accepting.Broken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Accepting_ends_only_when_the_port_is_closed_by_us(bool disposed)
    {
        await using var accepting = await Accepting.StartAsync();
        // What Windows and .NET say when a port closes, although nobody closed this one.
        accepting.Port.Instead.Enqueue(disposed
            ? () => Task.FromException<Socket>(new ObjectDisposedException("Socket"))
            : OrderedPort.Fails(SocketError.OperationAborted));
        var next = accepting.NextAsync();
        using var iPad = await accepting.ConnectAsync(Listening.IPad);
        var connection = await next;
        Assert.NotNull(connection);
        await connection.DisposeAsync();
        var last = accepting.NextAsync();
        Assert.False(last.IsCompleted);

        await accepting.Transport.UnbindAsync(Listening.Patience());

        // Already, so that the next one can open it.
        Assert.True(accepting.Port.IsClosed);
        Assert.Null(await last);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_port_that_hangs_or_fails_when_it_closes_holds_nothing_up(bool hangs)
    {
        using var release = new ManualResetEventSlim();
        await using var accepting = await Accepting.StartAsync(open: at => new OrderedPort(at)
        {
            Closing = hangs
                ? () => release.Wait(TimeSpan.FromSeconds(30))
                : () => throw new InvalidOperationException("It doesn't close"),
        });
        var next = accepting.NextAsync();
        var took = Stopwatch.StartNew();

        accepting.Transport.StopAccepting();

        Assert.True(took.Elapsed < TimeSpan.FromSeconds(0.5), $"Stopping took {took.Elapsed}");
        // The accept still waits in Windows, and a connection that it gets now is refused, also an iPad's.
        using var early = await accepting.ConnectAsync(Listening.IPad);
        Assert.Equal(SocketError.ConnectionReset, await EndOfAsync(early));
        Assert.Null(await next);
        Assert.True(took.Elapsed < Soon, $"The end took {took.Elapsed}");
        release.Set();
    }

    [Fact]
    public async Task A_socket_that_comes_after_the_end_is_closed()
    {
        await using var accepting = await Accepting.StartAsync();
        var late = new TaskCompletionSource<Socket>();
        accepting.Port.Instead.Enqueue(() => late.Task);
        var next = accepting.NextAsync();
        await Listening.Eventually(() => accepting.Port.Accepts == 1);
        accepting.Transport.StopAccepting();
        Assert.Null(await next);

        using var socket = WithoutSettings();
        late.SetResult(socket);

        await Listening.Eventually(() => socket.SafeHandle.IsClosed);
        Assert.Equal(0, accepting.Remotes.Remotes);
    }
}
