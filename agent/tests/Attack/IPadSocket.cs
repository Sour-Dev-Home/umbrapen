using System.Net.WebSockets;

namespace Umbrapen.Attack;

/// <summary>A WebSocket of the made-up iPad to one of the PC's ports, opened as the app does.</summary>
internal sealed class IPadSocket : IDisposable
{
    private readonly SocketsHttpHandler _handler = new() { UseProxy = false };
    private readonly HttpMessageInvoker _invoker;

    public IPadSocket() => _invoker = new HttpMessageInvoker(_handler);

    public ClientWebSocket Socket { get; } = new();

    public async Task ConnectAsync(string path, int port, CancellationToken cancel)
    {
        Socket.Options.CollectHttpResponseDetails = true;
        Socket.Options.SetRequestHeader("Origin", $"http://{TestNetwork.Pc}:{port}");
        await Socket.ConnectAsync(new Uri($"ws://{TestNetwork.Pc}:{port}{path}"), _invoker, cancel);
    }

    /// <summary>A message in this buffer, or 0 bytes when the PC closed the connection.</summary>
    /// <exception cref="WebSocketException">The connection is gone, or the message is too long.</exception>
    public async Task<int> ReceiveAsync(Memory<byte> buffer, CancellationToken cancel)
    {
        var length = 0;
        while (true)
        {
            var part = await Socket.ReceiveAsync(buffer[length..], cancel);
            if (part.MessageType == WebSocketMessageType.Close)
                return 0;
            length += part.Count;
            if (part.EndOfMessage)
                return length;
            if (length == buffer.Length)
                throw new WebSocketException("The PC sent too much.");
        }
    }

    public void Dispose()
    {
        Socket.Dispose();
        _invoker.Dispose();
        _handler.Dispose();
    }
}
