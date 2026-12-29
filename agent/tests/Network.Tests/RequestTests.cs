using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Network.Tests;

/// <summary>
/// What the listener answers over plain HTTP without the page, and who it answers: in both kinds of build, because a
/// release has no page at all.
/// </summary>
public sealed class RequestTests
{
    // Longer than the test's patience, so that it can't be what closes a connection.
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(1);

    private static int Status(string response) =>
        response.Length < 12 ? 0 : int.Parse(response.AsSpan(9, 3), CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("http://evil.example")]
    [InlineData("http://localhost:{port}")]
    [InlineData("https://127.0.0.1:{port}")]
    [InlineData("http://127.0.0.1:{port}/")]
    public async Task Only_the_listeners_own_origin_opens_the_socket(string origin)
    {
        using var listening = new Listening();

        var refused = await listening.UpgradeAsync(
            origin: origin.Replace("{port}", $"{listening.Listener.Port}", StringComparison.Ordinal));
        var accepted = await listening.UpgradeAsync();

        Assert.Equal(404, Status(refused.Head));
        Assert.Equal(101, Status(accepted.Head));
    }

    [Fact]
    public async Task Compression_is_never_agreed_on()
    {
        using var listening = new Listening();

        var (_, head) = await listening.UpgradeAsync(
            extra: "Sec-WebSocket-Extensions: permessage-deflate; client_max_window_bits\r\n");

        Assert.Equal(101, Status(head));
        Assert.DoesNotContain("Sec-WebSocket-Extensions", head, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Large_headers_are_refused()
    {
        using var listening = new Listening();

        var response = await listening.GetAsync("/", extra: $"X-Filler: {new string('a', 9000)}\r\n");

        Assert.Equal(431, Status(response));
    }

    [Fact]
    public async Task A_client_that_never_finishes_its_headers_is_cut_off()
    {
        using var listening = new Listening(new ListenerLimits { HeadersTimeout = TimeSpan.FromSeconds(1) });

        // Returns only when the listener closes the connection. Kestrel's own default is 30 s.
        var took = Stopwatch.StartNew();
        await listening.ExchangeAsync("GET / HTTP/1.1\r\nHost: ");

        Assert.True(took.Elapsed < TimeSpan.FromSeconds(20), $"Cut off after {took.Elapsed}");
    }

    [Fact]
    public async Task Connections_are_limited()
    {
        using var listening = new Listening(new ListenerLimits { MaxConnections = 2, HeadersTimeout = Never });
        TcpClient[] held = [await HoldAsync(), await HoldAsync()];

        // Kestrel counts each connection on a thread of its own. So it may count the request below before one that is
        // held, and turn that one away for good: then another one takes its place. There are never more than two.
        var patience = Listening.Patience();
        while (await listening.GetAsync("/") != "")
        {
            for (var i = 0; i < held.Length; i++)
            {
                if (IsClosed(held[i]))
                    held[i] = await HoldAsync();
            }

            await Task.Delay(10, patience);
        }

        // A request that isn't finished: a finished one is over, and Kestrel counts a WebSocket apart.
        async Task<TcpClient> HoldAsync()
        {
            var tcp = await listening.ConnectAsync();
            await tcp.GetStream().WriteAsync("GET / HTTP/1.1\r\n"u8.ToArray(), Listening.Patience());
            return tcp;
        }

        // Nothing is ever sent to it, so whatever there is to read is its end.
        static bool IsClosed(TcpClient tcp) => tcp.Client.Poll(0, SelectMode.SelectRead);
    }

    [Fact]
    public async Task WebSockets_are_limited()
    {
        using var listening = new Listening(new ListenerLimits { MaxWebSockets = 1 });

        var first = await listening.UpgradeAsync();
        var second = await listening.UpgradeAsync();

        Assert.Equal(101, Status(first.Head));
        Assert.Equal(404, Status(second.Head));
    }

    [Fact]
    public async Task A_sender_outside_the_subnet_is_dropped_before_it_has_said_anything()
    {
        using var listening = new Listening(new ListenerLimits { HeadersTimeout = Never, KeepAliveTimeout = Never });
        using var tcp = await listening.ConnectAsync(Listening.Outsider);

        // Nothing is sent: the connection closes without a request.
        var response = await Listening.ReadToEndAsync(tcp);

        Assert.Equal("", response);
    }

    [Theory]
    [InlineData("192.168.1.10", 8080, "192.168.1.10:8080")]
    [InlineData("192.168.1.10", 80, "192.168.1.10")]
    public void The_host_header_is_the_one_a_browser_sends(string address, int port, string expected) =>
        Assert.Equal(expected, PenListener.HostHeader(IPAddress.Parse(address), port));

    /// <summary>
    /// A session from before stays: only the accept and the start of a session ask. The next one that comes in time gets in
    /// again.
    /// </summary>
    [Fact]
    public async Task Nobody_new_gets_in_while_nobody_looks_after_the_port()
    {
        var isWatched = true;
        using var listening = new Listening(isWatched: () => isWatched);
        var (socket, client) = await listening.ActivateAsync();

        isWatched = false;
        Assert.Equal("", await listening.GetAsync("/"));
        await listening.DrawAsync(socket, client);

        isWatched = true;
        Assert.Equal(101, Status((await listening.UpgradeAsync()).Head));
        // It says nothing about where somebody came from.
        Assert.Equal((0, 0), (listening.Listener.TurnedAway, listening.Listener.TurnedAwayFromOutside));
    }

    [Fact]
    public async Task A_socket_from_before_gets_no_session_while_nobody_looks_and_the_next_Hello_after_that_does()
    {
        var isWatched = true;
        using var listening = new Listening(isWatched: () => isWatched);
        var socket = await listening.OpenAsync();
        var client = listening.NewClient();
        await Listening.ShakeAsync(socket, client);

        isWatched = false;
        await Listening.SendAsync(socket, client.Seal(Hello));
        // It gets no answer, so one more packet, which nobody can use, shows that the server has read both.
        var dropped = listening.Server.DroppedPackets;
        await Listening.SendAsync(socket, [0]);
        await Listening.Eventually(() => listening.Server.DroppedPackets > dropped);
        Assert.Null(listening.Server.Status.ConnectedKeyId);

        isWatched = true;
        await Listening.SendAsync(socket, client.Seal(Hello));
        Assert.NotNull(await Listening.ReceiveAsync(socket));
        // The answer goes out under the server's lock, and the status says so only once that is let go.
        await Listening.Eventually(() => listening.Server.Status.ConnectedKeyId is not null);
    }

    private static Message.Hello Hello(uint seq) => new(seq, 0, 0, ClientKind.Native, 0, 100, 100);

    [Fact]
    public async Task Nothing_in_the_environment_moves_or_adds_a_port()
    {
        // Held for the whole test: a listener that went there would fail to start, and no parallel test can take it.
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var port = ((IPEndPoint)other.LocalEndpoint).Port;
        var variables = new Dictionary<string, string>
        {
            ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}",
            ["DOTNET_URLS"] = $"http://127.0.0.1:{port}",
            ["ASPNETCORE_HTTP_PORTS"] = $"{port}",
            ["Kestrel__Endpoints__Other__Url"] = $"http://127.0.0.1:{port}",
            ["ASPNETCORE_Kestrel__Limits__MaxRequestHeadersTotalSize"] = "100000",
        };
        try
        {
            foreach (var (name, value) in variables)
                Environment.SetEnvironmentVariable(name, value);
            using var listening = new Listening();

            Assert.NotEqual(port, listening.Listener.Port);
            Assert.Equal(404, Status(await listening.GetAsync("/")));
            Assert.Equal(431, Status(await listening.GetAsync("/", extra: $"X-A: {new string('a', 9000)}\r\n")));
        }
        finally
        {
            foreach (var name in variables.Keys)
                Environment.SetEnvironmentVariable(name, null);
        }
    }
}
