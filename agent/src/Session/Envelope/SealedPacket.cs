namespace Umbrapen.Session.Envelope;

/// <summary>A <c>Sealed</c> packet, not opened yet. It points into the received bytes.</summary>
internal readonly ref struct SealedPacket(
    uint sessionId, ulong counter, ReadOnlySpan<byte> header, ReadOnlySpan<byte> ciphertext)
{
    public uint SessionId { get; } = sessionId;

    public ulong Counter { get; } = counter;

    public ReadOnlySpan<byte> Header { get; } = header;

    public ReadOnlySpan<byte> Ciphertext { get; } = ciphertext;
}
