using System.Net;
using System.Net.Sockets;

namespace Umbrapen.Attack;

/// <summary>
/// The router that puts its own address in place of the sender's. The image has no program for Linux' address
/// translation, so this passes the bytes on by a connection of its own. For the PC that is the same: the connection comes
/// from the router's address at home. Passing packets on unchanged is Linux' work, not this program's.
/// </summary>
internal static class RouterRole
{
    public static async Task RelayAsync(int seconds)
    {
        TestNetwork.Check(TestNetwork.RouterOutside, TestNetwork.Pc);
        using var over = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        using var port = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        port.Bind(new IPEndPoint(TestNetwork.RouterOutside, TestNetwork.RelayPort));
        port.Listen();
        Console.WriteLine("ready");
        try
        {
            while (true)
                _ = PassOnAsync(await port.AcceptAsync(over.Token), over.Token);
        }
        catch (OperationCanceledException)
        {
            // The time is up.
        }
    }

    private static async Task PassOnAsync(Socket outside, CancellationToken over)
    {
        try
        {
            using var sender = new NetworkStream(outside, ownsSocket: true);
            var toPc = await Http.ConnectAsync(TestNetwork.Pc, TestNetwork.Port, over);
            using var pc = new NetworkStream(toPc, ownsSocket: true);
            await Task.WhenAny(sender.CopyToAsync(pc, over), pc.CopyToAsync(sender, over));
        }
        catch (Exception gone) when (gone is IOException or SocketException or OperationCanceledException)
        {
            // One side closed.
        }
    }
}
