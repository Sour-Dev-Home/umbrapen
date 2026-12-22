using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;
using IncrementalHash = System.Security.Cryptography.IncrementalHash;

namespace Umbrapen.Session.Noise;

/// <summary>
/// Noise's SymmetricState and the parts of its HandshakeState that both sides share, for
/// <c>Noise_NNpsk0_25519_ChaChaPoly_SHA256</c> only. The names are those of the Noise specification, §5.
/// </summary>
internal sealed class SymmetricState : IDisposable
{
    public const int PublicKeyBytes = 32;
    private const int HashBytes = 32;

    private static readonly byte[] ProtocolName = Encoding.ASCII.GetBytes("Noise_NNpsk0_25519_ChaChaPoly_SHA256");

    private readonly byte[] _chainingKey;
    private readonly byte[] _hash;
    private SealingKey? _key;
    private ulong _nonce;

    /// <summary>Starts a handshake: the protocol name, the prologue, then the <c>psk</c> token.</summary>
    public SymmetricState(ReadOnlySpan<byte> prologue, ReadOnlySpan<byte> psk)
    {
        if (psk.Length != SealingKey.KeyBytes)
            throw new ArgumentException("A pre-shared key is 32 bytes.", nameof(psk));

        // The name is longer than a hash, so Noise starts from its hash.
        _hash = SHA256.HashData(ProtocolName);
        _chainingKey = [.. _hash];
        MixHash(prologue);
        MixKeyAndHash(psk);
    }

    /// <summary>The <c>e</c> token. In a handshake with a pre-shared key it also changes the key (§9.2).</summary>
    public void MixEphemeral(ReadOnlySpan<byte> publicKey)
    {
        MixHash(publicKey);
        MixKey(publicKey);
    }

    /// <summary>The <c>ee</c> token. False for a public key that gives no secret, which only an attacker sends.</summary>
    public bool TryMixSharedSecret(Key ours, ReadOnlySpan<byte> theirs)
    {
        if (!PublicKey.TryImport(KeyAgreementAlgorithm.X25519, theirs, KeyBlobFormat.RawPublicKey, out var publicKey))
            return false;
        // Noise feeds the raw secret to its own HKDF, so it has to leave the library once.
        var exportableOnce = new SharedSecretCreationParameters
        {
            ExportPolicy = KeyExportPolicies.AllowPlaintextArchiving,
        };
        using var secret = KeyAgreementAlgorithm.X25519.Agree(ours, publicKey!, exportableOnce);
        if (secret is null)
            return false;
        var bytes = secret.Export(SharedSecretBlobFormat.RawSharedSecret);
        MixKey(bytes);
        CryptographicOperations.ZeroMemory(bytes);
        return true;
    }

    public void EncryptAndHash(ReadOnlySpan<byte> plaintext, Span<byte> destination)
    {
        _key!.Seal(_nonce++, _hash, plaintext, destination);
        MixHash(destination);
    }

    public bool TryDecryptAndHash(ReadOnlySpan<byte> ciphertext, Span<byte> destination)
    {
        if (!_key!.TryOpen(_nonce, _hash, ciphertext, destination))
            return false;
        _nonce++;
        MixHash(ciphertext);
        return true;
    }

    public NoiseKeys Split()
    {
        Span<byte> output = stackalloc byte[2 * SealingKey.KeyBytes];
        Hkdf([], output);
        var keys = new NoiseKeys(
            new SealingKey(output[..SealingKey.KeyBytes]), new SealingKey(output[SealingKey.KeyBytes..]), [.. _hash]);
        CryptographicOperations.ZeroMemory(output);
        return keys;
    }

    public void Dispose()
    {
        _key?.Dispose();
        CryptographicOperations.ZeroMemory(_chainingKey);
    }

    private void MixHash(ReadOnlySpan<byte> data)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(_hash);
        sha.AppendData(data);
        sha.GetHashAndReset(_hash);
    }

    private void MixKey(ReadOnlySpan<byte> input)
    {
        Span<byte> output = stackalloc byte[HashBytes + SealingKey.KeyBytes];
        Hkdf(input, output);
        output[..HashBytes].CopyTo(_chainingKey);
        SetKey(output[HashBytes..]);
        CryptographicOperations.ZeroMemory(output);
    }

    private void MixKeyAndHash(ReadOnlySpan<byte> input)
    {
        Span<byte> output = stackalloc byte[(2 * HashBytes) + SealingKey.KeyBytes];
        Hkdf(input, output);
        output[..HashBytes].CopyTo(_chainingKey);
        MixHash(output.Slice(HashBytes, HashBytes));
        SetKey(output[(2 * HashBytes)..]);
        CryptographicOperations.ZeroMemory(output);
    }

    private void SetKey(ReadOnlySpan<byte> key)
    {
        _key?.Dispose();
        _key = new SealingKey(key);
        _nonce = 0;
    }

    // Noise's HKDF (§4.3) is RFC 5869 with the chaining key as the salt and no info.
    private void Hkdf(ReadOnlySpan<byte> input, Span<byte> output) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, input, output, _chainingKey, []);
}
