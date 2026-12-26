using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>A network, a firewall and a listener that only pretend: nothing listens.</summary>
internal sealed class TestNetwork
{
    public static readonly NetworkAdapter Home =
        new(IsLan: true, HasRouter: true, NetworkCategory.Private, IPAddress.Parse("192.168.1.20"), 24);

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

    public ConnectionParts Parts(SessionServer server) => new(() => Network, () => Firewall, adapter =>
    {
        OnListen?.Invoke();
        Opened.Add(adapter.Address);
        OpenPorts++;
        // A new port works.
        IsBroken = false;
        return new OpenPort(new Uri($"http://{adapter.Address}:47810/"), new Listener(this, server), () => IsBroken);
    });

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
