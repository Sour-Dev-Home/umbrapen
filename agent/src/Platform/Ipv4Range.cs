using System.Buffers.Binary;
using System.Net;

namespace Umbrapen.Platform;

/// <summary>All IPv4 addresses that start with the same bits.</summary>
/// <param name="First">The lowest, its first byte highest.</param>
/// <param name="Last">The highest.</param>
internal readonly record struct Ipv4Range(uint First, uint Last)
{
    public const int AddressBits = 32;

    /// <summary>The range that an address is in. An impossible length gives every address: unclear counts as in the way.</summary>
    public static Ipv4Range Of(uint address, int prefixLength)
    {
        // A shift by 32 would shift by nothing.
        if (prefixLength is <= 0 or > AddressBits)
            return new(0, uint.MaxValue);
        var hosts = (uint)((1UL << (AddressBits - prefixLength)) - 1);
        return new(address & ~hosts, address | hosts);
    }

    /// <summary>The subnet of an adapter's address.</summary>
    public static Ipv4Range Of(NetworkAdapter adapter) => Of(Number(adapter.Address), adapter.PrefixLength);

    public bool Overlaps(Ipv4Range other) => First <= other.Last && other.First <= Last;

    /// <summary>An IPv4 address as a number, its first byte highest.</summary>
    /// <exception cref="ArgumentException">It is no IPv4 address.</exception>
    public static uint Number(IPAddress address)
    {
        Span<byte> bytes = stackalloc byte[AddressBits / 8];
        return address.TryWriteBytes(bytes, out _)
            ? BinaryPrimitives.ReadUInt32BigEndian(bytes)
            : throw new ArgumentException("Only IPv4.", nameof(address));
    }
}
