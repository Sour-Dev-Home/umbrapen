using System.Text.Json.Nodes;
using NSec.Cryptography;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Tests.Noise;

public class NoiseHandshakeTests
{
    private static readonly byte[] Prologue = [1, 2, 3];
    private static readonly byte[] Psk = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
    private static readonly byte[] SessionId = [9, 8, 7, 6];

    [Fact]
    public void Both_sides_match_the_published_vector()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "noise", "cacophony-nnpsk0.json");
        var vector = JsonNode.Parse(File.ReadAllText(path))!;
        var prologue = Hex(vector["init_prologue"]);
        var psk = Hex(vector["init_psks"]![0]);
        var messages = vector["messages"]!.AsArray()
            .Select(m => (Payload: Hex(m!["payload"]), Ciphertext: Hex(m["ciphertext"]))).ToArray();
        Assert.Equal(6, messages.Length);

        using var initiator = new NoiseInitiator(prologue, psk, PrivateKey(vector["init_ephemeral"]));
        var init = initiator.Init(messages[0].Payload);
        Assert.Equal(messages[0].Ciphertext, init);

        Assert.True(NoiseResponder.TryRespond(
            prologue, psk, init, messages[1].Payload, () => PrivateKey(vector["resp_ephemeral"]), out var reply));
        Assert.Equal(messages[0].Payload, reply.InitPayload);
        Assert.Equal(messages[1].Ciphertext, reply.Message);

        Assert.True(initiator.TryFinish(reply.Message, out var payload, out var keys));
        Assert.Equal(messages[1].Payload, payload);
        Assert.Equal(Hex(vector["handshake_hash"]), keys.HandshakeHash.ToArray());
        Assert.Equal(Hex(vector["handshake_hash"]), reply.Keys.HandshakeHash.ToArray());

        // The rest alternate between the two directions, each with its own counter.
        for (var i = 2; i < messages.Length; i++)
        {
            var fromInitiator = i % 2 == 0;
            var counter = (ulong)((i / 2) - 1);
            var (sender, receiver) = fromInitiator
                ? (keys.FromInitiator, reply.Keys.FromInitiator)
                : (reply.Keys.FromResponder, keys.FromResponder);
            Assert.Equal(messages[i].Ciphertext, Seal(sender, counter, [], messages[i].Payload));
            Assert.Equal(messages[i].Payload, Open(receiver, counter, [], messages[i].Ciphertext));
        }
    }

    [Fact]
    public void Two_handshakes_with_the_same_secret_share_no_key()
    {
        var (first, _) = Handshake();
        var (second, _) = Handshake();

        Assert.NotEqual(first.HandshakeHash.ToArray(), second.HandshakeHash.ToArray());
        Assert.Null(Open(second.FromInitiator, 0, [], Seal(first.FromInitiator, 0, [], [1])));
    }

    [Fact]
    public void The_two_directions_have_different_keys()
    {
        var (keys, _) = Handshake();

        Assert.Null(Open(keys.FromResponder, 0, [], Seal(keys.FromInitiator, 0, [], [1])));
    }

    [Fact]
    public void A_different_secret_or_prologue_is_refused()
    {
        using var initiator = new NoiseInitiator(Prologue, Psk);
        var init = initiator.Init([]);

        Assert.False(NoiseResponder.TryRespond(Prologue, Changed(Psk, 0), init, SessionId, out _));
        Assert.False(NoiseResponder.TryRespond(Changed(Prologue, 0), Psk, init, SessionId, out _));
        Assert.True(NoiseResponder.TryRespond(Prologue, Psk, init, SessionId, out _));
    }

    [Fact]
    public void Changing_any_byte_of_the_first_message_is_refused()
    {
        using var initiator = new NoiseInitiator(Prologue, Psk);
        var init = initiator.Init([5, 5]);

        for (var i = 0; i < init.Length; i++)
            Assert.False(NoiseResponder.TryRespond(Prologue, Psk, Changed(init, i), SessionId, out _), $"Byte {i}");
    }

    [Fact]
    public void Changing_any_byte_of_the_reply_is_refused()
    {
        var length = SymmetricState.PublicKeyBytes + SessionId.Length + SealingKey.TagBytes;
        for (var i = 0; i < length; i++)
        {
            using var initiator = new NoiseInitiator(Prologue, Psk);
            Assert.True(NoiseResponder.TryRespond(Prologue, Psk, initiator.Init([]), SessionId, out var reply));
            Assert.Equal(length, reply.Message.Length);
            Assert.False(initiator.TryFinish(Changed(reply.Message, i), out _, out _), $"Byte {i}");
        }
    }

    [Fact]
    public void A_first_message_of_any_wrong_length_is_refused()
    {
        using var initiator = new NoiseInitiator(Prologue, Psk);
        var init = initiator.Init([]);

        for (var length = 0; length < init.Length; length++)
            Assert.False(NoiseResponder.TryRespond(Prologue, Psk, init.AsSpan(0, length), SessionId, out _));
        Assert.False(NoiseResponder.TryRespond(Prologue, Psk, [.. init, 0], SessionId, out _));
    }

    [Fact]
    public void A_first_message_longer_than_Noise_allows_is_refused()
    {
        Assert.True(NoiseResponder.TryRespond(Prologue, Psk, InitWith(65_535), SessionId, out _));
        Assert.False(NoiseResponder.TryRespond(Prologue, Psk, InitWith(65_536), SessionId, out _));

        static byte[] InitWith(int length)
        {
            using var initiator = new NoiseInitiator(Prologue, Psk);
            return initiator.Init(new byte[length - SymmetricState.PublicKeyBytes - SealingKey.TagBytes]);
        }
    }

    // Points of low order make the shared secret all zeros, whoever holds the other key. The first is a control: an
    // ordinary key (the curve's base point) sealed the same way is accepted.
    [Theory]
    [InlineData(true, "0900000000000000000000000000000000000000000000000000000000000000")]
    [InlineData(false, "0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData(false, "0000000000000000000000000000000000000000000000000000000000000080")]
    [InlineData(false, "0100000000000000000000000000000000000000000000000000000000000000")]
    [InlineData(false, "e0eb7a7c3b41b8ae1656e3faf19fc46ada098deb9c32b1fd866205165f49b800")]
    [InlineData(false, "5f9c95bca3508c24b1d0b1559c83ef5b04445cc4581c8e86d8224eddd09f1157")]
    [InlineData(false, "ecffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f")]
    [InlineData(false, "edffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f")]
    [InlineData(false, "eeffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff7f")]
    public void A_public_key_that_gives_no_secret_is_refused(bool accepted, string point)
    {
        // Someone who knows the secret can seal a message with such a key, so the tag alone doesn't stop it.
        var publicKey = Convert.FromHexString(point);
        using var state = new SymmetricState(Prologue, Psk);
        state.MixEphemeral(publicKey);
        var tag = new byte[SealingKey.TagBytes];
        state.EncryptAndHash([], tag);

        Assert.Equal(accepted, NoiseResponder.TryRespond(Prologue, Psk, [.. publicKey, .. tag], SessionId, out _));
    }

    [Fact]
    public void The_counter_that_Noise_reserves_is_never_used()
    {
        var (keys, _) = Handshake();
        var last = Seal(keys.FromInitiator, ulong.MaxValue - 1, [], [1]);
        Assert.Equal([1], Open(keys.FromInitiator, ulong.MaxValue - 1, [], last));

        Assert.Throws<ArgumentOutOfRangeException>(() => Seal(keys.FromInitiator, ulong.MaxValue, [], [1]));
        Assert.False(keys.FromInitiator.TryOpen(ulong.MaxValue, [], last, new byte[1]));
    }

    [Fact]
    public void Disposing_a_reply_destroys_its_keys()
    {
        using var initiator = new NoiseInitiator(Prologue, Psk);
        Assert.True(NoiseResponder.TryRespond(Prologue, Psk, initiator.Init([]), SessionId, out var reply));

        reply.Dispose();

        Assert.Throws<ObjectDisposedException>(() => Seal(reply.Keys.FromInitiator, 0, [], [1]));
        Assert.Throws<ObjectDisposedException>(() => Seal(reply.Keys.FromResponder, 0, [], [1]));
    }

    [Fact]
    public void Random_bytes_are_refused_without_an_exception()
    {
        var random = new Random(20261221);
        for (var i = 0; i < 2_000; i++)
        {
            var bytes = new byte[random.Next(200)];
            random.NextBytes(bytes);
            Assert.False(NoiseResponder.TryRespond(Prologue, Psk, bytes, SessionId, out _));
        }
    }

    [Fact]
    public void A_sealed_message_opens_only_as_it_was_sealed()
    {
        var (keys, _) = Handshake();
        var sealedMessage = Seal(keys.FromInitiator, 7, [1, 2], [3, 4, 5]);

        Assert.Equal([3, 4, 5], Open(keys.FromInitiator, 7, [1, 2], sealedMessage));
        Assert.Null(Open(keys.FromInitiator, 8, [1, 2], sealedMessage));
        Assert.Null(Open(keys.FromInitiator, 7, [1, 3], sealedMessage));
        for (var i = 0; i < sealedMessage.Length; i++)
            Assert.Null(Open(keys.FromInitiator, 7, [1, 2], Changed(sealedMessage, i)));
        Assert.False(keys.FromInitiator.TryOpen(7, [1, 2], sealedMessage.AsSpan(0, 15), []));
    }

    private static (NoiseKeys Initiator, NoiseKeys Responder) Handshake()
    {
        using var initiator = new NoiseInitiator(Prologue, Psk);
        Assert.True(NoiseResponder.TryRespond(Prologue, Psk, initiator.Init([]), SessionId, out var reply));
        Assert.True(initiator.TryFinish(reply.Message, out var payload, out var keys));
        Assert.Equal(SessionId, payload);
        return (keys, reply.Keys);
    }

    private static byte[] Seal(SealingKey key, ulong counter, byte[] associatedData, byte[] plaintext)
    {
        var ciphertext = new byte[plaintext.Length + SealingKey.TagBytes];
        key.Seal(counter, associatedData, plaintext, ciphertext);
        return ciphertext;
    }

    private static byte[]? Open(SealingKey key, ulong counter, byte[] associatedData, byte[] ciphertext)
    {
        var plaintext = new byte[ciphertext.Length - SealingKey.TagBytes];
        return key.TryOpen(counter, associatedData, ciphertext, plaintext) ? plaintext : null;
    }

    private static byte[] Changed(byte[] bytes, int index)
    {
        var copy = bytes.ToArray();
        copy[index] ^= 1;
        return copy;
    }

    private static byte[] Hex(JsonNode? node) => Convert.FromHexString((string)node!);

    private static Key PrivateKey(JsonNode? node) =>
        Key.Import(KeyAgreementAlgorithm.X25519, Hex(node), KeyBlobFormat.RawPrivateKey);
}
