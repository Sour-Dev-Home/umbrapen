using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>
/// Reads the PC's adapters and routes, and what Windows says about their networks. It needs no administrator rights.
/// </summary>
public static class NetworkReader
{
    /// <summary>One look. Nothing is left out: an error of any of Windows' answers is the caller's.</summary>
    public static NetworkFacts Read()
    {
        var networks = ReadNetworks();
        var adapters = new List<NetworkAdapter>();
        var down = new HashSet<int>();
        foreach (var one in NetworkInterface.GetAllNetworkInterfaces())
        {
            var properties = one.GetIPProperties();
            var addresses = properties.UnicastAddresses.Where(a => IsIPv4(a.Address)).ToList();
            if (addresses.Count == 0 && !one.Supports(NetworkInterfaceComponent.IPv4))
                continue;
            var index = properties.GetIPv4Properties().Index;
            var kind = AdapterState.KindOf(one.OperationalStatus, one.NetworkInterfaceType);
            if (kind == AdapterKind.Down)
            {
                down.Add(index);
                continue;
            }

            var hasRouter = properties.GatewayAddresses.Any(g => IsIPv4(g.Address) && !g.Address.Equals(IPAddress.Any));
            // The loopback adapter's id is no GUID on every system.
            WindowsNetwork? network =
                Guid.TryParse(one.Id, out var id) && networks.TryGetValue(id, out var found) ? found : null;
            foreach (var address in addresses)
            {
                adapters.Add(new NetworkAdapter(
                    one.Id, index, kind == AdapterKind.Lan, hasRouter, network?.Category, network?.Id,
                    address.Address, address.PrefixLength));
            }
        }

        // After the adapters: the route of one that appeared meanwhile then belongs to no known adapter, and counts.
        var routes = RouteTable.Read();
        return new NetworkFacts(adapters, StillDown(down, routes, AdapterState.IsDown), routes);
    }

    /// <summary>
    /// Those that were down before the routes were read and still are, so that no route is left out whose adapter came
    /// up in between. Only the ones with a route are asked about: for the others it makes no difference.
    /// </summary>
    internal static HashSet<int> StillDown(HashSet<int> down, NetworkRoute[] routes, Func<int, bool> isDown) =>
        [.. routes.Select(route => route.AdapterIndex).Where(down.Contains).Distinct().Where(isDown)];

    private static bool IsIPv4(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork;

    private static Dictionary<Guid, WindowsNetwork> ReadNetworks()
    {
        var networks = new Dictionary<Guid, WindowsNetwork>();
        var connections = NetworkListManager.Create().GetNetworkConnections();
        while (true)
        {
            var result = connections.Next(1, out var connection, out var fetched);
            Marshal.ThrowExceptionForHR(result);
            if (fetched == 0 || connection is null)
                return networks;
            var id = connection.GetAdapterId();
            var network = connection.GetNetwork();
            var one = new WindowsNetwork(network.GetCategory(), network.GetNetworkId());
            networks[id] = networks.TryGetValue(id, out var other) ? other.With(one) : one;
        }
    }
}
