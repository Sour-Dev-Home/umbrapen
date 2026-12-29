using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

public sealed class SessionServerTests : IDisposable
{
    private const long Ms = 1_000;
    private static readonly byte[] IdA = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] IdB = [.. Enumerable.Repeat((byte)0xB, 16)];
    private static readonly byte[] KeyA = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly byte[] KeyB = [.. Enumerable.Repeat((byte)2, 32)];

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly TestClient _a = new(IdA, KeyA);
    private readonly TestClient _b = new(IdB, KeyB);

    public SessionServerTests()
    {
        _server = new SessionServer(_world, _world, _world, _world, _world);
        Assert.True(_world.TryAdd(IdA, KeyA, "A"));
        Assert.True(_world.TryAdd(IdB, KeyB, "B"));
    }

    public void Dispose()
    {
        _server.Dispose();
        _a.Dispose();
        _b.Dispose();
    }

    [Fact]
    public void A_paired_device_can_draw_once_its_clock_is_known()
    {
        _a.Shake(_server);
        _a.Send(_server, Frame);
        _a.Send(_server, seq => new Message.EstimateUpdate(seq, 1, 0.5f, float.NaN, float.NaN));
        var ping = Assert.IsType<Message.Ping>(Assert.Single(_a.Messages()));
        Assert.Empty(_world.Input);

        _world.Answer(_server, _a, ping);
        _a.Send(_server, Frame);
        _a.Send(_server, seq => new Message.ButtonEvent(seq, (ulong)_world.NowMicros, ButtonKind.DoubleTap, ButtonPhase.Ended));
        _a.Send(_server, seq => new Message.EstimateUpdate(seq, 1, 0.5f, float.NaN, float.NaN));

        Assert.Equal(["PenFrame", "ButtonEvent", "EstimateUpdate"], _world.Input);
    }

    [Fact]
    public void The_pen_is_told_how_old_a_frame_is_and_about_frames_that_were_too_old()
    {
        Activate(_a);
        var frame = _a.Seal(Frame);
        var late = _a.Seal(Frame);

        _world.NowMicros += 20 * Ms;
        _server.Receive(frame, _a);
        _world.NowMicros += 251 * Ms;
        _server.Receive(late, _a);

        Assert.Equal([20 * Ms], _world.Ages);
        Assert.Equal(1, _world.Skipped);
    }

    [Fact]
    public void Old_input_is_dropped()
    {
        Activate(_a);
        var frame = _a.Seal(Frame);
        var button = _a.Seal(seq => new Message.ButtonEvent(seq, (ulong)_world.NowMicros, ButtonKind.DoubleTap, ButtonPhase.Ended));

        _world.NowMicros += 251 * Ms;
        _server.Receive(frame, _a);
        _server.Receive(button, _a);

        Assert.Empty(_world.Input);
    }

    [Fact]
    public void Hello_is_answered_with_the_limits()
    {
        Activate(_a);

        _a.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 800, 600));

        var ack = Assert.IsType<Message.HelloAck>(Assert.Single(_a.Messages()));
        Assert.Equal((0, 240, 100, 250), (ack.Version, ack.MaxRateHz, ack.ContactTimeoutMs, ack.RangeTimeoutMs));
    }

    [Fact]
    public void After_the_end_of_the_program_nobody_gets_an_answer_or_a_code()
    {
        _a.Shake(_server);

        _server.Dispose();
        _a.Send(_server, Frame);
        _server.Receive(_b.Init, _b);

        Assert.Null(_server.Status.ConnectedKeyId);
        Assert.Empty(_a.Received);
        Assert.Empty(_b.Received);
        Assert.Throws<ObjectDisposedException>(_server.ShowPairingCode);
    }

    [Fact]
    public void An_unknown_device_or_a_wrong_key_gets_no_answer()
    {
        using var stranger = new TestClient([.. Enumerable.Repeat((byte)0xC, 16)], KeyA);
        using var wrongKey = new TestClient(IdA, KeyB);

        _server.Receive(stranger.Init, stranger);
        _server.Receive(wrongKey.Init, wrongKey);

        Assert.Empty(stranger.Received);
        Assert.Empty(wrongKey.Received);
    }

    [Fact]
    public void A_known_device_with_another_suite_is_told_to_update()
    {
        using var newer = new TestClient(IdA, KeyA, suite: 2);

        _server.Receive(newer.Init, newer);

        Assert.Equal(Datagram.Refused(IdA, RefusalReason.UpdateRequired), Assert.Single(newer.Received));
    }

    [Fact]
    public void A_repeated_handshake_gets_the_same_reply()
    {
        _server.Receive(_a.Init, _a);
        _server.Receive(_a.Init, _a);

        Assert.Equal(2, _a.Received.Count);
        Assert.Equal(_a.Received[0], _a.Received[1]);
    }

    [Fact]
    public void A_handshake_alone_takes_nothing_from_the_active_session()
    {
        Activate(_a);
        using var second = new TestClient(IdA, KeyA);

        second.Shake(_server);
        _a.Send(_server, Frame);

        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void The_same_device_takes_over_from_itself()
    {
        Activate(_a);
        using var second = new TestClient(IdA, KeyA);

        Activate(second);

        Assert.Equal(1, _world.Ends);
        _a.Send(_server, Frame);
        Assert.Empty(_world.Input);
        second.Send(_server, Frame);
        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void Another_device_is_told_that_the_pen_is_busy()
    {
        Activate(_a);

        _b.Shake(_server);
        _b.Send(_server, Frame);

        Assert.Equal((byte)ByeReason.Busy, Assert.IsType<Message.Bye>(Assert.Single(_b.Messages())).Reason);
        Assert.Equal(0, _world.Ends);
        _b.Send(_server, Frame);
        Assert.Empty(_b.Received);
        _a.Send(_server, Frame);
        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void Nobody_new_gets_the_pen_while_nobody_looks_after_the_port_and_the_next_packet_after_that_does()
    {
        var isWatched = true;
        _a.IsWatched = () => isWatched;
        _a.Shake(_server);

        isWatched = false;
        _a.Send(_server, Hello);
        Assert.Empty(_a.Received);
        Assert.Null(_server.Status.ConnectedKeyId);
        Assert.Equal(0, _server.Status.Sessions);

        // The iPad sends its Hello every 250 ms, on the same connection.
        isWatched = true;
        _a.Send(_server, Hello);
        Assert.Contains(_a.Messages(), message => message is Message.HelloAck);
        Assert.Equal(1, _server.Status.Sessions);
    }

    [Fact]
    public void A_running_session_stays_while_nobody_looks_after_the_port()
    {
        var isWatched = true;
        _a.IsWatched = _b.IsWatched = () => isWatched;
        using var second = new TestClient(IdA, KeyA) { IsWatched = () => isWatched };
        Activate(_a);

        isWatched = false;
        // Another iPad, and this one's key once more, which would take its place.
        _b.Shake(_server);
        _b.Send(_server, Frame);
        second.Shake(_server);
        second.Send(_server, Frame);

        Assert.Empty(_b.Received);
        Assert.Empty(second.Received);
        Assert.Equal(0, _world.Ends);
        _a.Send(_server, Frame);
        Assert.Equal(["PenFrame"], _world.Input);
    }

    /// <summary>One that was turned away as "busy" keeps its connection, and can shake hands on it again.</summary>
    [Fact]
    public void One_that_was_told_busy_does_not_get_the_pen_later_while_nobody_looks()
    {
        var isWatched = true;
        _b.IsWatched = () => isWatched;
        Activate(_a);
        _b.Shake(_server);
        _b.Send(_server, Frame);
        Assert.Equal((byte)ByeReason.Busy, Assert.IsType<Message.Bye>(Assert.Single(_b.Messages())).Reason);
        using var again = new TestClient(IdB, KeyB) { IsWatched = () => isWatched };
        again.Shake(_server);

        isWatched = false;
        _server.Disconnect(ByeReason.None);
        again.Send(_server, Hello);

        Assert.Empty(again.Received);
        Assert.Null(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void Nobody_is_asked_about_a_new_iPad_while_nobody_looks_after_the_port()
    {
        var isWatched = false;
        var code = _server.ShowPairingCode();
        using var iPad = new TestClient(code.KeyId, code.Secret) { IsWatched = () => isWatched };
        iPad.Shake(_server);

        iPad.Send(_server, seq => new Message.DeviceName(seq, "New"));
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);

        // The code isn't spent.
        isWatched = true;
        iPad.Send(_server, seq => new Message.DeviceName(seq, "New"));
        Assert.Equal(PairingStep.Question, _server.Status.Pairing);
    }

    [Theory]
    [InlineData("bye")]
    [InlineData("silence")]
    [InlineData("late packet")]
    [InlineData("disconnect")]
    [InlineData("remove")]
    [InlineData("dispose")]
    public void Every_end_lifts_the_pen_once_and_lets_another_device_in(string how)
    {
        Activate(_a);
        _a.Send(_server, Frame);
        var held = _a.Seal(Frame);
        _world.Input.Clear();

        switch (how)
        {
            case "bye":
                _a.Send(_server, seq => new Message.Bye(seq, 1));
                break;
            case "silence":
                _world.NowMicros += 3_001 * Ms;
                _server.Tick();
                break;
            case "late packet":
                _world.NowMicros += 3_001 * Ms;
                _server.Receive(held, _a);
                break;
            case "disconnect":
                _server.Disconnect(ByeReason.Paused);
                break;
            case "remove":
                _server.Remove(IdA);
                break;
            default:
                _server.Dispose();
                break;
        }

        Assert.Equal(1, _world.Ends);
        _server.Receive(held, _a);
        Assert.Empty(_world.Input);
        if (how == "dispose")
            return;
        // The jumps in time are also gaps in the ticks, after which the pen waits for ten of them.
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        Activate(_b);
        _b.Send(_server, Frame);
        Assert.Equal(["PenFrame"], _world.Input);
        Assert.Equal(1, _world.Ends);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_device_is_told_why_the_user_ended_its_session(bool remove)
    {
        var reason = remove ? ByeReason.DeviceRemoved : ByeReason.Paused;
        Activate(_a);

        if (remove)
            _server.Remove(IdA);
        else
            _server.Disconnect(ByeReason.Paused);

        Assert.Equal((byte)reason, Assert.IsType<Message.Bye>(Assert.Single(_a.Messages())).Reason);
    }

    [Fact]
    public void Removing_a_device_drops_its_handshakes_and_leaves_others_alone()
    {
        Activate(_b);
        _a.Shake(_server);

        _server.Remove(IdA);
        _a.Send(_server, Frame);

        Assert.Empty(_a.Received);
        Assert.Equal(0, _world.Ends);
        _b.Send(_server, Frame);
        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void Replies_go_to_where_the_last_valid_packet_came_from()
    {
        Activate(_a);
        var elsewhere = new Mailbox();
        var forger = new Mailbox();

        var forged = _a.Seal(Frame);
        forged[^1] ^= 1;
        _server.Receive(_a.Seal(seq => new Message.Ping(seq, 1)), elsewhere);
        _server.Receive(forged, forger);
        Assert.Empty(_world.Input);
        _world.NowMicros += 1_000 * Ms;
        _server.Tick();

        Assert.Equal(2, elsewhere.Count);
        Assert.Equal(0, forger.Count);
        Assert.Empty(_a.Received);
    }

    [Fact]
    public void A_tick_pings_every_second()
    {
        Activate(_a);

        _server.Tick();
        Assert.Empty(_a.Received);
        _world.NowMicros += 1_000 * Ms;
        _server.Tick();

        Assert.IsType<Message.Ping>(Assert.Single(_a.Messages()));
    }

    [Fact]
    public void Random_packets_do_no_harm()
    {
        Activate(_a);
        var random = new Random(20261221);
        for (var i = 0; i < 20_000; i++)
        {
            var bytes = new byte[random.Next(100)];
            random.NextBytes(bytes);
            if (bytes.Length > 0)
                bytes[0] = (byte)random.Next(6);
            _server.Receive(bytes, _b);
        }

        Assert.Empty(_b.Received);
        _a.Send(_server, Frame);
        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void The_pen_is_lifted_before_the_device_hears_about_the_end()
    {
        Activate(_a);
        var endsWhenSent = new List<int>();
        var watcher = new Mailbox { OnSend = () => endsWhenSent.Add(_world.Ends) };
        _server.Receive(_a.Seal(Frame), watcher);

        _server.Disconnect(ByeReason.Paused);

        Assert.Equal([1], endsWhenSent);
    }

    [Fact]
    public void A_client_that_never_answers_in_time_is_ended_after_10_s()
    {
        Activate(_a);
        for (var second = 1; second <= 10; second++)
        {
            _world.NowMicros += 1_000 * Ms;
            _a.Send(_server, seq => new Message.Ping(seq, 1));
        }

        Assert.Equal(0, _world.Ends);
        _world.NowMicros += 1;
        _server.Tick();

        Assert.Equal(1, _world.Ends);
    }

    [Fact]
    public void A_pen_that_fails_does_not_keep_the_session()
    {
        Activate(_a);
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(() => _server.Disconnect(ByeReason.Paused));
        _world.PenFails = false;

        Assert.IsType<Message.Bye>(Assert.Single(_a.Messages()));
        Activate(_b);
    }

    [Fact]
    public void Packets_that_nothing_can_use_are_counted()
    {
        Activate(_a);
        var used = _a.Seal(Frame);
        _server.Receive(used, _a);
        Assert.Equal(0, _server.DroppedPackets);

        _server.Receive(used, _a);
        _server.Receive([1, 2, 3], _a);
        using var stranger = new TestClient([.. Enumerable.Repeat((byte)0xC, 16)], KeyA);
        _server.Receive(stranger.Init, stranger);

        Assert.Equal(3, _server.DroppedPackets);
    }

    [Fact]
    public async Task Several_threads_take_turns()
    {
        Activate(_a);
        var packets = Enumerable.Range(0, 2_000).Select(_ => _a.Seal(Frame)).ToArray();
        var next = -1;

        // The pen fails the test when two calls overlap. Ending the session competes with the packets too.
        void Work()
        {
            for (var i = Interlocked.Increment(ref next); i < packets.Length; i = Interlocked.Increment(ref next))
            {
                if (i == packets.Length / 2)
                    _server.Disconnect(ByeReason.Paused);
                else
                    _server.Receive(packets[i], _a);
            }
        }

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(Work)));

        Assert.Equal(1, _world.Ends);
        Assert.NotEmpty(_world.Input);
    }

    private static Message.Hello Hello(uint seq) => new(seq, 0, 0, ClientKind.Native, 0, 100, 100);

    private Message Frame(uint seq) => _world.PenFrame(seq);

    private void Activate(TestClient client) => _world.Activate(_server, client);

    private sealed class Mailbox : IPeer
    {
        public int Count { get; private set; }

        public Action? OnSend { get; init; }

        public bool MayBeginSession => true;

        public void Send(byte[] datagram)
        {
            Count++;
            OnSend?.Invoke();
        }
    }
}
