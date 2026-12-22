using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using NSec.Cryptography;
using Umbrapen.Session.Envelope;

namespace Umbrapen.Session.Tests.Envelope;

/// <summary>The picture connection's packets, with docs/protocol/vectors/noise/mirroring.json.</summary>
public class PictureChannelTests
{
    private static readonly JsonNode Vector =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "noise", "mirroring.json")))!;

    public static TheoryData<string> SealedNames => Names("sealed");

    public static TheoryData<string> SequenceNames => Names("sequences");

    public static TheoryData<string> SizeNames => Names("sizes");

    private static uint Mirroring => (uint)Vector["mirroring"]!;

    private static byte[] AgentKey => Convert.FromHexString((string)Vector["agent_key"]!);

    private static byte[] ClientKey => Convert.FromHexString((string)Vector["client_key"]!);

    [Theory]
    [MemberData(nameof(SealedNames))]
    public void A_packet_is_sealed_and_opened_as_documented(string name)
    {
        var vector = Entry("sealed", name);
        var datagram = Convert.FromHexString((string)vector["datagram"]!);
        var plaintext = Convert.FromHexString((string)vector["plaintext"]!);
        var counter = ulong.Parse((string)vector["counter"]!, CultureInfo.InvariantCulture);
        var fromAgent = (string)vector["from"]! == "agent";
        using var sender = Channel(fromAgent, counter);
        using var receiver = Channel(!fromAgent, counter);
        var made = new byte[datagram.Length];
        var opened = new byte[PictureChannel.MaxFromAgentBytes];

        Assert.True(sender.TrySeal(plaintext, made, out var sealedBytes));
        Assert.Equal(datagram, made[..sealedBytes]);
        Assert.True(receiver.TryOpen(datagram, opened, out var openedBytes));
        Assert.Equal(plaintext, opened[..openedBytes]);
    }

    [Theory]
    [MemberData(nameof(SequenceNames))]
    public void Packets_are_taken_only_unaltered_and_in_their_exact_order(string name)
    {
        var vector = Entry("sequences", name);
        using var receiver = Channel((string)vector["receiver"]! == "agent");
        var opened = new byte[PictureChannel.MaxFromAgentBytes];
        var packets = vector["packets"]!.AsArray();

        var accepted = packets.Select(p =>
            receiver.TryOpen(Convert.FromHexString((string)p!["datagram"]!), opened, out _)).ToArray();

        Assert.Equal(packets.Select(p => (bool)p!["accepted"]!), accepted);
    }

    [Theory]
    [MemberData(nameof(SizeNames))]
    public void A_packet_has_at_most_its_direction_s_size(string name)
    {
        var vector = Entry("sizes", name);
        var toAgent = (string)vector["receiver"]! == "agent";
        var packet = SealedOutsideTheChannel(toAgent ? ClientKey : AgentKey, (int)vector["plaintext_length"]!);
        using var receiver = Channel(toAgent);
        var opened = new byte[PictureChannel.MaxFromAgentBytes];

        Assert.Equal((bool)vector["accepted"]!, receiver.TryOpen(packet, opened, out _));
    }

    [Theory]
    [InlineData(true, 999_971)]
    [InlineData(false, 1_171)]
    public void Each_side_seals_no_more_than_its_direction_s_size(bool agent, int most)
    {
        using var channel = Channel(agent);
        var packet = new byte[PictureChannel.MaxFromAgentBytes + 1];

        Assert.True(channel.TrySeal(new byte[most], packet, out var length));
        Assert.Equal(most + PictureChannel.OverheadBytes, length);
        Assert.Throws<ArgumentException>(() => channel.TrySeal(new byte[most + 1], packet, out _));
        Assert.Throws<ArgumentException>(() => channel.TrySeal([], packet, out _));
        Assert.Throws<ArgumentException>(() => channel.TrySeal(new byte[8], new byte[36], out _));
    }

    [Fact]
    public void A_receive_buffer_that_could_be_too_small_is_a_mistake_of_the_caller()
    {
        using var agent = Channel(agent: true);
        using var client = Channel(agent: false);

        Assert.Throws<ArgumentException>(() => agent.TryOpen([], new byte[1_170], out _));
        Assert.Throws<ArgumentException>(() => client.TryOpen([], new byte[999_970], out _));
    }

    [Fact]
    public void Every_packet_gets_the_next_counter_and_they_stop_before_the_reserved_one()
    {
        using var channel = Channel(agent: true, ulong.MaxValue - 2);
        var packet = new byte[64];

        for (var expected = ulong.MaxValue - 2; expected < ulong.MaxValue; expected++)
        {
            Assert.True(channel.TrySeal([2], packet, out _));
            Assert.Equal(expected, BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(5)));
        }

        Assert.False(channel.TrySeal([2], packet, out var length));
        Assert.Equal(0, length);
        Assert.False(channel.TrySeal([2], packet, out _));
    }

    [Theory]
    [InlineData(31, 32)]
    [InlineData(32, 33)]
    public void Keys_of_the_wrong_size_are_refused(int agent, int client) =>
        Assert.Throws<ArgumentException>(() => PictureChannel.ForAgent(1, new byte[agent], new byte[client]));

    [Fact]
    public void One_key_for_both_directions_is_refused_without_naming_it()
    {
        var key = Enumerable.Repeat((byte)0xAB, 32).ToArray();

        var error = Assert.Throws<ArgumentException>(() => PictureChannel.ForAgent(1, key, key));

        Assert.DoesNotContain("AB", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_disposed_channel_cannot_be_used()
    {
        var channel = Channel(agent: true);

        channel.Dispose();
        channel.Dispose();

        Assert.Throws<ObjectDisposedException>(() => channel.TrySeal([2], new byte[64], out _));
        var packet = Convert.FromHexString((string)Vector["sealed"]![0]!["datagram"]!);
        Assert.Throws<ObjectDisposedException>(() => channel.TryOpen(packet, new byte[1_200], out _));
    }

    private static PictureChannel Channel(bool agent, ulong firstCounter = 0) => agent
        ? PictureChannel.ForAgent(Mirroring, AgentKey, ClientKey, firstCounter)
        : PictureChannel.ForClient(Mirroring, AgentKey, ClientKey, firstCounter);

    // A packet of any size with a true tag, so that only the size can be what is refused.
    private static byte[] SealedOutsideTheChannel(byte[] key, int plaintextBytes)
    {
        var aead = AeadAlgorithm.ChaCha20Poly1305;
        using var imported = Key.Import(aead, key, KeyBlobFormat.RawSymmetricKey);
        var packet = new byte[plaintextBytes + PictureChannel.OverheadBytes];
        packet[0] = 5;
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(1), Mirroring);
        aead.Encrypt(imported, new byte[12], packet.AsSpan(0, 13), new byte[plaintextBytes], packet.AsSpan(13));
        return packet;
    }

    private static TheoryData<string> Names(string list) =>
        [.. Vector[list]!.AsArray().Select(m => (string)m!["name"]!)];

    private static JsonNode Entry(string list, string name) =>
        Vector[list]!.AsArray().Single(m => (string)m!["name"]! == name)!;
}
