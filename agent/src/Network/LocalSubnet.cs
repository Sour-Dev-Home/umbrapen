using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Umbrapen.Network;

/// <summary>
/// The addresses that a device can have on the link of the one network adapter (ADR 0011). IPv4 only: everything else
/// is outside, and <see cref="SenderCheck"/> writes an IPv4 address in its plain form first.
/// </summary>
internal sealed class LocalSubnet
{
    private const int AddressBits = 32;

    // A shorter prefix would count far more than one link as local. Home routers use /24 or so, and /16 is all of
    // 192.168.0.0/16 (RFC 1918) [NEEDS VERIFICATION: that no home router gives a shorter one].
    private const int MinPrefixBits = 16;

    // /31 and /32 have no room for a router and an iPad beside the PC.
    private const int MaxPrefixBits = 30;

    private const uint FirstUsual = 0x01_00_00_00; // 0.0.0.0/8 is "this network" (RFC 1122 §3.2.1.3).
    private const uint FirstMulticast = 0xE0_00_00_00; // Above it only multicast, reserved and broadcast addresses.

    private readonly uint _first;
    private readonly uint _last;

    /// <param name="address">The adapter's own address.</param>
    /// <param name="prefixLength">Its prefix length in bits.</param>
    /// <exception cref="ArgumentException">No IPv4 address, or a prefix shorter than 16 bits or longer than 30.</exception>
    public LocalSubnet(IPAddress address, int prefixLength)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("Only an IPv4 network will do.", nameof(address));
        ArgumentOutOfRangeException.ThrowIfLessThan(prefixLength, MinPrefixBits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(prefixLength, MaxPrefixBits);
        var hosts = uint.MaxValue >> prefixLength;
        _first = Number(address) & ~hosts;
        _last = _first | hosts;
    }

    /// <summary>
    /// False for everything but a device's IPv4 address in the subnet, so also for the subnet's own first address (the
    /// network) and its last one (the broadcast).
    /// </summary>
    public bool Contains(IPAddress remote)
    {
        if (remote.AddressFamily != AddressFamily.InterNetwork)
            return false;
        var number = Number(remote);
        return number is >= FirstUsual and < FirstMulticast && number > _first && number < _last;
    }

    private static uint Number(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[AddressBits / 8];
        return address.TryWriteBytes(bytes, out _)
            ? BinaryPrimitives.ReadUInt32BigEndian(bytes)
            : throw new ArgumentException("Only IPv4.", nameof(address));
    }
}
