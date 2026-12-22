using System.Buffers.Binary;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Envelope;

/// <summary>The outer layout of every packet (spec-v0 §5). Everything read here is still unauthenticated.</summary>
internal static class Datagram
{
    public const byte Suite1 = 1;
    public const int KeyIdBytes = 16;
    public const int SealedHeaderBytes = 1 + sizeof(uint) + sizeof(ulong);

    /// <summary>The largest packet either side sends or reads, so that it fits in one datagram.</summary>
    public const int MaxBytes = 1200;

    private const int InnerHeaderBytes = 8; // Every message inside starts with one (spec-v0 §3).
    private const int InitNoiseBytes = SymmetricState.PublicKeyBytes + SealingKey.TagBytes;

    /// <summary>The smallest <c>Sealed</c> packet: one message without a body.</summary>
    public const int MinSealedBytes = SealedHeaderBytes + InnerHeaderBytes + SealingKey.TagBytes;

    private const int InitHeaderBytes = 1 + 1 + KeyIdBytes; // kind, suite, key id

    public static bool TryReadInit(ReadOnlySpan<byte> datagram, out InitPacket init)
    {
        init = default;
        if (datagram.Length != InitHeaderBytes + InitNoiseBytes || datagram[0] != (byte)PacketKind.HandshakeInit)
            return false;
        init = new InitPacket(datagram[1], datagram.Slice(2, KeyIdBytes), datagram[InitHeaderBytes..]);
        return true;
    }

    public static bool TryReadSealed(ReadOnlySpan<byte> datagram, out SealedPacket packet)
    {
        packet = default;
        if (datagram.Length is < MinSealedBytes or > MaxBytes || datagram[0] != (byte)PacketKind.Sealed)
            return false;
        packet = new SealedPacket(
            BinaryPrimitives.ReadUInt32LittleEndian(datagram[1..]),
            BinaryPrimitives.ReadUInt64LittleEndian(datagram[(1 + sizeof(uint))..]),
            datagram[..SealedHeaderBytes],
            datagram[SealedHeaderBytes..]);
        return true;
    }

    public static byte[] Reply(ReadOnlySpan<byte> keyId, ReadOnlySpan<byte> noiseMessage) =>
        [(byte)PacketKind.HandshakeReply, .. keyId, .. noiseMessage];

    public static byte[] Refused(ReadOnlySpan<byte> keyId, RefusalReason reason) =>
        [(byte)PacketKind.Refused, .. keyId, (byte)reason];

    /// <summary>Writes the header of a <c>Sealed</c> packet, which is also its associated data.</summary>
    public static void WriteSealedHeader(uint sessionId, ulong counter, Span<byte> destination)
    {
        destination[0] = (byte)PacketKind.Sealed;
        BinaryPrimitives.WriteUInt32LittleEndian(destination[1..], sessionId);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[(1 + sizeof(uint))..], counter);
    }

    /// <summary>What both sides mix into the handshake, so that changing the suite or key id breaks it.</summary>
    public static byte[] Prologue(byte suite, ReadOnlySpan<byte> keyId) => [.. "umbrapen-v0"u8, suite, .. keyId];
}
