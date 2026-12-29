using System.Diagnostics;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>
/// Where the limits come from. Not part of a normal run: build in Release, then run
/// <c>Umbrapen.Network.Tests -explicit only -showLiveOutput</c>.
/// </summary>
public sealed class HandshakeCostTests(ITestOutputHelper output)
{
    private const int Warmup = 200;
    private const int Rounds = 2000;

    [Fact(Explicit = true)]
    public void What_one_packet_costs_under_the_servers_lock()
    {
        var id = new byte[16];
        var key = new byte[32];
        var world = new World();
        Assert.True(world.TryAdd(id, key, "iPad"));
        using var server = new SessionServer(world, world, world, world, world);
        var sink = new Sink();

        // A second passes before each one, so that the limit on key exchanges never refuses it.
        Measure("answered handshake", server, sink, _ => Init(id, key), () => world.NowMicros += 1_000 * World.Ms);
        Measure("refused by the limit", server, sink, _ => Init(id, key));
        Measure("bad tag, known key id", server, sink, _ => Init(id, new byte[32].Select(_ => (byte)7).ToArray()));
        Measure("unknown key id", server, sink, i => Init([.. BitConverter.GetBytes(i + 1), .. new byte[12]], key));
        world.NowMicros += 10_000 * World.Ms;
        var repeat = Init(id, key);
        Measure("repeated handshake", server, sink, _ => repeat);

        world.NowMicros += 10_000 * World.Ms;
        using var client = new TestClient(id, key);
        world.Activate(server, client);
        Measure("sealed ping", server, client, _ => client.Seal(seq => new Message.Ping(seq, 1)));
        var replayed = client.Seal(seq => new Message.Ping(seq, 1));
        server.Receive(replayed, client);
        Measure("replayed sealed packet", server, client, _ => replayed);
        var forged = new byte[1200];
        replayed.AsSpan(0, 13).CopyTo(forged);
        forged[12] = 1; // A counter far ahead, so that the tag is checked.
        Measure("forged sealed packet, largest", server, client, _ => forged);
    }

    private static byte[] Init(byte[] keyId, byte[] key)
    {
        using var client = new TestClient(keyId, key);
        return client.Init;
    }

    private void Measure(
        string name, SessionServer server, IPeer from, Func<int, byte[]> create, Action? before = null)
    {
        var packets = Enumerable.Range(0, Warmup + Rounds).Select(create).ToList();
        var ticks = new long[Rounds];
        for (var i = 0; i < packets.Count; i++)
        {
            before?.Invoke();
            var start = Stopwatch.GetTimestamp();
            server.Receive(packets[i], from);
            if (i >= Warmup)
                ticks[i - Warmup] = Stopwatch.GetTimestamp() - start;
        }

        Array.Sort(ticks);
        double Us(long t) => t * 1_000_000.0 / Stopwatch.Frequency;
        output.WriteLine(
            $"{name}: median {Us(ticks[Rounds / 2]):F1} us, p99 {Us(ticks[Rounds * 99 / 100]):F1} us");
    }

    private sealed class Sink : IPeer
    {
        public bool MayBeginSession => true;

        public void Send(byte[] datagram)
        {
        }
    }
}
