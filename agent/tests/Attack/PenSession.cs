using System.Net.WebSockets;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Attack;

/// <summary>One session of the made-up iPad, over the product's WebSocket.</summary>
internal sealed class PenSession : IDisposable
{
    private readonly SemaphoreSlim _sending = new(1);
    private readonly ClientWebSocket _socket = new();
    private readonly SocketsHttpHandler _handler = new() { UseProxy = false };
    private readonly HttpMessageInvoker _invoker;
    private readonly TestClient _client;

    private PenSession(byte[] keyId, byte[] key, int port)
    {
        _client = new TestClient(keyId, key);
        _invoker = new HttpMessageInvoker(_handler);
        _socket.Options.SetRequestHeader("Origin", $"http://{TestNetwork.Pc}:{port}");
    }

    /// <summary>Opens the WebSocket and says nothing yet.</summary>
    public static async Task<PenSession> ConnectAsync(
        byte[] keyId, byte[] key, CancellationToken cancel, int port = TestNetwork.Port)
    {
        var session = new PenSession(keyId, key, port);
        try
        {
            await session._socket.ConnectAsync(
                new Uri($"ws://{TestNetwork.Pc}:{port}/pen"), session._invoker, cancel);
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
    public static async Task<PenSession> OpenAsync(CancellationToken cancel, int port = TestNetwork.Port)
    {
        var session = await ConnectAsync(PcWorld.PairedId, PcWorld.PairedKey, cancel, port);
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
            await _socket.SendAsync(_client.Seal(create), WebSocketMessageType.Binary, true, cancel);
        }
        finally
        {
            _sending.Release();
        }
    }

    /// <summary>A packet that this session doesn't seal.</summary>
    public async Task SendRawAsync(byte[] packet, CancellationToken cancel) =>
        await _socket.SendAsync(packet, WebSocketMessageType.Binary, true, cancel);

    /// <summary>The PC's next message. A ping is answered first.</summary>
    /// <exception cref="WebSocketException">The connection is over.</exception>
    public async Task<Message?> ReceiveAsync(CancellationToken cancel)
    {
        var message = _client.Open(await ReceiveRawAsync(cancel));
        var nowUs = (ulong)Note.NowUs;
        if (message is Message.Ping ping)
            await SendAsync(seq => new Message.Pong(seq, ping.SentUs, nowUs, nowUs), cancel);
        return message;
    }

    /// <summary>Says goodbye, so that the next session begins from nothing.</summary>
    public async Task LeaveAsync(CancellationToken cancel)
    {
        await SendAsync(seq => new Message.Bye(seq, 1), cancel);
        await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancel);
    }

    public void Dispose()
    {
        _socket.Dispose();
        _invoker.Dispose();
        _handler.Dispose();
        _client.Dispose();
        _sending.Dispose();
    }

    private async Task<byte[]> ReceiveRawAsync(CancellationToken cancel)
    {
        var buffer = new byte[2000];
        var result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancel);
        return result.MessageType == WebSocketMessageType.Close
            ? throw new WebSocketException("The PC closed the connection.")
            : buffer[..result.Count];
    }
}
