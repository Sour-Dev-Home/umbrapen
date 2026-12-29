using System.Net;
using Umbrapen.Network;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// Starts the product's listener as the program does: with the page in a development build, and without any in a release,
/// which has no code for one.
/// </summary>
internal static class Listeners
{
#if DEBUG
    private static readonly Lazy<PageAnswers> Page = new(() =>
    {
        var folder = Directory.CreateTempSubdirectory("page-").FullName;
        File.WriteAllText(Path.Combine(folder, "index.html"), "<!doctype html>" + Http.PageText);
        return PageAnswers.Read(folder);
    });
#endif

    /// <param name="number">The port's.</param>
    /// <param name="near">An address of the subnet that may connect.</param>
    /// <param name="pc">The PC's own addresses.</param>
    /// <param name="server">Gets the packets.</param>
    /// <param name="world">The server's clock.</param>
    /// <param name="isWatched">Whether somebody still looks after the port.</param>
    /// <param name="open">Opens the port.</param>
    public static PenListener Start(
        int number, IPAddress near, PcAddresses pc, SessionServer server, PcWorld world, Func<bool> isWatched,
        Func<IPEndPoint, IListeningSocket>? open = null)
    {
        var endPoint = new IPEndPoint(TestNetwork.Pc, number);
        var check = new SenderCheck(TestNetwork.Pc, new LocalSubnet(near, TestNetwork.PrefixBits), pc);
#if DEBUG
        return PenListener.Start(endPoint, check, server, world, isWatched, open: open, page: Page.Value);
#else
        return PenListener.Start(endPoint, check, server, world, isWatched, open: open);
#endif
    }
}
