using System.Buffers.Binary;
using System.Net.NetworkInformation;

namespace Umbrapen.Platform;

/// <summary>Reads Windows' list of IPv4 routes (<c>docs/raw-sources/ms-route-table-and-adapter-state.md</c>).</summary>
internal static class RouteTable
{
    private const ushort IPv4 = 2; // AF_INET
    private const int NoData = 1168; // ERROR_NOT_FOUND
    private const int InvalidData = 13; // ERROR_INVALID_DATA

    /// <summary>The call that gives the list: 0 when it worked, and then a table that must be freed.</summary>
    internal delegate uint TableSource(ushort family, out nint table);

    /// <exception cref="NetworkInformationException">Windows gave no list, or one that can't be read.</exception>
    public static NetworkRoute[] Read() => Read(NativeMethods.GetRoutes, NativeMethods.FreeRoutes);

    /// <summary>The same with other calls, for tests.</summary>
    internal static NetworkRoute[] Read(TableSource get, Action<nint> free)
    {
        var error = get(IPv4, out var table);
        // The pointer means something only when the call worked.
        if (error != 0)
            throw new NetworkInformationException((int)error);
        if (table == 0)
            throw new NetworkInformationException(NoData);
        try
        {
            return Copy(table);
        }
        finally
        {
            free(table);
        }
    }

    private static unsafe NetworkRoute[] Copy(nint table)
    {
        var count = *(uint*)table;
        if (count > int.MaxValue)
            throw new NetworkInformationException(InvalidData);
        var rows = new ReadOnlySpan<NativeMethods.RouteRow>((byte*)table + NativeMethods.FirstRouteAt, (int)count);
        var routes = new NetworkRoute[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            ref readonly var row = ref rows[i];
            // Only IPv4 was asked for. Anything else means that the list isn't laid out as we think.
            if (row.Family != IPv4)
                throw new NetworkInformationException(InvalidData);
            routes[i] = new(row.AdapterIndex, BinaryPrimitives.ReverseEndianness(row.Destination), row.PrefixLength);
        }

        return routes;
    }
}
