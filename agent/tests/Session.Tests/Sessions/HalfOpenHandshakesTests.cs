using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

public sealed class HalfOpenHandshakesTests : IDisposable
{
    private const long Second = 1_000_000;
    private const long Now = 50 * Second;
    private static readonly byte[] Psk = new byte[SealingKey.KeyBytes];
    private static readonly byte[] KeyA = [.. Enumerable.Repeat((byte)0xA, Datagram.KeyIdBytes)];
    private static readonly byte[] KeyB = [.. Enumerable.Repeat((byte)0xB, Datagram.KeyIdBytes)];

    private readonly HalfOpenHandshakes _table = new();
    private uint _lastId;

    public void Dispose() => _table.Dispose();

    [Fact]
    public void A_repeat_gets_the_same_reply_and_anything_else_none()
    {
        var one = Add(KeyA, Now);
        var other = Answer(KeyA);

        Assert.True(_table.TryGetReply(one.Init, Now, out var reply));
        Assert.Same(one.Reply, reply);
        Assert.False(_table.TryGetReply(other.Init, Now, out _));
    }

    [Fact]
    public void A_handshake_lasts_5_s_and_a_repeat_does_not_extend_that()
    {
        var one = Add(KeyA, Now);

        Assert.True(_table.TryGetReply(one.Init, Now + (5 * Second), out _));
        Assert.True(_table.TryFind(one.Channel.SessionId, Now + (5 * Second), out var found));
        Assert.Same(one.Channel, found);

        Assert.False(_table.TryGetReply(one.Init, Now + (5 * Second) + 1, out _));
        Assert.False(_table.TryFind(one.Channel.SessionId, Now + (5 * Second) + 1, out _));
        AssertDisposed(one.Channel);
    }

    [Fact]
    public void An_expired_handshake_cannot_be_finished_when_nothing_else_came_since()
    {
        var one = Add(KeyA, Now);

        Assert.False(_table.TryFind(one.Channel.SessionId, Now + (5 * Second) + 1, out _));

        AssertDisposed(one.Channel);
    }

    [Fact]
    public void The_ninth_of_a_key_pushes_out_the_oldest_of_that_key_only()
    {
        var other = Add(KeyB, Now);
        var mine = Enumerable.Range(0, 9).Select(i => Add(KeyA, Now + i)).ToArray();

        Assert.False(_table.TryFind(mine[0].Channel.SessionId, Now + 9, out _));
        AssertDisposed(mine[0].Channel);
        Assert.All(mine.Skip(1).Append(other), h => Assert.True(_table.TryFind(h.Channel.SessionId, Now + 9, out _)));
    }

    [Fact]
    public void A_taken_channel_belongs_to_the_caller()
    {
        var one = Add(KeyA, Now);
        var two = Add(KeyA, Now);

        _table.Take(one.Channel);

        Assert.False(_table.TryFind(one.Channel.SessionId, Now, out _));
        Assert.False(_table.TryGetReply(one.Init, Now, out _));
        Assert.True(_table.TryFind(two.Channel.SessionId, Now, out _));
        _table.Dispose();
        Assert.True(one.Channel.TrySeal(new byte[8], out _));
        one.Channel.Dispose();
    }

    [Fact]
    public void Discarding_a_key_drops_all_its_handshakes_and_no_others()
    {
        var mine = new[] { Add(KeyA, Now), Add(KeyA, Now) };
        var other = Add(KeyB, Now);

        _table.Discard(KeyA);

        Assert.All(mine, h => AssertDisposed(h.Channel));
        Assert.All(mine, h => Assert.False(_table.TryFind(h.Channel.SessionId, Now, out _)));
        Assert.True(_table.TryFind(other.Channel.SessionId, Now, out _));
    }

    [Fact]
    public void Disposing_the_table_disposes_what_it_holds()
    {
        var one = Add(KeyA, Now);

        _table.Dispose();

        AssertDisposed(one.Channel);
    }

    private static void AssertDisposed(SecureChannel channel) =>
        Assert.Throws<ObjectDisposedException>(() => channel.TrySeal(new byte[8], out _));

    private Answered Add(byte[] keyId, long nowUs)
    {
        var answered = Answer(keyId);
        _table.Add(answered.Init, answered.Reply, answered.Channel, nowUs);
        return answered;
    }

    private Answered Answer(byte[] keyId)
    {
        using var client = new NoiseInitiator(Datagram.Prologue(Datagram.Suite1, keyId), Psk);
        byte[] datagram = [(byte)PacketKind.HandshakeInit, Datagram.Suite1, .. keyId, .. client.Init([])];
        Assert.True(Datagram.TryReadInit(datagram, out var init));
        Assert.True(Handshake.TryAnswer(init, Psk, ++_lastId, out var reply, out var channel));
        return new Answered(datagram, reply, channel);
    }

    private sealed record Answered(byte[] Init, byte[] Reply, SecureChannel Channel);
}
