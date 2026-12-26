using System.Net;

namespace Umbrapen.Platform;

/// <summary>
/// One IPv4 address of an adapter that isn't surely down. Two of them are equal only on the same adapter, in the same
/// network and with the same address, so any change closes the port (N5 in <c>docs/own-network-check.md</c>).
/// </summary>
/// <param name="Id">Windows' name for the adapter, which stays.</param>
/// <param name="Index">Its number in Windows' list of routes. It can change when the adapter is switched off and on.</param>
/// <param name="IsLan">
/// Whether it is up and says it is Ethernet or Wi-Fi. Many VPNs and virtual switches say so too.
/// </param>
/// <param name="HasRouter">Whether a router is set on it. The virtual switches of virtual machines have none.</param>
/// <param name="Category">What Windows says about its network, or nothing when Windows lists none for it.</param>
/// <param name="NetworkId">Windows' id for its network, or nothing when Windows lists none or more than one.</param>
/// <param name="Address">The PC's address there.</param>
/// <param name="PrefixLength">How many leading bits all addresses of its subnet share.</param>
public sealed record NetworkAdapter(
    string Id,
    int Index,
    bool IsLan,
    bool HasRouter,
    NetworkCategory? Category,
    Guid? NetworkId,
    IPAddress Address,
    int PrefixLength);
