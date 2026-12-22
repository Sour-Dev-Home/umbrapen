using System.Net.WebSockets;
using System.Security.Cryptography;
using Umbrapen.Core;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>Packets over the WebSocket, up to the session server and back.</summary>
public sealed class PageSocketTests
{
    private const long Ms = World.Ms;

    [Fact]
    public async Task A_device_pairs_and_then_draws()
    {
        using var listening = new Listening();
        var secret = listening.Server.ShowPairingCode();
        var socket = await listening.OpenAsync();
        var client = listening.NewClient(secret.KeyId, secret.Secret);
        await Listening.ShakeAsync(socket, client);
        await Listening.SendAsync(socket, client.Seal(seq => new Message.DeviceName(seq, "New iPad")));
        await Listening.Eventually(() => listening.Server.Status.Pairing == Session.Pairing.PairingStep.Question);
        Assert.Equal("New iPad", listening.World.Question!.DeviceName);

        listening.Server.AnswerPairing(listening.World.Question, allow: true);
        Message.PairingKey? key = null;
        while (key is null)
        {
            client.Send((await Listening.ReceiveAsync(socket))!);
            key = client.Messages().OfType<Message.PairingKey>().SingleOrDefault();
        }

        await Listening.SendAsync(socket, client.Seal(seq => new Message.PairingKeyAck(seq, key.KeyId)));
        client.Send((await Listening.ReceiveAsync(socket))!);
        Assert.IsType<Message.Bye>(Assert.Single(client.Messages()));

        var again = await listening.OpenAsync();
        var paired = listening.NewClient(key.KeyId.ToArray(), key.Key.ToArray());
        await Listening.ShakeAsync(again, paired);
        await Listening.SendAsync(again, paired.Seal(seq => new Message.Hello(
            seq, 0, 0, ClientKind.Web, default, 1024, 768)));
        await Listening.Eventually(() => listening.World.Input.Contains("Hello"));
        Assert.Equal("New iPad", listening.World.Devices[^1].Name);
    }

    [Fact]
    public async Task An_active_session_draws()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();

        await listening.DrawAsync(socket, client);

        Assert.Equal(["PenFrame"], listening.World.Input);
    }

    [Theory]
    [InlineData(1201, true)]
    [InlineData(1201, false)]
    public async Task A_message_larger_than_the_largest_packet_closes_the_connection(int bytes, bool inOnePiece)
    {
        using var listening = new Listening();
        var socket = await listening.OpenAsync();
        if (inOnePiece)
        {
            await Listening.SendAsync(socket, new byte[bytes]);
        }
        else
        {
            var half = new ArraySegment<byte>(new byte[(bytes / 2) + 1]);
            await socket.SendAsync(half, WebSocketMessageType.Binary, false, Listening.Patience());
            await socket.SendAsync(half, WebSocketMessageType.Binary, true, Listening.Patience());
        }

        Assert.Empty(await Listening.DrainAsync(socket));
        Assert.Equal(0, listening.Server.DroppedPackets);
    }

    [Fact]
    public async Task The_server_is_told_when_a_frame_was_read_from_the_socket()
    {
        // The listener's clock is behind the server's, so that its reading can be told apart.
        using var listening = new Listening(listenerClock: world => new Behind(world));
        var (socket, client) = await listening.ActivateAsync();

        await listening.DrawAsync(socket, client);

        var arrival = Assert.Single(listening.World.Arrivals);
        Assert.Equal(listening.World.NowMicros - Behind.ByUs, arrival.ReadUs);
    }

    private sealed class Behind(IClock ahead) : IClock
    {
        public const long ByUs = 1_234;

        public long NowMicros => ahead.NowMicros - ByUs;
    }

    [Fact]
    public async Task A_message_of_the_largest_size_arrives_whole()
    {
        using var listening = new Listening();
        var socket = await listening.OpenAsync();

        await Listening.SendAsync(socket, new byte[1200]);

        await Listening.Eventually(() => listening.Server.DroppedPackets == 1);
        Assert.Equal(WebSocketState.Open, socket.State);
    }

    [Fact]
    public async Task A_text_message_closes_the_connection()
    {
        using var listening = new Listening();
        var socket = await listening.OpenAsync();

        await socket.SendAsync(
            new ArraySegment<byte>("hello"u8.ToArray()), WebSocketMessageType.Text, true, Listening.Patience());

        Assert.Empty(await Listening.DrainAsync(socket));
        Assert.Equal(0, listening.Server.DroppedPackets);
    }

    [Fact]
    public async Task A_socket_that_sends_nothing_is_closed()
    {
        using var listening = new Listening(new ListenerLimits { IdleTimeout = TimeSpan.FromSeconds(1) });
        var socket = await listening.OpenAsync();

        Assert.Empty(await Listening.DrainAsync(socket));
    }

    [Fact]
    public async Task One_connection_cannot_send_frames_faster_than_the_cap()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();
        const int Sent = 1000;
        const int Before = 1; // The pong: the handshake and the first ping came before anything was accepted.
        var passing = new ListenerLimits().MessageBurst - Before;

        for (var i = 0; i < Sent; i++)
            await Listening.SendAsync(socket, client.Seal(listening.World.PenFrame));

        await Listening.Eventually(() => listening.Listener.DroppedMessages == Sent - passing);
        Assert.Equal(passing, listening.World.Input.Count);

        listening.World.NowMicros += 1_000 * Ms;
        await listening.DrawAsync(socket, client);
    }

    [Fact]
    public async Task An_error_in_one_connection_leaves_the_others_working()
    {
        using var listening = new Listening();
        var (broken, client) = await listening.ActivateAsync();
        listening.World.PenFails = true;

        // Ending the session makes the pen throw, out of the server, in this connection.
        await Listening.SendAsync(broken, client.Seal(seq => new Message.Bye(seq, 1)));

        await Listening.DrainAsync(broken);
        Assert.Equal(1, listening.World.Ends);
        listening.World.PenFails = false;
        var (socket, next) = await listening.ActivateAsync();
        await listening.DrawAsync(socket, next);
    }

    [Fact]
    public async Task Random_bytes_do_no_harm()
    {
        // Room for all of them to reach the server.
        using var listening = new Listening(
            new ListenerLimits { UnprovenBurst = 200, UnprovenBurstPerAddress = 200 });
        var (socket, client) = await listening.ActivateAsync();
        var noisy = await listening.OpenAsync();
        for (var i = 0; i < 100; i++)
        {
            var bytes = RandomNumberGenerator.GetBytes(RandomNumberGenerator.GetInt32(1201));
            if (bytes.Length > 0)
                bytes[0] = (byte)(i % 5); // Every kind of packet, and none.
            await Listening.SendAsync(noisy, bytes);
        }

        for (var i = 0; i < 10; i++)
        {
            using var raw = await listening.ConnectAsync();
            await raw.GetStream().WriteAsync(RandomNumberGenerator.GetBytes(500), Listening.Patience());
        }

        await Listening.Eventually(() => listening.Server.DroppedPackets >= 100);
        await listening.DrawAsync(socket, client);
        Assert.Equal(["PenFrame"], listening.World.Input);
    }

    [Fact]
    public async Task Sending_never_waits_and_the_queue_stays_small()
    {
        using var listening = new Listening(new ListenerLimits { QueuedPackets = 4 });
        var peer = new PageSocket(listening.Listener, listening.Address);

        // Nobody reads the queue, as with a client that has stopped reading.
        await Task.Run(
            () =>
            {
                for (var i = 0; i < 10_000; i++)
                    peer.Send(new byte[40]);
            },
            Listening.Patience()).WaitAsync(Listening.Patience());

        Assert.Equal(4, peer.Queued);
    }

    [Fact]
    public async Task Nothing_is_written_to_the_console()
    {
        var written = new StringWriter();
        var (output, error) = (Console.Out, Console.Error);
        Console.SetOut(written);
        Console.SetError(written);
        try
        {
            using var listening = new Listening();
            var (socket, client) = await listening.ActivateAsync();
            await listening.DrawAsync(socket, client);
            await Listening.SendAsync(socket, new byte[1201]);
            await Listening.DrainAsync(socket);
            await listening.ExchangeAsync("nonsense\r\n\r\n");
            await listening.GetAsync("/", "evil.example");
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(error);
        }

        Assert.Equal("", written.ToString());
    }
}
