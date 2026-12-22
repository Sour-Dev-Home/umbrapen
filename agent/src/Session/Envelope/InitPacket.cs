namespace Umbrapen.Session.Envelope;

/// <summary>A <c>HandshakeInit</c> packet. It points into the received bytes.</summary>
internal readonly ref struct InitPacket(byte suite, ReadOnlySpan<byte> keyId, ReadOnlySpan<byte> noiseMessage)
{
    public byte Suite { get; } = suite;

    public ReadOnlySpan<byte> KeyId { get; } = keyId;

    public ReadOnlySpan<byte> NoiseMessage { get; } = noiseMessage;
}
