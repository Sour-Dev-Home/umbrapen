using System.Buffers.Text;
using System.Security.Cryptography;

namespace Umbrapen.Session.Pairing;

/// <summary>
/// The text of the QR code (spec-v0 §5, "Pairing"): the client's address with the secret in its fragment. Whoever
/// reads it can pair, so it is never logged.
/// </summary>
internal static class PairingLink
{
    private const byte Version = 1;

    public static string Create(Uri client, QrSecret secret)
    {
        byte[] content = [Version, .. secret.KeyId, .. secret.Secret];
        try
        {
            return $"{client.AbsoluteUri}#{Base64Url.EncodeToString(content)}";
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }
}
