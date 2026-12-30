using System.Net.WebSockets;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Attack;

/// <summary>One session of the made-up iPad, over the product's WebSocket.</summary>
internal sealed class PenSession : IDisposable
{
    private readonly SemaphoreSlim _sending = new(1);
    private readonly IPadSocket _socket = new();
    private readonly TestClient _client;

    private PenSession(byte[] keyId, byte[] key) => _client = new TestClient(keyId, key);

    /// <summary>
    /// The iPad's clock is then the time of the PC's last ping, for a PC whose own clock doesn't go as fast as this one.
    /// </summary>
    public bool FollowsThePcsClock { get; init; }

    /// <summary>Opens the WebSocket and says nothing yet.</summary>
    public static async Task<PenSession> ConnectAsync(
        byte[] keyId, byte[] key, CancellationToken cancel, int port = TestNetwork.Port, bool followsThePcsClock = false)
    {
        var session = new PenSession(keyId, key) { FollowsThePcsClock = followsThePcsClock };
        try
        {
            await session._socket.ConnectAsync("/pen", port, cancel);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>Does the handshake. Nothing has proven this iPad to the PC yet.</summary>
    public async Task ShakeAsync(CancellationToken cancel)
    {
        await SendRawAsync(_client.Init, cancel);
        _client.Finish(await ReceiveRawAsync(cancel));
    }

    /// <summary>The handshake, and until the PC takes this iPad's pen: it has answered, and it knows the iPad's clock.</summary>
    public async Task BeginAsync(CancellationToken cancel)
    {
        await ShakeAsync(cancel);
        await SendAsync(seq => new Message.Ping(seq, 1), cancel);
        var (isAnswered, isAsked) = (false, false);
        while (!isAnswered || !isAsked)
        {
            var message = await ReceiveAsync(cancel);
            isAnswered |= message is Message.Pong;
            isAsked |= message is Message.Ping;
        }
    }

    /// <summary>All of it, for the iPad that is paired.</summary>
    public static Task<PenSession> OpenAsync(CancellationToken cancel, int port = TestNetwork.Port) =>
        OpenAsync((PcWorld.PairedId, PcWorld.PairedKey), port, followsThePcsClock: false, cancel);

    public static async Task<PenSession> OpenAsync(
        (byte[] Id, byte[] Key) who, int port, bool followsThePcsClock, CancellationToken cancel)
    {
        var session = await ConnectAsync(who.Id, who.Key, cancel, port, followsThePcsClock);
        try
        {
            await session.BeginAsync(cancel);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public async Task SendAsync(Func<uint, Message> create, CancellationToken cancel)
    {
        await _sending.WaitAsync(cancel);
        try
        {
            await _socket.Socket.SendAsync(_client.Seal(create), WebSocketMessageType.Binary, true, cancel);
        }
        finally
        {
            _sending.Release();
        }
    }

    /// <summary>A packet that this session doesn't seal.</summary>
    public async Task SendRawAsync(byte[] packet, CancellationToken cancel) =>
        await _socket.Socket.SendAsync(packet, WebSocketMessageType.Binary, true, cancel);

    /// <summary>The PC's next message. A ping is answered first.</summary>
    /// <exception cref="WebSocketException">The connection is over.</exception>
    public async Task<Message?> ReceiveAsync(CancellationToken cancel)
    {
        var message = _client.Open(await ReceiveRawAsync(cancel));
        if (message is Message.Ping ping)
        {
            var nowUs = FollowsThePcsClock ? ping.SentUs : (ulong)Note.NowUs;
            await SendAsync(seq => new Message.Pong(seq, ping.SentUs, nowUs, nowUs), cancel);
        }

        return message;
    }

    /// <summary>Says goodbye, so that the next session begins from nothing.</summary>
    public async Task LeaveAsync(CancellationToken cancel)
    {
        await SendAsync(seq => new Message.Bye(seq, 1), cancel);
        await _socket.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancel);
    }

    /// <summary>Is gone without a word, as after a lost connection.</summary>
    public void Drop() => _socket.Socket.Abort();

    public void Dispose()
    {
        _socket.Dispose();
        _client.Dispose();
        _sending.Dispose();
    }

    private async Task<byte[]> ReceiveRawAsync(CancellationToken cancel)
    {
        var buffer = new byte[2000];
        var length = await _socket.ReceiveAsync(buffer, cancel);
        return length > 0 ? buffer[..length] : throw new WebSocketException("The PC closed the connection.");
    }
}
