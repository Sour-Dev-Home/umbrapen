using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;

namespace Umbrapen.Session.Noise;

/// <summary>
/// The client's side of <c>Noise_NNpsk0_25519_ChaChaPoly_SHA256</c>. The agent never uses it: it is here to test the
/// agent's side.
/// </summary>
internal sealed class NoiseInitiator : IDisposable
{
    private readonly SymmetricState _state;
    private readonly Key _ephemeral;

    public NoiseInitiator(ReadOnlySpan<byte> prologue, ReadOnlySpan<byte> psk, Key? ephemeral = null)
    {
        _state = new SymmetricState(prologue, psk);
        _ephemeral = ephemeral ?? Key.Create(KeyAgreementAlgorithm.X25519);
    }

    /// <summary>The first message. Call it once.</summary>
    public byte[] Init(ReadOnlySpan<byte> payload)
    {
        var message = new byte[SymmetricState.PublicKeyBytes + payload.Length + SealingKey.TagBytes];
        var publicKey = _ephemeral.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        publicKey.CopyTo(message, 0);
        _state.MixEphemeral(publicKey);
        _state.EncryptAndHash(payload, message.AsSpan(SymmetricState.PublicKeyBytes));
        return message;
    }

    /// <summary>Reads the reply. After a refusal the handshake is over.</summary>
    public bool TryFinish(
        ReadOnlySpan<byte> reply, [NotNullWhen(true)] out byte[]? payload, [NotNullWhen(true)] out NoiseKeys? keys)
    {
        payload = null;
        keys = null;
        if (reply.Length < SymmetricState.PublicKeyBytes + SealingKey.TagBytes)
            return false;

        var theirs = reply[..SymmetricState.PublicKeyBytes];
        var ciphertext = reply[SymmetricState.PublicKeyBytes..];
        _state.MixEphemeral(theirs);
        var opened = new byte[ciphertext.Length - SealingKey.TagBytes];
        if (!_state.TryMixSharedSecret(_ephemeral, theirs) || !_state.TryDecryptAndHash(ciphertext, opened))
            return false;

        payload = opened;
        keys = _state.Split();
        return true;
    }

    public void Dispose()
    {
        _state.Dispose();
        _ephemeral.Dispose();
    }
}
