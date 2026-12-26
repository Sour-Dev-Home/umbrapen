using System.Net;
using System.Net.Sockets;

namespace Umbrapen.Network;

/// <summary>
/// Who may connect to the one open port, and where that port may be (docs/own-network-check.md, S1 and S4 to S6).
/// Anything unclear may not. It never waits, and nothing turns it off.
/// </summary>
internal sealed class SenderCheck
{
    private readonly LocalSubnet _subnet;
    private readonly PcAddresses _pc;
    private readonly bool _loopbackForTests;

    /// <param name="own">The address that the port is on.</param>
    /// <param name="subnet">Who may connect.</param>
    /// <param name="pc">Who may not, although they are on the subnet.</param>
    /// <param name="loopbackForTests">
    /// For tests alone, which listen on the loopback address: the port is there and nowhere else, and its senders are too.
    /// </param>
    /// <exception cref="ArgumentException">Nothing may listen on that address.</exception>
    public SenderCheck(IPAddress own, LocalSubnet subnet, PcAddresses pc, bool loopbackForTests = false)
    {
        if (!IsOneAddress(own) || IPAddress.IsLoopback(own) != loopbackForTests)
            throw new ArgumentException("Listen on the one IPv4 address of a network adapter.", nameof(own));
        (Own, _subnet, _pc, _loopbackForTests) = (own, subnet, pc, loopbackForTests);
    }

    /// <summary>The address that the port is on.</summary>
    public IPAddress Own { get; }

    /// <summary>
    /// False for the PC's own addresses too: a sender with one is something on the PC that passes on somebody else's
    /// connection, such as a port proxy, a container or a VPN program.
    /// </summary>
    public bool Allows(EndPoint? sender)
    {
        if (sender is not IPEndPoint { Address: var address })
            return false;
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        return address.AddressFamily == AddressFamily.InterNetwork
            && (_loopbackForTests || !IPAddress.IsLoopback(address))
            && !address.Equals(Own)
            && !_pc.Contains(address)
            && _subnet.Contains(address);
    }

    /// <summary>False for wildcard, broadcast and multicast addresses, which would open more than one, and for IPv6.</summary>
    internal static bool IsOneAddress(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes()[0] is > 0 and < 0xE0;
}
