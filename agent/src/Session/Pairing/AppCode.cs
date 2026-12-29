using System.Buffers.Binary;
using System.Buffers.Text;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Pairing;

/// <summary>
/// The QR code's text for the iPad's app (spec-v0 §5, "The release's pairing code"). Whoever reads it can pair, so it is
/// never logged. It is bytes and never a string, because a string can't be erased.
/// </summary>
internal static class AppCode
{
    private const byte Version = 1;
    private const int KeyIdAt = 1;
    private const int SecretAt = KeyIdAt + Datagram.KeyIdBytes;
    private const int AddressAt = SecretAt + SealingKey.KeyBytes;
    private const int PortAt = AddressAt + 4;
    private const int ContentBytes = PortAt + sizeof(ushort);

    // spec-v0 §5: the app refuses an address that starts with 0, or with this or more.
    private const byte FirstMulticast = 224;

    private static ReadOnlySpan<byte> Word => "UMBRAPEN "u8;

    /// <summary>
    /// Lends the text, in ASCII, to <paramref name="draw"/> and erases it when that returns or throws, so nobody may
    /// keep the array. What <paramref name="draw"/> makes of it, and <paramref name="secret"/>, are the caller's to
    /// erase.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The app would refuse the code: the port isn't 1 to 65535, or the address isn't IPv4 or starts with 0 or with 224
    /// or more. Or the key id or the secret has another length. Nothing is drawn.
    /// </exception>
    public static T Draw<T>(IPAddress address, int port, QrSecret secret, Func<byte[], T> draw)
    {
        // An IPv4 address inside an IPv6 one is refused too: the PC listens on plain IPv4 only.
        if (address.AddressFamily != AddressFamily.InterNetwork
            || address.GetAddressBytes()[0] is 0 or >= FirstMulticast)
        {
            throw new ArgumentException("The app can't connect to this address.", nameof(address));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
        if (secret.KeyId.Length != Datagram.KeyIdBytes || secret.Secret.Length != SealingKey.KeyBytes)
            throw new ArgumentException("The key id or the secret has the wrong length.", nameof(secret));

        // Pinned, so that the garbage collector never moves it and leaves a copy behind.
        var text = GC.AllocateArray<byte>(Word.Length + Base64Url.GetEncodedLength(ContentBytes), pinned: true);
        try
        {
            Word.CopyTo(text);
            // Encoded where it lies, so that there is no second copy to erase.
            var content = text.AsSpan(Word.Length);
            content[0] = Version;
            secret.KeyId.CopyTo(content[KeyIdAt..]);
            secret.Secret.CopyTo(content[SecretAt..]);
            address.TryWriteBytes(content[AddressAt..], out _);
            BinaryPrimitives.WriteUInt16LittleEndian(content[PortAt..], (ushort)port);
            Base64Url.TryEncodeToUtf8InPlace(content, ContentBytes, out _);
            return draw(text);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(text);
        }
    }
}
