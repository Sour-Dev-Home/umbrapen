using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows.Media;
using Umbrapen.Core;
using Umbrapen.Network;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>What a <see cref="Connection"/> needs from Windows and the network. Tests put their own in.</summary>
/// <param name="FindNetwork">Finds the network to listen on.</param>
/// <param name="AskFirewall">Asks whether the firewall lets an iPad in.</param>
/// <param name="Listen">
/// Starts to listen on the adapter, or throws <see cref="SocketException"/> or <see cref="IOException"/>. While its
/// second argument says no, the port refuses every new connection; it never waits.
/// </param>
/// <param name="DrawCode">Draws the QR code, frozen. It keeps nothing of the secret, which is erased right after.</param>
internal sealed record ConnectionParts(
    Func<HomeNetwork> FindNetwork, Func<FirewallAccess> AskFirewall,
    Func<NetworkAdapter, Func<bool>, OpenPort> Listen, Func<IPEndPoint, QrSecret, ImageSource> DrawCode)
{
    /// <summary>The port that <c>scripts/firewall-allow.ps1</c> opens.</summary>
    public const int Port = 47810;

    /// <summary>
    /// Whether the start of Umbrapen opens the port for 10 minutes for a paired iPad. Only in a development build: in a
    /// release that takes a click on "Connect iPad", every time, because it lets in a stolen iPad that is still paired
    /// (the maintainer's decision, ADR 0020). It isn't about whether a build can listen. Every build can.
    /// </summary>
    public required bool WaitsAtStart { get; init; }

    /// <summary>The PC's own network and firewall.</summary>
    /// <param name="onError">Told when handling a packet threw, on another thread.</param>
    public static ConnectionParts Real(SessionServer server, IClock clock, Action<Exception> onError)
    {
        var pc = new PcAddresses();
        return new(
            () => Look(NetworkReader.Read, pc),
            () => Firewall.Check(
                Firewall.Read(), Environment.ProcessPath!, Port, OwnPackage.Read(Environment.ProcessPath!)),
            (adapter, isWatched) => Start(adapter, pc, server, clock, isWatched, onError),
            CodeImage.Draw)
        {
#if DEBUG
            WaitsAtStart = true,
#else
            WaitsAtStart = false,
#endif
        };
    }

    /// <summary>
    /// Chooses the network, and remembers the addresses of all adapters as the PC's own, not only the chosen one's (S4).
    /// Before the port opens and once a second while it is open: the check at the accept never waits for this.
    /// </summary>
    internal static HomeNetwork Look(Func<NetworkFacts> read, PcAddresses pc)
    {
        var facts = read();
        pc.Set(facts.Adapters.Select(adapter => adapter.Address));
        return HomeNetwork.Choose(facts);
    }

    /// <summary>What a <see cref="Connection"/> needs of a listener.</summary>
    internal static OpenPort Of(PenListener listener) => new(
        new IPEndPoint(listener.Address!, listener.Port), listener.Close, () => listener.IsBroken,
        () => new RefusedSenders(listener.TurnedAway, listener.TurnedAwayFromOutside));

    private static OpenPort Start(
        NetworkAdapter adapter, PcAddresses pc, SessionServer server, IClock clock, Func<bool> isWatched,
        Action<Exception> onError)
    {
        var subnet = new LocalSubnet(adapter.Address, adapter.PrefixLength);
#if DEBUG
        var page = PageAnswers.Read(Path.Combine(AppContext.BaseDirectory, "page"));
        return Of(PenListener.Start(adapter.Address, Port, subnet, pc, server, clock, isWatched, onError, page));
#else
        // No page (threat 14), even when somebody puts its files beside a released program.
        return Of(PenListener.Start(adapter.Address, Port, subnet, pc, server, clock, isWatched, onError));
#endif
    }
}
