using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Envelope;

/// <summary>The agent's answer to a <c>HandshakeInit</c>, from packet to encrypted channel.</summary>
internal static class Handshake
{
    /// <summary>
    /// False when the sender doesn't know the secret. The caller picks the secret by the packet's key id, and compares
    /// repeats before calling: every call makes new keys. The first packet can be a replay, so the channel proves
    /// nothing until it has opened a message. The caller checks the suite first, to answer an old one with
    /// <see cref="RefusalReason.UpdateRequired"/>, and disposes a channel that it drops.
    /// </summary>
    public static bool TryAnswer(
        in InitPacket init, ReadOnlySpan<byte> psk, uint sessionId,
        [NotNullWhen(true)] out byte[]? reply, [NotNullWhen(true)] out SecureChannel? channel,
        Func<bool>? mayExchange = null) =>
        TryAnswer(
            init, psk, sessionId, static () => Key.Create(KeyAgreementAlgorithm.X25519), out reply, out channel,
            mayExchange);

    // The tests pass the fixed key of a shared vector.
    internal static bool TryAnswer(
        in InitPacket init, ReadOnlySpan<byte> psk, uint sessionId, Func<Key> createEphemeral,
        [NotNullWhen(true)] out byte[]? reply, [NotNullWhen(true)] out SecureChannel? channel,
        Func<bool>? mayExchange = null)
    {
        reply = null;
        channel = null;
        if (init.Suite != Datagram.Suite1)
            return false;

        Span<byte> payload = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, sessionId);
        var prologue = Datagram.Prologue(init.Suite, init.KeyId);
        if (!NoiseResponder.TryRespond(
            prologue, psk, init.NoiseMessage, payload, createEphemeral, out var noise, mayExchange))
        {
            return false;
        }

        reply = Datagram.Reply(init.KeyId, noise.Message);
        channel = SecureChannel.ForAgent(sessionId, noise.Keys);
        return true;
    }
}
