using System.Security.Cryptography;

namespace Umbrapen.Session.Noise;

/// <summary>
/// Compiled into copies of the Session project alone, for the fuzzer (Dockerfile) and the attack test
/// (scripts/dev/attack-test.sh), which run on Linux. There this name hides .NET's own.
/// Noise's last step derives keys from no input. On Linux .NET 10.0.16 hands that to OpenSSL as a null pointer, which
/// OpenSSL 3.0.13 refuses, so no handshake would ever finish. On Windows, where the agent runs, it works. An empty piece
/// of real memory gives the same keys and is accepted. Nothing else differs from the code that ships.
/// </summary>
internal static class HKDF
{
    private static readonly byte[] Memory = new byte[1];

    public static void DeriveKey(
        HashAlgorithmName hash, ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<byte> salt,
        ReadOnlySpan<byte> info) =>
        System.Security.Cryptography.HKDF.DeriveKey(
            hash, input.IsEmpty ? Memory.AsSpan(0, 0) : input, output, salt, info);
}
