using System.Net;

namespace Umbrapen.Platform;

/// <summary>One IPv4 address of an adapter that is up.</summary>
/// <param name="IsLan">Whether it says it is Ethernet or Wi-Fi. Many VPNs and virtual switches say so too.</param>
/// <param name="HasRouter">Whether a router is set on it. The virtual switches of virtual machines have none.</param>
/// <param name="Category">What Windows says about its network, or nothing when Windows lists none for it.</param>
/// <param name="Address">The PC's address there.</param>
/// <param name="PrefixLength">How many leading bits all addresses of its subnet share.</param>
public sealed record NetworkAdapter(
    bool IsLan, bool HasRouter, NetworkCategory? Category, IPAddress Address, int PrefixLength);
