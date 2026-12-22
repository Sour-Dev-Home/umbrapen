using System.Net;
using System.Net.Sockets;

namespace Umbrapen.Network;

/// <summary>The addresses that are on the same link as one network adapter (ADR 0011). Anything unclear is not.</summary>
internal sealed class LocalSubnet
{
    private const int MappedPrefixBits = 96; // ::ffff:0:0/96 (RFC 4291 §2.5.5.2)

    // A shorter prefix would count far more than one link as local. IPv4: home routers use /24 or so, and /16 is all
    // of 192.168.0.0/16 (RFC 1918) [NEEDS VERIFICATION: that no home router gives a shorter one]. IPv6: a link's
    // prefix is 64 bits, as interface identifiers are (RFC 4291 §2.5.1).
    private const int MinIPv4PrefixBits = 16;
    private const int MinIPv6PrefixBits = 64;

    private readonly List<(IPAddress Address, byte[] Bytes, int PrefixLength)> _ranges = [];

    /// <param name="addresses">The adapter's own addresses and their prefix lengths in bits.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A prefix length that doesn't fit its address, or is under 16 (IPv4) or 64 (IPv6).
    /// </exception>
    public LocalSubnet(IEnumerable<(IPAddress Address, int PrefixLength)> addresses)
    {
        foreach (var (given, givenLength) in addresses)
        {
            var mapped = given.IsIPv4MappedToIPv6;
            var address = mapped ? given.MapToIPv4() : given;
            var length = mapped ? givenLength - MappedPrefixBits : givenLength;
            var bytes = address.GetAddressBytes();
            var shortest = address.AddressFamily == AddressFamily.InterNetwork ? MinIPv4PrefixBits : MinIPv6PrefixBits;
            ArgumentOutOfRangeException.ThrowIfLessThan(length, shortest, nameof(addresses));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(length, bytes.Length * 8, nameof(addresses));
            _ranges.Add((address, bytes, length));
        }
    }

    /// <summary>
    /// False for no address, for one that can't be a sender's (unspecified, broadcast, multicast), and for an IPv6
    /// address whose scope id doesn't match. A link-local one needs the same scope id on both sides, and not 0.
    /// </summary>
    public bool Contains(IPAddress? remote)
    {
        if (remote is null)
            return false;
        if (remote.IsIPv4MappedToIPv6)
            remote = remote.MapToIPv4();
        var bytes = remote.GetAddressBytes();
        if (CannotSend(remote, bytes))
            return false;

        foreach (var range in _ranges)
        {
            if (range.Address.AddressFamily == remote.AddressFamily && SameScope(range.Address, remote)
                && SamePrefix(range.Bytes, bytes, range.PrefixLength))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CannotSend(IPAddress address, byte[] bytes) =>
        address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast)
        || (address.AddressFamily == AddressFamily.InterNetworkV6 ? address.IsIPv6Multicast : (bytes[0] & 0xF0) == 0xE0);

    private static bool SameScope(IPAddress own, IPAddress remote)
    {
        if (remote.AddressFamily != AddressFamily.InterNetworkV6)
            return true;
        if (remote.IsIPv6LinkLocal)
            return remote.ScopeId != 0 && remote.ScopeId == own.ScopeId;
        return remote.ScopeId == 0 || remote.ScopeId == own.ScopeId;
    }

    private static bool SamePrefix(byte[] own, byte[] remote, int prefixLength)
    {
        var whole = prefixLength / 8;
        if (!own.AsSpan(0, whole).SequenceEqual(remote.AsSpan(0, whole)))
            return false;
        var rest = prefixLength % 8;
        return rest == 0 || (own[whole] ^ remote[whole]) >> (8 - rest) == 0;
    }
}
