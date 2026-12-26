using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Umbrapen.Attack;

/// <summary>Requests written by hand, to one of the test's own addresses alone.</summary>
internal static class Http
{
    public const string Missing = "/not-there";

    private const string Host = "198.18.1.10";

    public static byte[] Get(string path, int port = TestNetwork.Port) =>
        Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: {Host}:{port}\r\n\r\n");

    /// <summary>The request that opens the pen's WebSocket, as the page would send it.</summary>
    public static byte[] OpenPen() => Encoding.ASCII.GetBytes(
        $"GET /pen HTTP/1.1\r\nHost: {Host}:{TestNetwork.Port}\r\nOrigin: http://{Host}:{TestNetwork.Port}\r\n"
        + "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n"
        + "Sec-WebSocket-Key: AAAAAAAAAAAAAAAAAAAAAA==\r\n\r\n");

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

    /// <summary>Whether the page came, on a connection of its own.</summary>
    public static async Task<bool> GetsPageAsync(IPAddress to, int port, CancellationToken cancel)
    {
        try
        {
            using var socket = await ConnectAsync(to, port, cancel);
            await socket.SendAsync(Get("/", port == TestNetwork.ControlPort ? port : TestNetwork.Port), cancel);
            var text = new StringBuilder();
            var buffer = new byte[4096];
            while (!text.ToString().Contains("the page", StringComparison.Ordinal))
            {
                var count = await socket.ReceiveAsync(buffer, cancel);
                if (count == 0)
                    return false;
                text.Append(Encoding.ASCII.GetString(buffer, 0, count));
            }

            return true;
        }
        catch (Exception refused) when (refused is SocketException or OperationCanceledException)
        {
            return false;
        }
    }
}
