using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Umbrapen.Core;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>A listener on the loopback address, with a simulated pen and clock behind it and a small page.</summary>
internal sealed class Listening : IDisposable
{
    public static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    public static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    /// <summary>Where the iPad is. The PC's own address may not connect (S4).</summary>
    public static readonly IPAddress IPad = IPAddress.Parse("127.0.0.2");

    /// <summary>A device that is on another network: the PC's is 127.0.0.0/16.</summary>
    public static readonly IPAddress Outsider = IPAddress.Parse("127.1.0.1");

    private readonly List<IDisposable> _owned = [];

    public Listening(
        ListenerLimits? limits = null, IPAddress? address = null, Action<Exception>? onError = null,
        Func<World, IClock>? listenerClock = null, Func<World, IPenInput>? pen = null, Action? onBroken = null,
        Func<IPEndPoint, IListeningSocket>? open = null)
    {
        address ??= IPAddress.Loopback;
        if (!IPAddress.IsLoopback(address))
            throw new InvalidOperationException("Tests listen on the loopback address only.");

        Root = Directory.CreateTempSubdirectory("umbrapen-page-").FullName;
        PageFolder = Path.Combine(Root, "dist");
        Directory.CreateDirectory(Path.Combine(PageFolder, "assets"));
        File.WriteAllText(Path.Combine(Root, "outside.html"), "outside the folder");
        File.WriteAllText(Path.Combine(PageFolder, "index.html"), "<!doctype html>the page");
        File.WriteAllText(Path.Combine(PageFolder, "assets", "app.js"), "// script");
        File.WriteAllText(Path.Combine(PageFolder, "assets", "app.css"), "body{}");
        File.WriteAllText(Path.Combine(PageFolder, "assets", "app.js.map"), "source map");

        Assert.True(World.TryAdd(Id, Key, "iPad"));
        Server = new SessionServer(World, pen?.Invoke(World) ?? World, World, World, World);
        Pc.Set([address]);
        Listener = PageListener.Start(
            new IPEndPoint(address, 0), Check(address, Pc), PageFolder, Server, listenerClock?.Invoke(World) ?? World,
            limits, onError, onBroken, open);
        Address = address;
    }

    /// <summary>The PC's addresses, which a test may change.</summary>
    public PcAddresses Pc { get; } = new();

    public World World { get; } = new();

    public SessionServer Server { get; }

    public PageListener Listener { get; }

    public IPAddress Address { get; }

    public string Root { get; }

    public string PageFolder { get; }

    /// <summary>Gives up on anything that should happen but doesn't, long after a slow machine would be done.</summary>
    public static CancellationToken Patience() => new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;

    public static async Task Eventually(Func<bool> condition)
    {
        var patience = Patience();
        while (!condition())
            await Task.Delay(10, patience);
    }

    /// <summary>The check of a listener on a loopback address, for the senders from 127.0.0.0/16.</summary>
    public static SenderCheck Check(IPAddress address, PcAddresses? pc = null)
    {
        if (pc is null)
            (pc = new PcAddresses()).Set([address]);
        return new SenderCheck(address, new LocalSubnet(address, 16), pc, loopbackForTests: true);
    }

    /// <param name="from">The loopback address to connect from, the iPad's by default.</param>
    public async Task<TcpClient> ConnectAsync(IPAddress? from = null)
    {
        var tcp = new TcpClient(new IPEndPoint(from ?? IPad, 0));
        _owned.Add(tcp);
        await tcp.ConnectAsync(Address, Listener.Port, Patience());
        return tcp;
    }

    /// <summary>Sends bytes and returns everything that comes back until the listener closes the connection.</summary>
    public async Task<string> ExchangeAsync(string request, IPAddress? from = null)
    {
        using var tcp = await ConnectAsync(from);
        var stream = tcp.GetStream(); // Once: after a reset, TcpClient no longer gives it.
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(request), Patience());
        }
        catch (IOException)
        {
            // Closed before everything was sent.
        }

        return await ReadToEndAsync(stream);
    }

    public static Task<string> ReadToEndAsync(TcpClient tcp) => ReadToEndAsync(tcp.GetStream());

    private static async Task<string> ReadToEndAsync(Stream stream)
    {
        var received = new MemoryStream();
        try
        {
            await stream.CopyToAsync(received, Patience());
        }
        catch (IOException)
        {
            // Reset by the listener: closed all the same.
        }

        return Encoding.ASCII.GetString(received.ToArray());
    }

    public Task<string> GetAsync(string path, string? host = null, string extra = "", IPAddress? from = null) =>
        ExchangeAsync($"GET {path} HTTP/1.1\r\nHost: {host ?? Listener.Host}\r\n{extra}Connection: close\r\n\r\n", from);

    /// <summary>Asks for the WebSocket by hand and returns the response's head. The connection stays open.</summary>
    public async Task<(TcpClient Tcp, string Head)> UpgradeAsync(
        string? host = null, string? origin = null, string extra = "", string path = "/pen")
    {
        var tcp = await ConnectAsync();
        var request = $"GET {path} HTTP/1.1\r\nHost: {host ?? Listener.Host}\r\n"
            + (origin == "" ? "" : $"Origin: {origin ?? Listener.Origin}\r\n")
            + "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n"
            + $"Sec-WebSocket-Key: AAAAAAAAAAAAAAAAAAAAAA==\r\n{extra}\r\n";
        var stream = tcp.GetStream();
        var head = new StringBuilder();
        var one = new byte[1];
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(request), Patience());
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal)
                && await stream.ReadAsync(one, Patience()) == 1)
            {
                head.Append((char)one[0]);
            }
        }
        catch (IOException)
        {
            // Refused with a reset instead of a close, which depends on the timing.
        }

        return (tcp, head.ToString());
    }

    /// <param name="from">The loopback address to connect from, the iPad's by default.</param>
    /// <param name="path">The WebSocket's path.</param>
    /// <param name="receiveBytes">How much Windows keeps for a client that doesn't read.</param>
    public async Task<ClientWebSocket> OpenAsync(
        IPAddress? from = null, string path = "/pen", int? receiveBytes = null)
    {
        var socket = new ClientWebSocket();
        _owned.Add(socket);
        socket.Options.SetRequestHeader("Origin", Listener.Origin);
        var uri = new Uri($"ws://{Listener.Host}{path}");
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (context, cancel) =>
            {
                var bound = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                if (receiveBytes is { } bytes)
                    bound.ReceiveBufferSize = bytes;
                bound.Bind(new IPEndPoint(from ?? IPad, 0));
                await bound.ConnectAsync(new IPEndPoint(Address, Listener.Port), cancel);
                return new NetworkStream(bound, ownsSocket: true);
            },
        };
        var invoker = new HttpMessageInvoker(handler);
        _owned.Add(invoker);
        await socket.ConnectAsync(uri, invoker, Patience());
        return socket;
    }

    public static Task SendAsync(WebSocket socket, byte[] datagram) =>
        socket.SendAsync(new ArraySegment<byte>(datagram), WebSocketMessageType.Binary, true, Patience());

    /// <summary>The next packet, or null when the connection closed instead.</summary>
    public static async Task<byte[]?> ReceiveAsync(WebSocket socket)
    {
        var buffer = new byte[2000];
        try
        {
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), Patience());
            return result.MessageType == WebSocketMessageType.Close ? null : buffer[..result.Count];
        }
        catch (WebSocketException)
        {
            return null;
        }
    }

    /// <summary>Reads packets until the connection closes.</summary>
    public static async Task<List<byte[]>> DrainAsync(WebSocket socket)
    {
        var packets = new List<byte[]>();
        while (await ReceiveAsync(socket) is { } packet)
            packets.Add(packet);
        return packets;
    }

    public TestClient NewClient(byte[]? keyId = null, byte[]? key = null)
    {
        var client = new TestClient(keyId ?? Id, key ?? Key);
        _owned.Add(client);
        return client;
    }

    public static async Task ShakeAsync(WebSocket socket, TestClient client)
    {
        await SendAsync(socket, client.Init);
        var reply = await ReceiveAsync(socket);
        Assert.NotNull(reply);
        client.Finish(reply);
    }

    /// <summary>A pen session over a WebSocket, whose clock the server knows.</summary>
    public async Task<(ClientWebSocket Socket, TestClient Client)> ActivateAsync()
    {
        var socket = await OpenAsync();
        var client = NewClient();
        await ShakeAsync(socket, client);
        await SendAsync(socket, client.Seal(seq => new Message.Ping(seq, 1)));
        client.Send((await ReceiveAsync(socket))!);
        client.Send((await ReceiveAsync(socket))!);
        var ping = client.Messages().OfType<Message.Ping>().Single();
        var now = (ulong)World.NowMicros;
        await SendAsync(socket, client.Seal(seq => new Message.Pong(seq, ping.SentUs, now, now)));
        return (socket, client);
    }

    public async Task DrawAsync(WebSocket socket, TestClient client, PenPhase phase = PenPhase.Move)
    {
        var before = World.Input.Count;
        await SendAsync(socket, client.Seal(seq => World.PenFrame(seq, phase)));
        await Eventually(() => World.Input.Count > before);
    }

    public void Dispose()
    {
        foreach (var owned in _owned)
            owned.Dispose();
        Listener.Dispose();
        Server.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}
