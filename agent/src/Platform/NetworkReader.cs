using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>Reads the PC's adapters and what Windows says about their networks. It needs no administrator rights.</summary>
public static class NetworkReader
{
    /// <summary>The IPv4 addresses of every adapter that is up. An error of Windows' list is the caller's.</summary>
    public static IReadOnlyList<NetworkAdapter> Read()
    {
        var categories = ReadCategories();
        var adapters = new List<NetworkAdapter>();
        foreach (var one in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (one.OperationalStatus != OperationalStatus.Up)
                continue;
            var properties = one.GetIPProperties();
            var isLan = one.NetworkInterfaceType is NetworkInterfaceType.Ethernet
                or NetworkInterfaceType.GigabitEthernet
                or NetworkInterfaceType.Wireless80211;
            var hasRouter = properties.GatewayAddresses.Any(g => IsIPv4(g.Address) && !g.Address.Equals(IPAddress.Any));
            // The loopback adapter's id is no GUID on every system.
            NetworkCategory? category =
                Guid.TryParse(one.Id, out var id) && categories.TryGetValue(id, out var found) ? found : null;
            foreach (var address in properties.UnicastAddresses.Where(a => IsIPv4(a.Address)))
                adapters.Add(new NetworkAdapter(isLan, hasRouter, category, address.Address, address.PrefixLength));
        }

        return adapters;
    }

    private static bool IsIPv4(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork;

    private static Dictionary<Guid, NetworkCategory> ReadCategories()
    {
        var categories = new Dictionary<Guid, NetworkCategory>();
        var connections = NetworkListManager.Create().GetNetworkConnections();
        while (true)
        {
            var result = connections.Next(1, out var connection, out var fetched);
            Marshal.ThrowExceptionForHR(result);
            if (fetched == 0 || connection is null)
                return categories;
            var id = connection.GetAdapterId();
            var category = connection.GetNetwork().GetCategory();
            // An adapter with two networks counts as private only when both are.
            if (!categories.TryGetValue(id, out var other) || other == NetworkCategory.Private)
                categories[id] = category;
        }
    }
}
