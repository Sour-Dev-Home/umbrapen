using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>What senders without a key, or too many of anything, can take from the others.</summary>
public sealed class PageFloodTests
{
    private static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)0xB, 16)];
    private static readonly byte[] OtherKey = [.. Enumerable.Repeat((byte)2, 32)];
    private static readonly IPAddress Hostile = IPAddress.Parse("127.0.0.2");
    private static readonly IPAddress Second = IPAddress.Parse("127.0.0.3");
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(1);

    // Far above the delay of an unloaded PC (milliseconds), for a slow CI machine. The count below is the real bound.
    private static readonly TimeSpan DrawsWithin = TimeSpan.FromSeconds(5);

    private static ListenerLimits ManySockets => new()
    {
        MaxConnections = 100,
        MaxConnectionsPerAddress = 100,
        MaxWebSockets = 100,
        MaxWebSocketsPerAddress = 100,
    };

    private static async Task SendWrongSecretsAsync(Listening listening, WebSocket socket, int count)
    {
        for (var i = 0; i < count; i++)
            await Listening.SendAsync(socket, listening.NewClient(Listening.Id, OtherKey).Init);
    }

    /// <summary>Returns when the listener has read everything that was sent.</summary>
    private static async Task CloseAsync(ClientWebSocket socket) =>
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, Listening.Patience());

    /// <summary>Long enough for a handshake on a busy CI runner.</summary>
    private static readonly TimeSpan SlowProof = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_connection_without_an_accepted_packet_gets_only_a_small_burst()
    {
        using var listening = new Listening();
        var socket = await listening.OpenAsync();

        await SendWrongSecretsAsync(listening, socket, 100);
        await CloseAsync(socket);

        Assert.Equal(8, listening.Server.DroppedPackets);
        Assert.Equal(92, listening.Listener.DroppedMessages);
    }

    [Fact]
    public async Task Reconnecting_gives_no_new_budget_and_the_others_carry_on()
    {
        using var listening = new Listening(ManySockets);
        Assert.True(listening.World.TryAdd(OtherId, OtherKey, "Other"));
        var (socket, client) = await listening.ActivateAsync();
        const int Connections = 50;
        const int PerConnection = 20;

        var flood = Task.Run(
            async () =>
            {
                for (var i = 0; i < Connections; i++)
                {
                    var hostile = await listening.OpenAsync(Hostile);
                    await SendWrongSecretsAsync(listening, hostile, PerConnection);
                    await CloseAsync(hostile);
                }
            },
            Listening.Patience());
        var slowest = TimeSpan.Zero;
        do
        {
            var took = Stopwatch.StartNew();
            await listening.DrawAsync(socket, client);
            slowest = took.Elapsed > slowest ? took.Elapsed : slowest;
        }
        while (!flood.IsCompleted && listening.World.Input.Count < 200);
        await flood;

        // The work under the server's lock: one address's burst, whatever it reconnects. The clock stands still.
        Assert.Equal(40, listening.Server.DroppedPackets);
        Assert.Equal((Connections * PerConnection) - 40, listening.Listener.DroppedMessages);
        Assert.True(slowest < DrawsWithin, $"A frame took {slowest}");

        var second = await listening.OpenAsync(Second);
        var device = listening.NewClient(OtherId, OtherKey);
        await Listening.ShakeAsync(second, device);
    }

    [Fact]
    public async Task A_proven_connection_is_not_starved_when_the_budget_for_everyone_is_gone()
    {
        using var listening = new Listening(new ListenerLimits { UnprovenBurstTotal = 4 });
        var (socket, client) = await listening.ActivateAsync();
        var hostile = await listening.OpenAsync(Hostile);

        await SendWrongSecretsAsync(listening, hostile, 100);
        await CloseAsync(hostile);

        Assert.Equal(2, listening.Server.DroppedPackets); // The session used the other 2 before it was proven.
        await listening.DrawAsync(socket, client);
    }

    [Fact]
    public async Task One_address_cannot_take_every_websocket()
    {
        using var listening = new Listening(new ListenerLimits { MaxWebSocketsPerAddress = 1 });

        var first = await listening.UpgradeAsync();
        var second = await listening.UpgradeAsync();

        Assert.StartsWith("HTTP/1.1 101", first.Head);
        Assert.StartsWith("HTTP/1.1 503", second.Head);
        await listening.OpenAsync(Second);
        first.Tcp.Dispose();
        var patience = Listening.Patience();
        while (true)
        {
            var (tcp, head) = await listening.UpgradeAsync();
            if (head.StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
                break;
            tcp.Dispose(); // A refused connection stays open, and would count.
            await Task.Delay(100, patience);
        }
    }

    [Fact]
    public async Task One_address_cannot_take_every_connection()
    {
        using var listening = new Listening(new ListenerLimits { MaxConnectionsPerAddress = 2 });
        await listening.UpgradeAsync();
        await listening.UpgradeAsync();

        var third = await listening.GetAsync("/");

        Assert.Equal("", third);
        await listening.OpenAsync(Second);
    }

    [Fact]
    public async Task A_closed_connection_makes_room_for_the_next_one_of_its_address()
    {
        using var listening = new Listening(new ListenerLimits { MaxConnectionsPerAddress = 1 });
        var patience = Listening.Patience();

        // More often than the cap: a page that is reloaded must not lock its device out.
        for (var i = 0; i < 3; i++)
        {
            while (true)
            {
                var (tcp, head) = await listening.UpgradeAsync();
                tcp.Dispose();
                if (head.StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
                    break;
                await Task.Delay(50, patience); // The server may not have noticed yet that the last one is gone.
            }
        }
    }

    [Fact]
    public async Task A_socket_that_proves_nothing_is_closed_even_when_it_talks()
    {
        using var listening = new Listening(new ListenerLimits { ProofTimeout = SlowProof, IdleTimeout = Never });
        var socket = await listening.OpenAsync();
        var client = listening.NewClient();
        await Listening.ShakeAsync(socket, client); // A handshake can be a replay: it proves nothing.

        Assert.Empty(await Listening.DrainAsync(socket));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_socket_whose_sealed_packet_was_accepted_stays_open(bool pairing)
    {
        using var listening = new Listening(new ListenerLimits { ProofTimeout = SlowProof, IdleTimeout = Never });
        var secret = pairing ? listening.Server.ShowPairingCode() : (Session.Pairing.QrSecret?)null;
        var socket = await listening.OpenAsync();
        var client = secret is { } code ? listening.NewClient(code.KeyId, code.Secret) : listening.NewClient();
        await Listening.ShakeAsync(socket, client);
        await Listening.SendAsync(socket, client.Seal(seq => new Message.DeviceName(seq, "Waiting")));

        await Task.Delay(SlowProof + TimeSpan.FromSeconds(1), Listening.Patience());
        var dropped = listening.Server.DroppedPackets;
        await Listening.SendAsync(socket, new byte[40]);

        await Listening.Eventually(() => listening.Server.DroppedPackets == dropped + 1);
    }

    /// <summary>A masked frame with an empty payload, as a client sends it (RFC 6455 §5.2).</summary>
    private static byte[] EmptyFrame(byte first) => [first, 0x80, .. RandomNumberGenerator.GetBytes(4)];

    [Theory]
    [InlineData(0x89, 0x89)] // Pings.
    [InlineData(0x8A, 0x8A)] // Pongs.
    [InlineData(0x02, 0x00)] // A binary message of empty fragments that never ends.
    public async Task Endless_frames_that_are_no_message_close_the_connection(byte first, byte rest)
    {
        using var listening = new Listening(new ListenerLimits { IdleTimeout = Never, ProofTimeout = Never });
        var (tcp, head) = await listening.UpgradeAsync();
        Assert.StartsWith("HTTP/1.1 101", head);
        byte[] frames = [.. EmptyFrame(first), .. Enumerable.Range(0, 3000).SelectMany(_ => EmptyFrame(rest))];

        var reading = Listening.ReadToEndAsync(tcp);
        try
        {
            await tcp.GetStream().WriteAsync(frames, Listening.Patience());
        }
        catch (IOException)
        {
            // Closed before everything was sent.
        }

        await reading;
    }

    [Fact]
    public async Task A_failed_pen_lift_is_reported_at_most_once_a_second()
    {
        var reported = new List<Exception>();
        using var listening = new Listening(onError: failure =>
        {
            lock (reported)
                reported.Add(failure);
        });

        async Task FailAsync()
        {
            var (socket, client) = await listening.ActivateAsync();
            listening.World.PenFails = true;
            await Listening.SendAsync(socket, client.Seal(seq => new Message.Bye(seq, 1)));
            await Listening.DrainAsync(socket);
            listening.World.PenFails = false;
        }

        await FailAsync();
        await FailAsync();
        Assert.IsType<InvalidOperationException>(Assert.Single(reported));

        listening.World.NowMicros += 1_000 * World.Ms;
        await FailAsync();

        Assert.Equal(2, reported.Count);
    }

    [Fact]
    public async Task Closing_hides_the_pairing_code_and_its_question()
    {
        using var listening = new Listening();
        var secret = listening.Server.ShowPairingCode();
        var socket = await listening.OpenAsync();
        var client = listening.NewClient(secret.KeyId, secret.Secret);
        await Listening.ShakeAsync(socket, client);
        await Listening.SendAsync(socket, client.Seal(seq => new Message.DeviceName(seq, "New iPad")));
        await Listening.Eventually(() => listening.World.Question is not null);
        var reading = Listening.DrainAsync(socket);

        listening.Listener.Dispose();

        await reading;
        Assert.Null(listening.World.Question);
        Assert.Equal(Session.Pairing.PairingStep.None, listening.Server.Status.Pairing);
    }
}
