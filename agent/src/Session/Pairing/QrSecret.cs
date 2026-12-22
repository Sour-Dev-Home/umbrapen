namespace Umbrapen.Session.Pairing;

/// <summary>What the QR code carries besides the address. A class, so that printing it shows no key.</summary>
internal sealed class QrSecret(byte[] keyId, byte[] secret)
{
    public byte[] KeyId { get; } = keyId;

    public byte[] Secret { get; } = secret;
}
