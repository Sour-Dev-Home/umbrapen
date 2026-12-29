using System.IO;
using System.Net.Sockets;
using Umbrapen.Core;
using Umbrapen.Network;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>What a <see cref="Connection"/> needs from Windows and the network. Tests put their own in.</summary>
/// <param name="FindNetwork">Finds the network to listen on.</param>
/// <param name="AskFirewall">Asks whether the firewall lets an iPad in.</param>
/// <param name="Listen">
/// Starts to listen on the adapter, or throws <see cref="SocketException"/> or <see cref="IOException"/>.
/// </param>
internal sealed record ConnectionParts(
    Func<HomeNetwork> FindNetwork, Func<FirewallAccess> AskFirewall, Func<NetworkAdapter, OpenPort> Listen)
{
    /// <summary>The port that <c>scripts/firewall-allow.ps1</c> opens.</summary>
    public const int Port = 47810;

    /// <summary>Whether this build can listen at all. Without that, the start doesn't try to (ADR 0018).</summary>
    public bool HasListener { get; init; } = true;

    /// <summary>The PC's own network and firewall.</summary>
    /// <param name="onError">Told when handling a packet threw, on another thread.</param>
    public static ConnectionParts Real(SessionServer server, IClock clock, Action<Exception> onError)
    {
        var pc = new PcAddresses();
        return new(
            () => Look(NetworkReader.Read, pc),
            () => Firewall.Check(Firewall.Read(), Environment.ProcessPath!, Port, OwnPackage.Read()),
            adapter => Start(adapter, pc, server, clock, onError))
        {
            HasListener = IsDevelopmentBuild,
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
    internal static OpenPort Of(PageListener listener) => new(
        new Uri(listener.Origin + "/"), listener.Close, () => listener.IsBroken,
        () => new RefusedSenders(listener.TurnedAway, listener.TurnedAwayFromOutside));

#if DEBUG
    private const bool IsDevelopmentBuild = true;

    private static OpenPort Start(
        NetworkAdapter adapter, PcAddresses pc, SessionServer server, IClock clock, Action<Exception> onError)
    {
        var subnet = new LocalSubnet(adapter.Address, adapter.PrefixLength);
        var page = Path.Combine(AppContext.BaseDirectory, "page");
        return Of(PageListener.Start(adapter.Address, Port, subnet, pc, page, server, clock, onError: onError));
    }
#else
    private const bool IsDevelopmentBuild = false;

    // The page is for development only (threat 14), even when somebody puts its files beside a released program.
    private static OpenPort Start(
        NetworkAdapter adapter, PcAddresses pc, SessionServer server, IClock clock, Action<Exception> onError) =>
        throw new FileNotFoundException("A release has no page.");
#endif
}
