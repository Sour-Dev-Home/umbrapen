using System.Buffers.Binary;
using System.Collections.Concurrent;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Tests.Envelope;

public class SecureChannelTests
{
    private const uint SessionId = 77;
    private static readonly byte[] KeyId = new byte[Datagram.KeyIdBytes];
    private static readonly byte[] Psk = new byte[SealingKey.KeyBytes];
    private static readonly byte[] Message = [1, 2, 3, 4, 5, 6, 7, 8];

    [Fact]
    public void A_replayed_packet_opens_once()
    {
        var (agent, client) = Channels();
        var packet = Seal(client);

        Assert.True(agent.TryOpen(packet, out _));
        Assert.False(agent.TryOpen(packet, out _));
    }

    [Fact]
    public void Packets_may_arrive_out_of_order_within_the_window()
    {
        var (agent, client) = Channels();
        var packets = Enumerable.Range(0, 65).Select(_ => Seal(client)).ToArray();

        Assert.True(agent.TryOpen(packets[64], out _));
        Assert.True(agent.TryOpen(packets[1], out _));
        Assert.False(agent.TryOpen(packets[0], out _), "64 below the highest is too old");
    }

    [Fact]
    public void A_forged_huge_counter_changes_nothing()
    {
        var (agent, client) = Channels();
        var early = Seal(client);
        var forged = Seal(client);
        BinaryPrimitives.WriteUInt64LittleEndian(forged.AsSpan(5), ulong.MaxValue - 1);

        Assert.False(agent.TryOpen(forged, out _));

        Assert.True(agent.TryOpen(early, out _));
    }

    [Fact]
    public void Changing_any_byte_is_rejected()
    {
        var (agent, client) = Channels();
        var packet = Seal(client);

        for (var i = 0; i < packet.Length; i++)
        {
            packet[i] ^= 0x10;
            Assert.False(agent.TryOpen(packet, out _), $"Byte {i}");
            packet[i] ^= 0x10;
        }

        Assert.True(agent.TryOpen(packet, out _));
    }

    [Fact]
    public void No_counter_is_used_twice_from_several_threads()
    {
        var (_, client) = Channels();
        var counters = new ConcurrentBag<ulong>();

        Parallel.For(0, 2_000, new ParallelOptions { MaxDegreeOfParallelism = 4 }, _ =>
            counters.Add(BinaryPrimitives.ReadUInt64LittleEndian(Seal(client).AsSpan(5))));

        Assert.Equal(2_000, counters.Distinct().Count());
        Assert.Equal(1_999ul, counters.Max());
    }

    [Fact]
    public void Sealing_stops_when_the_counters_run_out()
    {
        var (_, client) = Channels(firstCounter: ulong.MaxValue - 1);

        Assert.True(client.TrySeal(Message, out _));
        Assert.False(client.TrySeal(Message, out var datagram));
        Assert.Null(datagram);
        Assert.False(client.TrySeal(Message, out _));
    }

    [Fact]
    public void A_message_that_does_not_fit_in_a_datagram_is_a_mistake_of_the_caller()
    {
        var (agent, client) = Channels();
        var most = Datagram.MaxBytes - Datagram.SealedHeaderBytes - SealingKey.TagBytes;

        Assert.True(client.TrySeal(new byte[most], out var largest));
        Assert.Equal(Datagram.MaxBytes, largest.Length);
        Assert.True(agent.TryOpen(largest, out _));
        Assert.Throws<ArgumentException>(() => client.TrySeal(new byte[most + 1], out _));
        Assert.Throws<ArgumentException>(() => client.TrySeal(new byte[7], out _));
    }

    [Fact]
    public void Random_packets_are_rejected_without_an_exception()
    {
        var (agent, client) = Channels();
        var random = new Random(20261221);
        for (var i = 0; i < 20_000; i++)
        {
            var bytes = new byte[random.Next(1_300)];
            random.NextBytes(bytes);
            if (bytes.Length > 0)
                bytes[0] = (byte)random.Next(6);
            Assert.False(agent.TryOpen(bytes, out _));
            // The odds that random bytes hold a valid tag are nil, so this only looks for exceptions.
            if (Datagram.TryReadInit(bytes, out var init))
                Assert.False(Handshake.TryAnswer(init, Psk, SessionId, out _, out _));
        }

        Assert.True(agent.TryOpen(Seal(client), out _));
    }

    [Fact]
    public void Random_packets_that_look_right_are_rejected_without_an_exception()
    {
        var (agent, client) = Channels();
        var random = new Random(20261221);
        for (var i = 0; i < 20_000; i++)
        {
            // The right kind and session id, so these reach the window and the decryption.
            var bytes = new byte[random.Next(Datagram.MinSealedBytes, Datagram.MaxBytes + 1)];
            random.NextBytes(bytes);
            var counter = random.Next(2) == 0 ? (ulong)random.Next(100) : (ulong)random.NextInt64(long.MinValue, 0);
            Datagram.WriteSealedHeader(SessionId, counter, bytes);
            Assert.False(agent.TryOpen(bytes, out _));
        }

        for (var i = 0; i < 1_000; i++)
        {
            var init = InitPacket();
            init[random.Next(2 + Datagram.KeyIdBytes, init.Length)] ^= (byte)random.Next(1, 256);
            Assert.True(Datagram.TryReadInit(init, out var read));
            Assert.False(Handshake.TryAnswer(read, Psk, SessionId, out _, out _));
        }

        Assert.True(agent.TryOpen(Seal(client), out _));
    }

    [Fact]
    public void A_packet_opens_once_even_when_several_threads_try()
    {
        const int threads = 4;
        var (agent, client) = Channels();
        var packets = Enumerable.Range(0, 5_000).Select(_ => Seal(client)).ToArray();
        var opened = new int[packets.Length];
        using var together = new Barrier(threads);

        var workers = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
        {
            for (var i = 0; i < packets.Length; i++)
            {
                together.SignalAndWait();
                if (agent.TryOpen(packets[i], out var _))
                    Interlocked.Increment(ref opened[i]);
            }
        })).ToArray();
        Array.ForEach(workers, w => w.Start());
        Array.ForEach(workers, w => w.Join());

        Assert.All(opened, count => Assert.Equal(1, count));
    }

    [Fact]
    public void An_init_packet_has_exactly_one_length_and_kind()
    {
        var packet = InitPacket();
        Assert.True(Datagram.TryReadInit(packet, out _));

        Assert.False(Datagram.TryReadInit([.. packet, 0], out _));
        Assert.False(Datagram.TryReadInit(packet.AsSpan(0, packet.Length - 1), out _));
        Assert.False(Datagram.TryReadInit([], out _));
        packet[0] = (byte)PacketKind.Sealed;
        Assert.False(Datagram.TryReadInit(packet, out _));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(17)]
    public void Changing_the_suite_or_key_id_breaks_the_handshake(int index)
    {
        var packet = InitPacket();
        packet[index] ^= 1;

        Assert.True(Datagram.TryReadInit(packet, out var init));
        Assert.False(Handshake.TryAnswer(init, Psk, SessionId, out var reply, out var channel));
        Assert.Null(reply);
        Assert.Null(channel);
    }

    [Fact]
    public void A_refusal_names_the_key_and_the_reason() =>
        Assert.Equal([4, .. KeyId, 2], Datagram.Refused(KeyId, RefusalReason.CodeAlreadyUsed));

    [Fact]
    public void A_disposed_channel_cannot_be_used()
    {
        var (agent, client) = Channels();
        var packet = Seal(client);

        agent.Dispose();
        agent.Dispose();

        Assert.Throws<ObjectDisposedException>(() => agent.TryOpen(packet, out _));
        Assert.Throws<ObjectDisposedException>(() => agent.TrySeal(Message, out _));
    }

    private static byte[] InitPacket()
    {
        using var client = new NoiseInitiator(Datagram.Prologue(Datagram.Suite1, KeyId), Psk);
        return [(byte)PacketKind.HandshakeInit, Datagram.Suite1, .. KeyId, .. client.Init([])];
    }

    private static (SecureChannel Agent, SecureChannel Client) Channels(ulong firstCounter = 0)
    {
        var prologue = Datagram.Prologue(Datagram.Suite1, KeyId);
        using var client = new NoiseInitiator(prologue, Psk);
        Assert.True(NoiseResponder.TryRespond(prologue, Psk, client.Init([]), [], out var reply));
        Assert.True(client.TryFinish(reply.Message, out _, out var clientKeys));
        return (
            SecureChannel.ForAgent(SessionId, reply.Keys, firstCounter),
            SecureChannel.ForClient(SessionId, clientKeys, firstCounter));
    }

    private static byte[] Seal(SecureChannel channel)
    {
        Assert.True(channel.TrySeal(Message, out var datagram));
        return datagram;
    }
}
