using System.Text.Json.Nodes;
using NSec.Cryptography;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Tests.Envelope;

/// <summary>The whole session in docs/protocol/vectors/noise/session.json, from both ends.</summary>
public sealed class SessionVectorTests : IDisposable
{
    private static readonly JsonNode Vector =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "noise", "session.json")))!;

    private readonly NoiseInitiator _client =
        new(Hex("prologue"), Hex("psk"), PrivateKey("client_ephemeral"));

    public static TheoryData<string> SealedNames =>
        [.. Vector["sealed"]!.AsArray().Select(m => (string)m!["name"]!)];

    public static TheoryData<string> RejectedNames =>
        [.. Vector["rejected_by_agent"]!.AsArray().Select(m => (string)m!["name"]!)];

    private static uint SessionId => (uint)Vector["session_id"]!;

    public void Dispose() => _client.Dispose();

    [Fact]
    public void The_handshake_matches_byte_for_byte()
    {
        var datagram = Hex("handshake_init");
        Assert.True(Datagram.TryReadInit(datagram, out var init));
        Assert.Equal((byte)Vector["suite"]!, init.Suite);
        Assert.Equal(Hex("key_id"), init.KeyId.ToArray());
        Assert.Equal(Hex("prologue"), Datagram.Prologue(init.Suite, init.KeyId));
        Assert.Equal(_client.Init([]), init.NoiseMessage.ToArray());

        Assert.True(Handshake.TryAnswer(
            init, Hex("psk"), SessionId, () => PrivateKey("agent_ephemeral"), out var reply, out var channel));

        Assert.Equal(Hex("handshake_reply"), reply);
        Assert.Equal(SessionId, channel.SessionId);
        Assert.True(_client.TryFinish(reply.AsSpan(1 + Datagram.KeyIdBytes), out _, out var keys));
        Assert.Equal(Hex("handshake_hash"), keys.HandshakeHash.ToArray());
    }

    [Theory]
    [MemberData(nameof(SealedNames))]
    public void A_message_is_sealed_and_opened_as_documented(string name)
    {
        var message = Vector["sealed"]!.AsArray().Single(m => (string)m!["name"]! == name)!;
        var datagram = Convert.FromHexString((string)message["datagram"]!);
        var plaintext = Convert.FromHexString((string)message["plaintext"]!);
        var counter = ulong.Parse((string)message["counter"]!, System.Globalization.CultureInfo.InvariantCulture);
        var (agent, client) = Channels(counter);
        var (sender, receiver) = (string)message["from"]! == "client" ? (client, agent) : (agent, client);

        Assert.True(sender.TrySeal(plaintext, out var made));
        Assert.Equal(datagram, made);
        Assert.True(receiver.TryOpen(datagram, out var opened));
        Assert.Equal(plaintext, opened);
        Assert.False(sender.TryOpen(datagram, out _), "The sender opened its own packet");
    }

    [Theory]
    [MemberData(nameof(RejectedNames))]
    public void The_agent_rejects(string name)
    {
        var vector = Vector["rejected_by_agent"]!.AsArray().Single(m => (string)m!["name"]! == name)!;
        var (agent, client) = Channels(0);

        Assert.False(agent.TryOpen(Convert.FromHexString((string)vector["datagram"]!), out var message));

        Assert.Null(message);
        // And it changed nothing: an honest packet still opens.
        Assert.True(client.TrySeal(new byte[8], out var honest));
        Assert.True(agent.TryOpen(honest, out _));
    }

    private (SecureChannel Agent, SecureChannel Client) Channels(ulong firstCounter)
    {
        Assert.True(NoiseResponder.TryRespond(
            Hex("prologue"), Hex("psk"), _client.Init([]), BitConverter.GetBytes(SessionId),
            () => PrivateKey("agent_ephemeral"), out var reply));
        Assert.True(_client.TryFinish(reply.Message, out _, out var clientKeys));
        return (
            SecureChannel.ForAgent(SessionId, reply.Keys, firstCounter),
            SecureChannel.ForClient(SessionId, clientKeys, firstCounter));
    }

    private static byte[] Hex(string field) => Convert.FromHexString((string)Vector[field]!);

    private static Key PrivateKey(string field) =>
        Key.Import(KeyAgreementAlgorithm.X25519, Hex(field), KeyBlobFormat.RawPrivateKey);
}
