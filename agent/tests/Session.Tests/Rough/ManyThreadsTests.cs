#if DEBUG
using System.Collections.Concurrent;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// Everything that can happen to the server at once, each on a thread of its own: two iPads that draw, a device that
/// pairs, ticks, pauses, removals, locks, another display, mirroring and the end of the program. No thread waits for
/// ever, no two calls reach the pen at once, and the pen is up at the end.
/// </summary>
public sealed class ManyThreadsTests : IDisposable
{
    private const long Ms = RoughAgent.Ms;
    private const int Turns = 3_000;

    // Only a thread that is stuck needs it: all of them together take about a second.
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    private static readonly PenRegion Region = new(0, 0, 1920, 1080);
    private static readonly MirrorScope Screen = new(new MonitorPlace("one", Region, 0), Region);
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)0xB, 16)];

    private readonly RoughAgent _agent = new(Region);
    private readonly ConcurrentQueue<string> _errors = new();

    // One for each 10 ms of the clock.
    private int _turn;
    private int _iPadsTurn;
    private volatile bool _isOver;
    private volatile bool _isOtherScreen;
    private bool _isStuck;

    public ManyThreadsTests()
    {
        _agent.Pair(Id, Key);
        _agent.Pair(OtherId, Key);
        _agent.Server.EnableMirroring<NoPictures>(
            _ => throw new InvalidOperationException("No pictures here."),
            () => _isOtherScreen ? null : Screen, signSaysSeen: null);
    }

    private SessionServer Server => _agent.Server;

    public static TheoryData<int> Seeds => LongRun.Seeds(4);

    // Not when a thread is stuck: this one would be too, and the test would never say so.
    public void Dispose()
    {
        if (!_isStuck)
            _agent.Dispose();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Everything_at_once_leaves_no_thread_waiting_and_the_pen_up(int seed)
    {
        var drawn = 0L;
        (string Name, Action<Random> Work)[] all =
        [
            ("iPad", random => Draw(Id, random, setsPace: true)),
            ("other iPad", random => Draw(OtherId, random, setsPace: false)),
            ("ticks", Tick),
            ("pause", random => Again(random, 400, () =>
            {
                Server.Pause();
                Server.Resume();
            })),
            ("disconnect", random => Again(random, 300, () => Server.Disconnect(ByeReason.Finished))),
            ("remove", random => Again(random, 500, () => Remove(random.Next(2) == 0 ? Id : OtherId))),
            ("lock", random => Again(random, 700, () => LockFor(random))),
            ("display", random => Again(random, 100, () =>
            {
                _isOtherScreen = !_isOtherScreen;
                Server.ScreenChanged();
            })),
            ("pair", random => Again(random, 300, () => PairGuest(random))),
            ("mirror", random => Again(random, 100, () => Mirror(random))),
            ("window", random => Again(random, 5, () =>
            {
                _ = (Server.Status, Server.MirrorState, Server.IsMirroring, Server.IsPenBusy);
                _agent.Pen.Choose(PenSettings.Default with { Feel = (PenFeel)random.Next(3) });
            })),
        ];
        var threads = all.Select((one, i) => new Thread(() => Guard(one.Name, one.Work, new Random(seed + (1_000 * i))))
        {
            IsBackground = true,
            Name = one.Name,
        }).ToList();

        threads.ForEach(thread => thread.Start());
        // The program quits in the middle of it all.
        var ends = new Thread(() => Guard("end", _ =>
        {
            // Longer when the threads met so that the pen hardly ever got to draw.
            for (var turn = Turns; turn < 20 * Turns && (drawn = _agent.Paper.Contacts) <= 50; turn += 100)
                WaitForTurn(turn);
            Server.Dispose();
            WaitForTurn(Volatile.Read(ref _turn) + 200);
            _isOver = true;
        }, new Random(seed)))
        { IsBackground = true, Name = "end" };
        ends.Start();
        threads.Add(ends);

        var until = DateTime.UtcNow + Patience;
        var stuck = threads.Where(thread => !thread.Join(Left(until))).Select(thread => thread.Name).ToList();
        (_isOver, _isStuck) = (true, stuck.Count > 0);

        Assert.Empty(_errors);
        Assert.True(!_isStuck, $"Still waiting: {string.Join(", ", stuck)}");
        Assert.Null(_agent.Paper.Mistake);
        Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact);
        Assert.Null(Server.Status.ConnectedKeyId);
        Assert.False(Server.IsMirroring);
        Assert.True(drawn > 50, $"Only {drawn} touches, so little was tested");
    }

    private static TimeSpan Left(DateTime until) =>
        until - DateTime.UtcNow is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero;

    private void Guard(string name, Action<Random> work, Random random)
    {
        try
        {
            work(random);
        }
#pragma warning disable CA1031 // The test names it.
        catch (Exception error)
#pragma warning restore CA1031
        {
            _errors.Enqueue($"{name}: {error}");
            _isOver = true;
        }
    }

    // Turns and not time: however busy the PC is, each thread gets about its share.
    private void Again(Random random, int everyTurns, Action action)
    {
        while (!_isOver)
        {
            action();
            WaitForTurn(Volatile.Read(ref _turn) + random.Next(1, 2 * everyTurns));
        }
    }

    private void WaitForTurn(int turn)
    {
        var wait = default(SpinWait);
        while (!_isOver && Volatile.Read(ref _turn) < turn)
            wait.SpinOnce(sleep1Threshold: -1);
    }

    private void Tick(Random random)
    {
        for (var turn = 1; !_isOver; turn++)
        {
            _agent.Advance(10 * Ms);
            Volatile.Write(ref _turn, turn);
            _agent.Pen.Tick();
            if (turn % 10 == 0)
                Server.Tick();
            // The iPad's thread is never far behind the clock, however busy the PC is.
            var wait = default(SpinWait);
            while (!_isOver && Volatile.Read(ref _iPadsTurn) < turn - 2)
                wait.SpinOnce(sleep1Threshold: -1);
        }

        // As in the program: the pen's ticks go on until the end.
        _agent.Pen.Tick();
    }

    private void Remove(byte[] keyId)
    {
        Server.Removing(keyId);
        _agent.Forget(keyId);
        Server.Remove(keyId);
        // The user pairs it again.
        _agent.Pair(keyId, Key);
    }

    private void LockFor(Random random)
    {
        switch (random.Next(3))
        {
            case 0:
                Server.SessionChanged();
                break;
            case 1:
                Server.Suspending();
                Server.Resumed();
                break;
            default:
                _agent.IsOpen = false;
                WaitForTurn(Volatile.Read(ref _turn) + random.Next(1, 30));
                _agent.IsOpen = true;
                break;
        }
    }

    private void PairGuest(Random random)
    {
        QrSecret secret;
        try
        {
            secret = Server.ShowPairingCode();
        }
        catch (InvalidOperationException)
        {
            return; // Paused, or over.
        }

        var mailbox = new Mailbox();
        using var guest = new TestClient(secret.KeyId, secret.Secret);
        Server.Receive(guest.Init, mailbox);
        if (mailbox.TakeReply() is { } reply)
        {
            guest.Finish(reply);
            Server.Receive(guest.Seal(seq => new Message.DeviceName(seq, "Guest")), mailbox);
            if (_agent.Question is { } question && random.Next(3) != 0)
                Server.AnswerPairing(question, random.Next(2) == 0);
        }

        if (random.Next(2) == 0)
            Server.HidePairingCode();
        else
            Server.ForgetPairingCode();
    }

    private void Mirror(Random random)
    {
        Server.SignSeen();
        if (Server.AskToMirror() is { } question)
            Server.AnswerMirroring(question, random.Next(5) != 0);
        Server.LookBeforePicture();
        // Until the iPad has shown a picture, which this one never does, the pen waits.
        WaitForTurn(Volatile.Read(ref _turn) + random.Next(1, 40));
        Server.StopPictures();
    }

    /// <summary>An iPad that draws one short stroke after the other, and connects again when it was thrown out.</summary>
    private void Draw(byte[] keyId, Random random, bool setsPace)
    {
        TestClient? client = null;
        try
        {
            var mailbox = new Mailbox();
            byte view = 0;
            for (var i = 0; !_isOver; i++)
            {
                if (setsPace)
                {
                    Volatile.Write(ref _iPadsTurn, i);
                    WaitForTurn(i);
                }
                else
                {
                    WaitForTurn(Volatile.Read(ref _turn) + 1);
                }

                if (client is null || mailbox.IsEnded || random.Next(1_000) == 0)
                {
                    client?.Dispose();
                    mailbox = new Mailbox();
                    client = Connect(keyId, mailbox);
                    view = 0;
                    continue;
                }

                foreach (var message in mailbox.Take(client))
                {
                    var now = (ulong)_agent.NowMicros;
                    if (message is Message.Ping ping)
                        Server.Receive(client.Seal(seq => new Message.Pong(seq, ping.SentUs, now, now)), mailbox);
                    else if (message is Message.ShownView shown)
                        view = shown.Number;
                }

                var phase = (i % 10) switch { 0 => PenPhase.Down, 9 => PenPhase.Up, _ => PenPhase.Move };
                Server.Receive(client.Seal(seq => Frame(seq, (ushort)(i / 10), phase, view)), mailbox);
            }
        }
        finally
        {
            client?.Dispose();
        }
    }

    private TestClient? Connect(byte[] keyId, Mailbox mailbox)
    {
        var client = new TestClient(keyId, Key);
        Server.Receive(client.Init, mailbox);
        if (mailbox.TakeReply() is not { } reply)
        {
            client.Dispose();
            return null;
        }

        client.Finish(reply);
        Server.Receive(client.Seal(seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 1024, 768)), mailbox);
        return client;
    }

    private Message.PenFrame Frame(uint seq, ushort stroke, PenPhase phase, byte view)
    {
        var now = (ulong)_agent.NowMicros;
        var sample = new PenSample(now, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        return new Message.PenFrame(seq, stroke, now, new[] { sample }, default, view);
    }

    /// <summary>What the server sent to one connection, from any of its threads.</summary>
    private sealed class Mailbox : IPeer
    {
        private readonly ConcurrentQueue<byte[]> _packets = new();

        public bool IsEnded { get; private set; }

        public void Send(byte[] datagram) => _packets.Enqueue(datagram);

        public byte[]? TakeReply() =>
            _packets.TryDequeue(out var packet) && packet[0] == (byte)PacketKind.HandshakeReply ? packet : null;

        public IEnumerable<Message> Take(TestClient client)
        {
            while (_packets.TryDequeue(out var packet))
            {
                var message = client.Open(packet);
                Assert.NotNull(message);
                IsEnded |= message is Message.Bye;
                yield return message;
            }
        }
    }

    private sealed class NoPictures : INamedPictureSource
    {
        public static string WhatItShows => "Nothing.";

        public bool Draw(long nowUs, out PictureLoss? loss) => throw new InvalidOperationException("No pictures here.");

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
            throw new InvalidOperationException("No pictures here.");

        public void Clear()
        {
        }

        public void Dispose()
        {
        }
    }
}
#endif
