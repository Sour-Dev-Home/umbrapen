using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;

namespace Umbrapen.Session.Noise;

/// <summary>The agent's side of <c>Noise_NNpsk0_25519_ChaChaPoly_SHA256</c>.</summary>
internal static class NoiseResponder
{
    private const int MaxMessageBytes = 65_535; // Noise §3

    /// <summary>
    /// Answers a first message. False when it wasn't made with this prologue and key; it never throws because of the
    /// message, and keeps nothing after a refusal.
    /// </summary>
    public static bool TryRespond(
        ReadOnlySpan<byte> prologue, ReadOnlySpan<byte> psk, ReadOnlySpan<byte> init, ReadOnlySpan<byte> replyPayload,
        [NotNullWhen(true)] out NoiseReply? reply) =>
        TryRespond(prologue, psk, init, replyPayload, static () => Key.Create(KeyAgreementAlgorithm.X25519), out reply);

    // The tests pass the fixed key of a published vector. mayExchange is asked once the tag has proven the sender and
    // before the key exchange; false refuses the message.
    internal static bool TryRespond(
        ReadOnlySpan<byte> prologue, ReadOnlySpan<byte> psk, ReadOnlySpan<byte> init, ReadOnlySpan<byte> replyPayload,
        Func<Key> createEphemeral, [NotNullWhen(true)] out NoiseReply? reply, Func<bool>? mayExchange = null)
    {
        reply = null;
        // Checked before anything is reserved for the message.
        if (init.Length is < SymmetricState.PublicKeyBytes + SealingKey.TagBytes or > MaxMessageBytes)
            return false;

        using var state = new SymmetricState(prologue, psk);
        var theirs = init[..SymmetricState.PublicKeyBytes];
        var ciphertext = init[SymmetricState.PublicKeyBytes..];
        state.MixEphemeral(theirs);
        // The tag proves that the sender knows the secret, so it comes before the costly key exchange.
        var initPayload = new byte[ciphertext.Length - SealingKey.TagBytes];
        if (!state.TryDecryptAndHash(ciphertext, initPayload) || mayExchange?.Invoke() == false)
            return false;

        using var ephemeral = createEphemeral();
        var ours = ephemeral.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        state.MixEphemeral(ours);
        if (!state.TryMixSharedSecret(ephemeral, theirs))
            return false;

        var message = new byte[SymmetricState.PublicKeyBytes + replyPayload.Length + SealingKey.TagBytes];
        ours.CopyTo(message, 0);
        state.EncryptAndHash(replyPayload, message.AsSpan(SymmetricState.PublicKeyBytes));
        reply = new NoiseReply(initPayload, message, state.Split());
        return true;
    }
}
