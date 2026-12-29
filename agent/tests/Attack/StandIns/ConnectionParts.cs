using System.Net;
using System.Windows.Media;
using Umbrapen.Network;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;

namespace Umbrapen.App;

/// <summary>
/// In place of the product's file of this name, which asks Windows for the network and the firewall. The members are the
/// same, so that the product's Connection is compiled here as it is.
/// </summary>
internal sealed record ConnectionParts(
    Func<HomeNetwork> FindNetwork, Func<FirewallAccess> AskFirewall,
    Func<NetworkAdapter, Func<bool>, OpenPort> Listen, Func<IPEndPoint, QrSecret, ImageSource> DrawCode)
{
    public required bool WaitsAtStart { get; init; }

    /// <summary>What a <see cref="Connection"/> needs of a listener.</summary>
    internal static OpenPort Of(PenListener listener) => new(
        new IPEndPoint(listener.Address!, listener.Port), listener.Close, () => listener.IsBroken,
        () => new RefusedSenders(listener.TurnedAway, listener.TurnedAwayFromOutside));
}
