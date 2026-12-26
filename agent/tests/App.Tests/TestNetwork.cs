using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>A network, a firewall and a listener that only pretend: nothing listens.</summary>
internal sealed class TestNetwork
{
    public static readonly NetworkAdapter Home = new(
        "home", Index: 7, IsLan: true, HasRouter: true, NetworkCategory.Private,
        new Guid("11111111-1111-1111-1111-111111111111"), IPAddress.Parse("192.168.1.20"), 24);

    /// <summary>What a look at a PC with these adapters gives, each with a route of its own.</summary>
    public static NetworkFacts Facts(params NetworkAdapter[] adapters) => new(
        adapters, new HashSet<int>(), [.. adapters.Select(one => new NetworkRoute(one.Index, 0, 0))]);

    public HomeNetwork Network { get; set; } = new HomeNetwork.Found(Home);

    public FirewallAccess Firewall { get; set; } = FirewallAccess.Allowed;

    /// <summary>Runs while the listener starts; it may throw.</summary>
    public Action? OnListen { get; set; }

    /// <summary>Runs while the listener closes.</summary>
    public Action? OnClose { get; set; }

    /// <summary>The addresses that were listened on, in order.</summary>
    public List<IPAddress> Opened { get; } = [];

    public int OpenPorts { get; private set; }

    /// <summary>The open port takes no connections.</summary>
    public bool IsBroken { get; set; }

    /// <summary>Whom the open port has refused.</summary>
    public RefusedSenders Refused { get => _count.Refused; set => _count.Refused = value; }

    // Each port has its own, also when it is asked after the next one has opened.
    private Count _count = new();

    /// <summary>The open port refuses so many from another network.</summary>
    public void RefuseFromOutside(int count = 1) => Refused += new RefusedSenders(count, count);

    /// <summary>The same for something on the PC itself (S4).</summary>
    public void RefuseFromThePc() => Refused += new RefusedSenders(1, 0);

    public ConnectionParts Parts(SessionServer server) => new(() => Network, () => Firewall, adapter =>
    {
        OnListen?.Invoke();
        Opened.Add(adapter.Address);
        OpenPorts++;
        // A new port works.
        IsBroken = false;
        var count = _count = new Count();
        return new OpenPort(
            new Uri($"http://{adapter.Address}:47810/"), new Listener(this, server), () => IsBroken, () => count.Refused);
    });

    private sealed class Count
    {
        private volatile RefusedSenders _refused = new(0, 0);

        public RefusedSenders Refused { get => _refused; set => _refused = value; }
    }

    /// <summary>Ends what the real one ends.</summary>
    private sealed class Listener(TestNetwork network, SessionServer server) : IDisposable
    {
        public void Dispose()
        {
            network.OnClose?.Invoke();
            network.OpenPorts--;
            server.Disconnect(ByeReason.Finished);
            server.HidePairingCode();
        }
    }
}
