using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>Which connections the server closes when a device is removed, and in which order.</summary>
public sealed class RemovedDeviceTests : IDisposable
{
    private static readonly byte[] IdA = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] IdB = [.. Enumerable.Repeat((byte)0xB, 16)];
    private static readonly byte[] KeyA = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly byte[] KeyB = [.. Enumerable.Repeat((byte)2, 32)];

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly List<string> _events = [];
    private readonly TestClient _a = new(IdA, KeyA);
    private readonly TestClient _b = new(IdB, KeyB);

    public RemovedDeviceTests()
    {
        _server = new SessionServer(_world, _world, _world, _world, _world);
        Assert.True(_world.TryAdd(IdA, KeyA, "A"));
        Assert.True(_world.TryAdd(IdB, KeyB, "B"));
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _a.Dispose();
        _b.Dispose();
    }

    [Fact]
    public void Both_connections_of_the_iPad_are_closed_and_the_one_of_another_stays()
    {
        var (older, newer, other) = (new Place(), new Place(), new Place());
        using var again = new TestClient(IdA, KeyA);
        Prove(_a, older);
        Prove(again, newer);
        // It is told that the pen is in use, and has proven itself all the same.
        Prove(_b, other);

        Remove(IdA);

        Assert.Equal((1, 1, 0), (older.Closes, newer.Closes, other.Closes));

        Remove(IdB);

        Assert.Equal((1, 1, 1), (older.Closes, newer.Closes, other.Closes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_pen_is_lifted_then_the_goodbye_goes_out_and_then_the_connection_closes(bool penFails)
    {
        var place = new Place();
        Prove(_a, place);
        _world.OnLift = () => _events.Add("lift");
        place.OnSend = () => _events.Add("goodbye");
        place.OnClose = () => _events.Add("close");
        _world.PenFails = penFails;

        var error = Record.Exception(() => Remove(IdA));

        Assert.Equal(penFails, error is InvalidOperationException);
        Assert.Equal(["lift", "goodbye", "close"], _events);
    }

    [Fact]
    public void Every_place_that_a_session_moved_through_is_closed()
    {
        var (first, second) = (new Place(), new Place());
        Prove(_a, first);
        _server.Receive(_a.Seal(seq => new Message.Ping(seq, 1)), second);

        Remove(IdA);

        Assert.Equal((1, 1), (first.Closes, second.Closes));
    }

    [Fact]
    public void A_connection_that_proves_itself_between_the_key_and_its_session_is_closed()
    {
        var place = new Place();
        Shake(_a, place);

        // The app deletes the key first. The handshake is older than that.
        _world.Devices.RemoveAll(d => d.KeyId.AsSpan().SequenceEqual(IdA));
        _server.Receive(_a.Seal(_world.PenFrame), place);
        Assert.Equal(1, place.Accepts);
        _server.Remove(IdA);

        Assert.Equal((1, 1), (_world.Ends, place.Closes));
    }

    // A regression test: it held before removals closed connections. It fails when a removal keeps the handshakes.
    [Fact]
    public void A_connection_that_would_prove_itself_after_the_removal_proves_nothing()
    {
        var place = new Place();
        Shake(_a, place);

        Remove(IdA);
        _server.Receive(_a.Seal(_world.PenFrame), place);

        // As a stranger's: the transport closes what stays unproven.
        Assert.Equal((0, 0), (place.Accepts, place.Closes));
        Assert.Null(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void Every_connection_that_proved_the_code_of_the_iPad_is_closed_too()
    {
        var (idle, first, last, other) = (new Place(), new Place(), new Place(), new Place());
        var secret = _server.ShowPairingCode();
        using var second = new TestClient([.. secret.KeyId], [.. secret.Secret]);
        using var client = new TestClient([.. secret.KeyId], [.. secret.Secret]);
        // It has the code, but never says a name.
        Prove(second, idle);
        Shake(client, first);
        _server.Receive(client.Seal(seq => new Message.DeviceName(seq, "iPad")), first);
        _server.AnswerPairing(_world.Question!, allow: true);
        client.Received.AddRange(first.Packets);
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        // The pairing moves to another connection for its last message.
        _server.Receive(client.Seal(seq => new Message.PairingKeyAck(seq, key.KeyId)), last);
        Assert.Equal(3, _world.Devices.Count);
        Prove(_b, other);

        Remove(key.KeyId.ToArray());

        Assert.Equal((1, 1, 1, 0), (idle.Closes, first.Closes, last.Closes, other.Closes));
    }

    [Fact]
    public void A_connection_that_proved_two_keys_closes_with_one_and_the_session_of_the_other_goes_on_elsewhere()
    {
        var (both, next) = (new Place(), new Place());
        Prove(_a, both);
        _server.Receive(_a.Seal(seq => new Message.Bye(seq, 1)), both);
        both.Packets.Clear();
        Shake(_b, both);
        _server.Receive(_b.Seal(seq => new Message.Ping(seq, 1)), both);
        _b.Received.AddRange(both.Packets);
        var ping = _b.Messages().OfType<Message.Ping>().Single();
        var ends = _world.Ends;

        Remove(IdA);

        Assert.Equal(1, both.Closes);
        var now = (ulong)_world.NowMicros;
        _server.Receive(_b.Seal(seq => new Message.Pong(seq, ping.SentUs, now, now)), next);
        _server.Receive(_b.Seal(_world.PenFrame), next);
        Assert.Equal(["PenFrame"], _world.Input);
        Assert.Equal((ends, 0), (_world.Ends, next.Closes));
    }

    [Fact]
    public void A_removal_during_a_pause_closes_the_connection()
    {
        var place = new Place();
        Prove(_a, place);
        _server.Pause();
        Assert.Equal(0, place.Closes);

        Remove(IdA);

        Assert.Equal(1, place.Closes);
    }

    [Fact]
    public void Nothing_is_taken_from_a_connection_that_is_closing()
    {
        var place = new Place();
        Prove(_a, place);
        Remove(IdA);
        place.Packets.Clear();

        // Also not with another key, whose session would then hold the pen on a connection that is going.
        _server.Receive(_b.Init, place);

        Assert.Empty(place.Packets);
    }

    [Fact]
    public void Connections_that_are_over_are_forgotten()
    {
        var (first, second) = (new Place(), new Place());
        Prove(_a, first);
        // The session moves away and back: still two connections.
        _server.Receive(_a.Seal(seq => new Message.Ping(seq, 1)), second);
        _server.Receive(_a.Seal(seq => new Message.Ping(seq, 1)), first);
        Assert.Equal(2, _server.Proofs);

        _server.Ended(second);
        Assert.Equal(1, _server.Proofs);
        _server.Ended(first);
        _server.Ended(first);
        Assert.Equal(0, _server.Proofs);

        Remove(IdA);
        Assert.Equal((0, 0), (first.Closes, second.Closes));
    }

    private void Prove(TestClient client, Place place)
    {
        Shake(client, place);
        _server.Receive(client.Seal(seq => new Message.Ping(seq, 1)), place);
        Assert.Equal(1, place.Accepts);
    }

    private void Shake(TestClient client, Place place)
    {
        _server.Receive(client.Init, place);
        client.Finish(place.Packets[^1]);
        place.Packets.Clear();
    }

    /// <summary>The app's order.</summary>
    private void Remove(byte[] keyId)
    {
        _server.Removing(keyId);
        _world.Devices.RemoveAll(d => d.KeyId.AsSpan().SequenceEqual(keyId));
        _server.Remove(keyId);
    }

    /// <summary>One connection, whoever uses it.</summary>
    private sealed class Place : IPeer
    {
        public List<byte[]> Packets { get; } = [];

        public int Accepts { get; private set; }

        public int Closes { get; private set; }

        public Action? OnSend { get; set; }

        public Action? OnClose { get; set; }

        public bool IsClosed => Closes > 0;

        public bool MayBeginSession => true;

        public void Send(byte[] datagram)
        {
            OnSend?.Invoke();
            Packets.Add(datagram);
        }

        public void Accepted() => Accepts++;

        public void Close()
        {
            OnClose?.Invoke();
            Closes++;
        }
    }
}
