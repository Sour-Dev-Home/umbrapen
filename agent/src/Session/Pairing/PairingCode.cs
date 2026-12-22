using System.Security.Cryptography;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Pairing;

/// <summary>
/// The key id and secret behind one QR code (spec-v0 §5, "Pairing"). It works once, for 2 minutes. Not safe to use
/// from several threads: its owner takes turns, which is what makes spending it a single step.
/// </summary>
internal sealed class PairingCode(long createdUs) : IDisposable
{
    public const long LifetimeUs = 120_000_000;

    private readonly byte[] _keyId = RandomNumberGenerator.GetBytes(Datagram.KeyIdBytes);
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(SealingKey.KeyBytes);
    private PairingCodeState _state = PairingCodeState.Valid;

    public ReadOnlySpan<byte> KeyId => _keyId;

    /// <summary>For the QR code and the handshake. All zero once spent: check <see cref="StateOf"/> first.</summary>
    public ReadOnlySpan<byte> Secret => _secret;

    public PairingCodeState StateOf(ReadOnlySpan<byte> keyId, long nowUs) =>
        nowUs - createdUs <= LifetimeUs && keyId.SequenceEqual(_keyId) ? _state : PairingCodeState.None;

    /// <summary>The last moment at which the code still works, or null once it is used or gone.</summary>
    public long? ValidUntilUs => _state == PairingCodeState.Valid ? createdUs + LifetimeUs : null;

    /// <summary>Uses the code up and erases the secret. False when it was already used, or has expired.</summary>
    public bool TrySpend(long nowUs)
    {
        if (StateOf(_keyId, nowUs) != PairingCodeState.Valid)
            return false;
        End(PairingCodeState.Used);
        return true;
    }

    public void Dispose() => End(PairingCodeState.None);

    private void End(PairingCodeState state)
    {
        _state = state;
        CryptographicOperations.ZeroMemory(_secret);
    }
}
