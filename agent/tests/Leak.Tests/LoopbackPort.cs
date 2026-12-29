#if DEBUG
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Injection;
using Umbrapen.Network;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>
/// The real port on the loopback address, and an iPad's end of it by hand: a finished connection keeps nothing here.
/// </summary>
internal sealed class LoopbackPort : IDisposable
{
    public static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    public static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    /// <summary>Not on the PC's network, 127.0.0.0/16.</summary>
    public static readonly IPAddress Outsider = IPAddress.Parse("127.1.0.1");

    /// <summary>Where the iPad's sockets come from. A pen session without a socket must say the same, or it gets no pictures.</summary>
    public static readonly IPAddress IPad = IPAddress.Parse("127.0.0.2");

    private const long Ms = World.Ms;

    private readonly string _folder = Directory.CreateTempSubdirectory("umbrapen-leaks-").FullName;
    private readonly CancellationToken _deadline;
    private readonly byte[] _buffer = new byte[2_000];

    /// <param name="monitor">What the pen reaches.</param>
    /// <param name="deadline">Ends every wait.</param>
    public LoopbackPort(PenRegion monitor, CancellationToken deadline)
    {
        _deadline = deadline;
        File.WriteAllText(Path.Combine(_folder, "index.html"), "<!doctype html>the page");
        Assert.True(World.TryAdd(Id, Key, "iPad"));
        Pen = new PenInput(new SyntheticPointerSink(monitor, () => new NoDevice()), monitor, World);
        Server = new SessionServer(World, Pen, World, World, World);
        Listener = Open();
        // The first second, in which the pen is withheld.
        Later(2_000);
    }

    public World World { get; } = new();

    public PenInput Pen { get; }

    public SessionServer Server { get; }

    public PenListener Listener { get; private set; }

    /// <summary>Closes the port and opens another one, as after a pause.</summary>
    public void OpenAgain()
    {
        Listener.Dispose();
        Listener = Open();
    }

    public void Later(long ms, TestClient? client = null)
    {
        for (var left = ms; left > 0; left -= 100)
        {
            World.NowMicros += Math.Min(left, 100) * Ms;
            Server.Tick();
            Server.SignSeen();
        }

        var now = (ulong)World.NowMicros;
        client?.Send(Server, seq => new Message.Pong(seq, now, now, now));
        client?.Received.Clear();
    }

    /// <summary>Asks for a WebSocket. Null when that is refused.</summary>
    public WebSocket? Upgrade(string path, string? origin = null)
    {
        var stream = Connect();
        Write(
            stream,
            $"GET {path} HTTP/1.1\r\nHost: {Listener.Host}\r\nOrigin: {origin ?? Listener.Origin}\r\n"
            + "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n"
            + "Sec-WebSocket-Key: AAAAAAAAAAAAAAAAAAAAAA==\r\n\r\n");
        var head = "";
        while (!head.EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            var next = stream.ReadByte();
            if (next < 0)
                break;
            head += (char)next;
        }

        var options = new WebSocketCreationOptions { KeepAliveInterval = TimeSpan.Zero };
        if (head.StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
            return WebSocket.CreateFromStream(stream, options);
        stream.Dispose();
        return null;
    }

    /// <summary>The same, once the port has noticed that earlier sockets are gone.</summary>
    public WebSocket Socket(string path)
    {
        while (true)
        {
            if (Upgrade(path) is { } socket)
                return socket;
            _deadline.ThrowIfCancellationRequested();
            Thread.Sleep(5);
        }
    }

    /// <summary>Loads the page.</summary>
    public string Page()
    {
        using var stream = Connect();
        Write(stream, $"GET / HTTP/1.1\r\nHost: {Listener.Host}\r\nConnection: close\r\n\r\n");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public void Send(WebSocket socket, byte[] packet) =>
        socket.SendAsync(packet, WebSocketMessageType.Binary, true, _deadline).GetAwaiter().GetResult();

    /// <summary>The next packet, or null when the connection is closed.</summary>
    /// <param name="socket">The iPad's end.</param>
    /// <param name="buffer">For packets that don't fit in a datagram, or null.</param>
    /// <param name="meanwhile">Runs about every 20 ms until something arrives, or null.</param>
    public byte[]? Receive(WebSocket socket, byte[]? buffer = null, Action? meanwhile = null)
    {
        buffer ??= _buffer;
        var length = 0;
        try
        {
            while (true)
            {
                var next = socket.ReceiveAsync(buffer.AsMemory(length), _deadline).AsTask();
                while (meanwhile is not null && Task.WaitAny([next], 20, CancellationToken.None) < 0)
                    meanwhile();
                var part = next.GetAwaiter().GetResult();
                length += part.Count;
                if (part.MessageType == WebSocketMessageType.Close)
                    return null;
                if (part.EndOfMessage)
                    return buffer[..length];
            }
        }
        catch (WebSocketException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        Listener.Dispose();
        Server.Dispose();
        Pen.LetGo();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Connects from there and waits until the port has reset the connection.</summary>
    public void Refused(IPAddress from)
    {
        using var stream = Connect(from);
        var error = Assert.Throws<IOException>(() => stream.ReadByte());
        Assert.Equal(SocketError.ConnectionReset, Assert.IsType<SocketException>(error.InnerException).SocketErrorCode);
    }

    private PenListener Open()
    {
        var pc = new PcAddresses();
        pc.Set([IPAddress.Loopback]);
        var check = new SenderCheck(
            IPAddress.Loopback, new LocalSubnet(IPAddress.Loopback, 16), pc, loopbackForTests: true);
        return PenListener.Start(
            new IPEndPoint(IPAddress.Loopback, 0), check, Server, World, () => true,
            page: PageAnswers.Read(_folder));
    }

    private NetworkStream Connect(IPAddress? from = null)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(from ?? IPad, 0));
        socket.Connect(IPAddress.Loopback, Listener.Port);
        // So that a wait for an answer that never comes ends too.
        socket.ReceiveTimeout = 30_000;
        return new NetworkStream(socket, ownsSocket: true);
    }

    private static void Write(NetworkStream stream, string text) => stream.Write(Encoding.ASCII.GetBytes(text));
}
#endif
