using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>The server's limit on key exchanges, which cost real work under the pen's lock (spec-v0 §5).</summary>
public sealed class KeyExchangeLimitTests : IDisposable
{
    private const long Ms = World.Ms;
    private const int PerKeyBurst = 8;
    private const int OverallBurst = 40;

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly List<TestClient> _clients = [];

    public KeyExchangeLimitTests() => _server = new SessionServer(_world, _world, _world, _world, _world);

    public void Dispose()
    {
        _server.Dispose();
        foreach (var client in _clients)
            client.Dispose();
    }

    private static byte[] Id(int device) => [.. Enumerable.Repeat((byte)device, 16)];

    private static byte[] Key(int device) => [.. Enumerable.Repeat((byte)(device + 100), 32)];

    private void Pair(int device) => Assert.True(_world.TryAdd(Id(device), Key(device), $"{device}"));

    /// <summary>A new client of a paired device, or of one whose secret is wrong.</summary>
    private TestClient Client(int device, byte[]? key = null)
    {
        var client = new TestClient(Id(device), key ?? Key(device));
        _clients.Add(client);
        return client;
    }

    private bool Answered(byte[] init)
    {
        using var from = new TestClient(Id(0), Key(0));
        _server.Receive(init, from);
        return from.Received.Count == 1 && from.Received[0][0] == (byte)PacketKind.HandshakeReply;
    }

    private int CountAnswered(int device, int tries) =>
        Enumerable.Range(0, tries).Count(_ => Answered(Client(device).Init));

    [Fact]
    public void One_device_gets_a_burst_and_then_a_steady_rate()
    {
        Pair(1);
        Pair(2);

        Assert.Equal(PerKeyBurst, CountAnswered(1, 30));
        _world.NowMicros += 1_000 * Ms;

        Assert.Equal(4, CountAnswered(1, 30));
        Assert.Equal(1, CountAnswered(2, 1));
    }

    [Fact]
    public void All_devices_together_are_limited_too()
    {
        for (var device = 1; device <= 10; device++)
            Pair(device);

        var answered = Enumerable.Range(1, 10).Sum(device => CountAnswered(device, PerKeyBurst));
        Assert.Equal(OverallBurst, answered);
        _world.NowMicros += 100 * Ms;

        Assert.Equal(5, Enumerable.Range(1, 10).Sum(device => CountAnswered(device, PerKeyBurst)));
    }

    [Fact]
    public void Of_more_than_32_devices_the_one_unused_for_longest_is_forgotten()
    {
        for (var device = 1; device <= 33; device++)
            Pair(device);
        Assert.Equal(PerKeyBurst, CountAnswered(1, PerKeyBurst));
        for (var device = 2; device <= 33; device++)
        {
            _world.NowMicros++;
            Assert.Equal(1, CountAnswered(device, 1));
        }

        // Enough for all devices together, and too soon for one that is remembered as having used up its own.
        _world.NowMicros += 100 * Ms;

        Assert.Equal(1, CountAnswered(1, 1));
    }

    [Fact]
    public void Junk_costs_nothing_and_a_repeat_is_free()
    {
        Pair(1);
        for (var i = 0; i < 100; i++)
        {
            Assert.False(Answered(Client(1, Key(2)).Init)); // Wrong secret.
            Assert.False(Answered(Client(3).Init)); // Unknown key id.
        }

        var first = Client(1).Init;
        Assert.True(Answered(first));
        Assert.Equal(PerKeyBurst - 1, CountAnswered(1, 30));

        Assert.Equal(100, Enumerable.Range(0, 100).Count(_ => Answered(first)));
    }

    [Fact]
    public void An_active_session_is_never_charged()
    {
        Pair(1);
        var client = Client(1);
        _world.Activate(_server, client);
        CountAnswered(1, 30);

        for (var i = 0; i < 100; i++)
            client.Send(_server, _world.PenFrame);

        Assert.Equal(100, _world.Input.Count);
    }

    /// <summary>What a flood of one device's captured handshakes still does, and for how long.</summary>
    [Fact]
    public void Captured_handshakes_keep_their_device_out_only_while_the_flood_lasts()
    {
        Pair(1);
        Pair(2);
        // More than the server keeps replies for, so that each one costs a key exchange again.
        var captured = Enumerable.Range(0, 16).Select(_ => Client(1).Init).ToList();
        var next = 0;
        var real = Client(1).Init;

        // 4 s: 20 replays arrive before each of the real device's resends.
        for (var turn = 0; turn < 16; turn++)
        {
            for (var i = 0; i < 20; i++)
                Answered(captured[next++ % captured.Count]);
            Assert.False(Answered(real), $"Answered at turn {turn}");
            Assert.True(Answered(Client(2).Init), "Another device connects all the same");
            _world.NowMicros += 250 * Ms;
        }

        Assert.True(Answered(real), "Answered at the first resend after the flood");
    }

    [Fact]
    public async Task Handshakes_from_several_threads_share_one_limit()
    {
        Pair(1);
        var inits = Enumerable.Range(0, 200).Select(_ => Client(1).Init).ToList();
        var answered = 0;

        await Task.WhenAll(Enumerable.Range(0, 4).Select(thread => Task.Run(() =>
        {
            for (var i = thread; i < inits.Count; i += 4)
            {
                if (Answered(inits[i]))
                    Interlocked.Increment(ref answered);
            }
        })));

        Assert.Equal(PerKeyBurst, answered);
    }

    [Fact]
    public void A_peer_is_told_only_of_a_sealed_packet_that_was_accepted()
    {
        Pair(1);
        var peer = new Watching();
        var client = Client(1);

        _server.Receive(client.Init, peer);
        client.Finish(peer.Last!);
        Assert.Equal(0, peer.Count);
        var sealedPing = client.Seal(seq => new Message.Ping(seq, 1));
        _server.Receive(sealedPing, peer);
        _server.Receive(sealedPing, peer); // A replay.
        _server.Receive(client.Init, peer);

        Assert.Equal(1, peer.Count);
        _server.Receive(client.Seal(seq => new Message.Ping(seq, 2)), peer);
        Assert.Equal(2, peer.Count);
    }

    [Fact]
    public void A_pairing_device_counts_as_accepted_from_its_first_name()
    {
        var secret = _server.ShowPairingCode();
        var client = new TestClient(secret.KeyId, secret.Secret);
        _clients.Add(client);
        var peer = new Watching();
        _server.Receive(client.Init, peer);
        client.Finish(peer.Last!);

        _server.Receive(client.Seal(seq => new Message.DeviceName(seq, "iPad")), peer);
        Assert.Equal(1, peer.Count);
        _server.Receive(client.Seal(seq => new Message.DeviceName(seq, "iPad")), peer);

        Assert.Equal(2, peer.Count);
    }

    private sealed class Watching : IPeer
    {
        public int Count { get; private set; }

        public byte[]? Last { get; private set; }

        public bool MayBeginSession => true;

        public void Send(byte[] datagram) => Last ??= datagram;

        public void Accepted() => Count++;
    }
}
