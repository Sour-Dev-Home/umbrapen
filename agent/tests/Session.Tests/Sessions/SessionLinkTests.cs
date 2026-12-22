using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

public sealed class SessionLinkTests : IDisposable
{
    private const long Ms = 1_000;
    private const long Now = 100_000 * Ms;
    private const ulong ClientAhead = 9_000_000_000;

    private readonly SecureChannel _client;
    private readonly SessionLink _link;

    public SessionLinkTests()
    {
        var psk = new byte[SealingKey.KeyBytes];
        var prologue = Datagram.Prologue(Datagram.Suite1, new byte[Datagram.KeyIdBytes]);
        using var client = new NoiseInitiator(prologue, psk);
        Assert.True(NoiseResponder.TryRespond(prologue, psk, client.Init([]), [], out var reply));
        Assert.True(client.TryFinish(reply.Message, out _, out var clientKeys));
        _client = SecureChannel.ForClient(7, clientKeys);
        _link = new SessionLink(SecureChannel.ForAgent(7, reply.Keys), Now);
    }

    public void Dispose()
    {
        _link.Dispose();
        _client.Dispose();
    }

    [Fact]
    public void A_message_for_the_owner_is_handed_over()
    {
        Assert.True(_link.TryReceive(FromClient(new Message.DeviceName(3, "iPad")), Now, out var message, out var reply));

        Assert.Equal(new Message.DeviceName(3, "iPad"), message);
        Assert.Null(reply);
    }

    [Fact]
    public void A_replayed_or_foreign_packet_is_refused()
    {
        var packet = FromClient(new Message.Bye(0, 1));

        Assert.True(_link.TryReceive(packet, Now, out _, out _));
        Assert.False(_link.TryReceive(packet, Now, out var message, out _));
        Assert.Null(message);
        Assert.False(_link.TryReceive([1, 2, 3], Now, out _, out _));
    }

    [Fact]
    public void A_ping_is_answered_and_not_handed_over()
    {
        Assert.True(_link.TryReceive(FromClient(new Message.Ping(0, 55)), Now, out var message, out var reply));

        Assert.Null(message);
        Assert.Equal(new Message.Pong(0, 55, (ulong)Now, (ulong)Now), AtClient(reply));
    }

    [Fact]
    public void The_mirroring_messages_are_not_handed_over()
    {
        var keys = (Agent: Enumerable.Repeat((byte)1, 32).ToArray(), Client: Enumerable.Repeat((byte)2, 32).ToArray());
        Message[] messages = [new Message.MirrorOffer(0, 7, keys.Agent, keys.Client), new Message.PictureShown(1, 0)];

        foreach (var sent in messages)
        {
            Assert.True(_link.TryReceive(FromClient(sent), Now, out var message, out var reply));
            Assert.Null(message);
            Assert.Null(reply);
        }
    }

    [Fact]
    public void A_message_that_cannot_be_read_keeps_the_session_but_is_not_handed_over()
    {
        Assert.True(_client.TrySeal([0, 0x7F, 8, 0, 0, 0, 0, 0], out var unknownType));

        Assert.True(_link.TryReceive(unknownType, Now + (2_900 * Ms), out var message, out var reply));

        Assert.Null(message);
        Assert.Null(reply);
        Assert.Equal(1, _link.UnreadableMessages);
        Assert.False(_link.MustEnd(Now + (5_900 * Ms)));
    }

    [Fact]
    public void Every_message_sent_gets_the_next_number()
    {
        Assert.Equal(new Message.Bye(0, 2), AtClient(_link.Send(seq => new Message.Bye(seq, 2))));
        Assert.Equal(new Message.Ping(1, (ulong)Now), AtClient(_link.DuePing(Now)));
        Assert.Equal(new Message.Bye(2, 2), AtClient(_link.Send(seq => new Message.Bye(seq, 2))));
    }

    [Fact]
    public void A_ping_is_due_at_once_and_then_every_second()
    {
        Assert.NotNull(_link.DuePing(Now));
        Assert.Null(_link.DuePing(Now + (999 * Ms)));
        Assert.NotNull(_link.DuePing(Now + (1_000 * Ms)));
        Assert.Null(_link.DuePing(Now + (1_001 * Ms)));
    }

    [Fact]
    public void After_3_s_without_a_valid_packet_the_session_must_end()
    {
        Assert.False(_link.MustEnd(Now + (3_000 * Ms)));
        Assert.True(_link.MustEnd(Now + (3_000 * Ms) + 1));

        Assert.True(_link.TryReceive(FromClient(new Message.Ping(0, 1)), Now + (2_000 * Ms), out _, out _));
        Assert.False(_link.TryReceive([3, 7, 0, 0, 0], Now + (4_000 * Ms), out _, out _));

        Assert.False(_link.MustEnd(Now + (5_000 * Ms)));
        Assert.True(_link.MustEnd(Now + (5_000 * Ms) + 1));
    }

    [Fact]
    public void Input_is_fresh_for_250_ms_once_the_clock_is_known()
    {
        var clientNow = (ulong)Now + ClientAhead;
        Assert.False(_link.IsFresh(clientNow, Now));

        var pong = new Message.Pong(0, (ulong)Now, clientNow, clientNow);
        Assert.True(_link.TryReceive(FromClient(pong), Now, out var message, out var reply));

        Assert.Null(message);
        Assert.Null(reply);
        Assert.True(_link.IsFresh(clientNow, Now + (250 * Ms)));
        Assert.False(_link.IsFresh(clientNow, Now + (250 * Ms) + 1));
    }

    [Fact]
    public void Input_from_the_future_is_not_fresh_beyond_250_ms()
    {
        var clientNow = (ulong)Now + ClientAhead;
        Assert.True(_link.TryReceive(FromClient(new Message.Pong(0, (ulong)Now, clientNow, clientNow)), Now, out _, out _));

        Assert.True(_link.IsFresh(clientNow + 250_000, Now));
        Assert.False(_link.IsFresh(clientNow + 250_001, Now));
    }

    [Fact]
    public void A_session_that_had_to_end_cannot_be_revived()
    {
        var late = Now + (10_000 * Ms);

        Assert.False(_link.TryReceive(FromClient(new Message.Ping(0, 1)), late, out _, out var reply));

        Assert.Null(reply);
        Assert.True(_link.MustEnd(late));
    }

    [Fact]
    public void Packets_without_a_usable_answer_keep_the_session_for_10_s_only()
    {
        for (var at = Now; at <= Now + (10_000 * Ms); at += 1_000 * Ms)
            Assert.True(_link.TryReceive(FromClient(new Message.Pong(0, 1, 1, 1)), at, out _, out _));

        Assert.False(_link.MustEnd(Now + (10_000 * Ms)));
        Assert.True(_link.MustEnd(Now + (10_000 * Ms) + 1));
    }

    [Fact]
    public void A_usable_answer_gives_the_session_another_10_s()
    {
        for (var at = Now; at <= Now + (30_000 * Ms); at += 2_000 * Ms)
            Assert.True(_link.TryReceive(FromClient(new Message.Pong(0, (ulong)at, 1, 1)), at, out _, out _));
    }

    private byte[] FromClient(Message message)
    {
        var bytes = new byte[Codec.MaxMessageBytes];
        Assert.True(_client.TrySeal(bytes.AsSpan(0, Codec.Encode(message, bytes)), out var datagram));
        return datagram;
    }

    private Message AtClient(byte[]? datagram)
    {
        Assert.NotNull(datagram);
        Assert.True(_client.TryOpen(datagram, out var bytes));
        Assert.True(Codec.TryDecode(bytes, out var message, out _));
        return message;
    }
}
