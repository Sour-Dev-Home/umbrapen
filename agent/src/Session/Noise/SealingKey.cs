using System.Buffers.Binary;
using NSec.Cryptography;

namespace Umbrapen.Session.Noise;

/// <summary>One direction's ChaCha20-Poly1305 key, with nonces made from a counter as Noise does it (§12.3).</summary>
internal sealed class SealingKey : IDisposable
{
    public const int KeyBytes = 32;
    public const int TagBytes = 16;
    private const int NonceBytes = 12;
    private const ulong ReservedCounter = ulong.MaxValue; // Noise §5.1

    private static readonly ChaCha20Poly1305 Aead = AeadAlgorithm.ChaCha20Poly1305;

    private readonly Key _key;

    internal SealingKey(ReadOnlySpan<byte> key) => _key = Key.Import(Aead, key, KeyBlobFormat.RawSymmetricKey);

    /// <summary>Writes the ciphertext and its tag. The caller never uses a counter twice.</summary>
    /// <param name="counter">Below 2^64 - 1, which Noise reserves; that one throws.</param>
    /// <param name="associatedData">Protected against changes, but not encrypted.</param>
    /// <param name="plaintext">What to encrypt.</param>
    /// <param name="destination">Exactly <see cref="TagBytes"/> longer than the plaintext.</param>
    public void Seal(
        ulong counter, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> plaintext, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(counter, ReservedCounter);
        Span<byte> nonce = stackalloc byte[NonceBytes];
        WriteNonce(counter, nonce);
        Aead.Encrypt(_key, nonce, associatedData, plaintext, destination);
    }

    /// <summary>False when anything was altered, or the input is too short to hold a tag.</summary>
    /// <param name="counter">The counter the message was sealed with.</param>
    /// <param name="associatedData">The same bytes as when sealing.</param>
    /// <param name="ciphertext">The ciphertext with its tag.</param>
    /// <param name="destination">Exactly <see cref="TagBytes"/> shorter than the ciphertext.</param>
    public bool TryOpen(
        ulong counter, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> ciphertext, Span<byte> destination)
    {
        if (ciphertext.Length < TagBytes || counter == ReservedCounter)
            return false;
        Span<byte> nonce = stackalloc byte[NonceBytes];
        WriteNonce(counter, nonce);
        return Aead.Decrypt(_key, nonce, associatedData, ciphertext, destination);
    }

    public void Dispose() => _key.Dispose();

    // Noise §12.3: 32 bits of zeros, then the counter in little-endian.
    private static void WriteNonce(ulong counter, Span<byte> nonce)
    {
        nonce[..sizeof(uint)].Clear();
        BinaryPrimitives.WriteUInt64LittleEndian(nonce[sizeof(uint)..], counter);
    }
}
