using NSec.Cryptography;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Fuzz;

/// <summary>
/// The first packet of a handshake (spec-v0 §5): as anyone can send it, as a client with the secret does, and as someone
/// who has the secret but no honest public key.
/// </summary>
internal static class HandshakeTarget
{
    public const byte Stranger = 0;
    public const byte Client = 1;
    public const byte ChosenKey = 2;
    public const byte Changed = 3;
    private const int Ways = 4;

    private const uint SessionId = 0x0102_0304;

    private static readonly byte[] Secret = [.. Enumerable.Repeat((byte)0x33, 32)];

    public static void Run(ReadOnlySpan<byte> input)
    {
        var script = new Script(input);
        var way = script.U8() % Ways;
        if (way == Stranger)
        {
            Refuse(script.Bytes());
            return;
        }

        var suite = script.U8();
        var keyId = script.Exactly(16);
        var key = script.Exactly(32);
        var payload = script.Bytes();
        if (way == ChosenKey)
        {
            AnswerChosenKey(suite, keyId, key, payload);
            return;
        }

        using var client = new NoiseInitiator(
            Datagram.Prologue(suite, keyId), Secret,
            Key.Import(KeyAgreementAlgorithm.X25519, key, KeyBlobFormat.RawPrivateKey));
        byte[] packet = [1, suite, .. keyId, .. client.Init(payload)];
        if (way == Changed)
        {
            // Everything counts but the first byte, which is no part of the handshake.
            packet[1 + (int)(script.U64() % (ulong)(packet.Length - 1))] ^= (byte)Math.Max(script.U8(), (byte)1);
            Refuse(packet);
        }
        else if (payload.Length == 0)
        {
            Answer(packet, suite, client);
        }
        else
        {
            AnswerPayload(suite, keyId, packet.AsSpan(18), payload, client);
        }
    }

    /// <summary>No answer, no channel, and no key exchange, which costs real work.</summary>
    private static void Refuse(ReadOnlySpan<byte> packet)
    {
        var isInit = Datagram.TryReadInit(packet, out var init);
        Assert.Equal(packet.Length == 66 && packet[0] == 1, isInit, "HandshakeInit");
        if (!isInit)
            return;
        var asked = false;
        var isAnswered = Handshake.TryAnswer(
            init, Secret, SessionId, out var reply, out var channel, () => asked = true);
        Assert.False(isAnswered || asked, "Answered a packet that wasn't made with the secret");
        Assert.True(reply is null && channel is null, "Something is left after a refusal");
    }

    private static void Answer(byte[] packet, byte suite, NoiseInitiator client)
    {
        Assert.True(Datagram.TryReadInit(packet, out var init), "A right packet can't be read");
        Assert.False(
            Handshake.TryAnswer(init, Secret, SessionId, out _, out _, () => false), "Answered although it may not");
        var isAnswered = Handshake.TryAnswer(init, Secret, SessionId, out var reply, out var channel);
        Assert.Equal(suite == 1, isAnswered, "Only suite 1 gets an answer");
        if (!isAnswered)
            return;

        using (channel)
        {
            Assert.True(reply!.Length == 69 && reply[0] == 2, "HandshakeReply");
            Assert.Bytes(packet.AsSpan(2, 16), reply.AsSpan(1, 16), "Key id");
            Assert.True(client.TryFinish(reply.AsSpan(17), out var sessionId, out var keys), "The client can't finish");
            Assert.Equal(SessionId, BitConverter.ToUInt32(sessionId), "Session id");
            using var theirs = SecureChannel.ForClient(SessionId, keys);
            byte[] message = [0, 0x20, 16, 0, .. new byte[12]];
            Assert.True(theirs.TrySeal(message, out var sealedByClient) && channel!.TryOpen(sealedByClient, out _));
            Assert.True(channel.TrySeal(message, out var sealedByAgent) && theirs.TryOpen(sealedByAgent, out _));
        }
    }

    /// <summary>Noise allows a payload here. A client sends none, so only the handshake itself reads it.</summary>
    private static void AnswerPayload(
        byte suite, byte[] keyId, ReadOnlySpan<byte> init, byte[] payload, NoiseInitiator client)
    {
        Assert.True(
            NoiseResponder.TryRespond(Datagram.Prologue(suite, keyId), Secret, init, [1, 2, 3, 4], out var reply),
            "Refused a right message");
        using (reply)
        {
            Assert.Bytes(payload, reply.InitPayload, "Payload");
            Assert.True(client.TryFinish(reply.Message, out _, out var keys), "The client can't finish");
            using (keys)
                Assert.Bytes(reply.Keys.HandshakeHash, keys.HandshakeHash, "Handshake hash");
        }
    }

    private static void AnswerChosenKey(byte suite, byte[] keyId, byte[] publicKey, byte[] payload)
    {
        var prologue = Datagram.Prologue(suite, keyId);
        var init = new byte[32 + payload.Length + 16];
        publicKey.CopyTo(init, 0);
        using (var state = new SymmetricState(prologue, Secret))
        {
            state.MixEphemeral(publicKey);
            state.EncryptAndHash(payload, init.AsSpan(32));
        }

        var isAnswered = NoiseResponder.TryRespond(prologue, Secret, init, [1, 2, 3, 4], out var reply);
        using (reply)
        {
            Assert.Equal(isAnswered, reply is not null, "Answered without a reply, or the other way round");
            // 0 and 1 are points of a small order: with them everyone would know the "shared" secret. There are more such
            // points, which nothing here checks.
            var isSmall = publicKey[0] <= 1 && !publicKey.AsSpan(1).ContainsAnyExcept((byte)0);
            Assert.False(isSmall && isAnswered, "Answered a public key that gives no secret");
            Assert.True(reply is null || reply.Message.Length == 52, "Reply size");
        }
    }
}
