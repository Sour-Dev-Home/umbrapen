using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Umbrapen.Attack;

/// <summary>Requests written by hand, to one of the test's own addresses alone.</summary>
internal static class Http
{
    public const string Missing = "/not-there";

    /// <summary>What the page of a development build says here.</summary>
    public const string PageText = "the page";

    private const string Host = "198.18.1.10";

    public static byte[] Get(string path) =>
        Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: {Host}:{TestNetwork.Port}\r\n\r\n");

    /// <summary>
    /// The request that opens the pen's WebSocket, as the app would send it to that port of the PC. That such a one is right
    /// shows the iPad: from its address it opens.
    /// </summary>
    public static byte[] OpenPen(int port = TestNetwork.Port) => Open("/pen", port);

    /// <summary>The same for any path, such as the pictures' <c>/mirror</c>.</summary>
    public static byte[] Open(string path, int port) => Encoding.ASCII.GetBytes(
        $"GET {path} HTTP/1.1\r\nHost: {Host}:{port}\r\nOrigin: http://{Host}:{port}\r\n"
        + "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n"
        + "Sec-WebSocket-Key: AAAAAAAAAAAAAAAAAAAAAA==\r\n\r\n");

    public static bool IsOpenPen(ReadOnlySpan<byte> answer) => answer.StartsWith("HTTP/1.1 101 "u8);

    /// <exception cref="SocketException">It didn't connect.</exception>
    public static async Task<Socket> ConnectAsync(
        IPAddress to, int port, CancellationToken cancel, IPAddress? from = null)
    {
        if (!TestNetwork.Contains(to))
            throw new InvalidOperationException("Outside the test's networks.");
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            if (from is not null)
                socket.Bind(new IPEndPoint(from, 0));
            await socket.ConnectAsync(new IPEndPoint(to, port), cancel);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Whether the pen's WebSocket opens, on a connection of its own. What "it works" means for a release, which serves
    /// nothing else.
    /// </summary>
    /// <param name="host">The port that the PC listens on, when a router passes the connection on.</param>
    public static async Task<bool> OpensPenAsync(IPAddress to, int port, CancellationToken cancel, int? host = null)
    {
        try
        {
            using var socket = await ConnectAsync(to, port, cancel);
            await socket.SendAsync(OpenPen(host ?? port), cancel);
            var buffer = new byte[4096];
            return IsOpenPen(buffer.AsSpan(0, await socket.ReceiveAsync(buffer, cancel)));
        }
        catch (Exception refused) when (refused is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Everything that the PC answers to a request, until it closes the connection or says nothing for 1 s.</summary>
    public static async Task<string> AskAsync(string path, CancellationToken cancel)
    {
        using var socket = await ConnectAsync(TestNetwork.Pc, TestNetwork.Port, cancel);
        return await ExchangeAsync(socket, Get(path), cancel);
    }

    /// <summary>The same for any request, on a connection that is there already. A WebSocket's answer ends with its head.</summary>
    public static async Task<string> ExchangeAsync(Socket socket, byte[] request, CancellationToken cancel)
    {
        await socket.SendAsync(request, cancel);
        var text = new StringBuilder();
        var buffer = new byte[4096];
        try
        {
            while (true)
            {
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                patience.CancelAfter(TimeSpan.FromSeconds(1));
                var count = await socket.ReceiveAsync(buffer, patience.Token);
                if (count == 0)
                    return text.ToString();
                text.Append(Encoding.ASCII.GetString(buffer, 0, count));
                if (IsOpenPen(buffer.AsSpan(0, count)))
                    return text.ToString();
            }
        }
        catch (OperationCanceledException)
        {
            return text.ToString();
        }
    }

    public static string WithoutDate(string answer) => string.Join(
        '\n', answer.Split('\n').Where(line => !line.StartsWith("Date: ", StringComparison.Ordinal)));
}
