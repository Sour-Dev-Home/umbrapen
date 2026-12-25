#if DEBUG
using System.Collections.Concurrent;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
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

    // One turn is 10 ms of the clock.
    private const int UsualTurns = 3_000;
    private const int MostTurns = 60_000;

    private const string Code = "a code was shown";
    private const string Refused = "a code was refused, because of a pause";
    private const string Asked = "the user was asked about a device";
    private const string Added = "a device was added";
    private const string Mirrored = "mirroring was agreed to";
    private const string MirrorSeen = "mirroring ran";
    private const string Locked = "nothing was drawn on a locked PC";

    private static readonly PenRegion Region = new(0, 0, 1920, 1080);
    private static readonly MirrorScope Screen = new(new MonitorPlace("one", Region, 0), Region);
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)0xB, 16)];

    // Seen by the iPads or in the server's answers: that a method was called says little.
    private static readonly string[] MustHappen =
    [
        Code, Asked, Added, Mirrored, MirrorSeen, Locked, Goodbye(ByeReason.Paused), Goodbye(ByeReason.DeviceRemoved),
        Goodbye(ByeReason.Finished),
    ];

    private readonly RoughAgent _agent = new(Region);
    private readonly Turns _turns = new(MostTurns + (MostTurns / 4));
    private readonly ConcurrentQueue<string> _errors = new();
    private readonly ConcurrentDictionary<string, int> _happened = new();
    private volatile bool _isOtherScreen;
    private bool _isStuck;

    public ManyThreadsTests()
    {
        _agent.Paper.TakesTime = true;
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
        var number = 0;
        Start("iPad", random => Draw(Id, random, setsPace: true));
        Start("other iPad", random => Draw(OtherId, random, setsPace: false));
        Start("ticks", _ => Tick());
        StartAgain("pause", 400, _ => PauseAndResume());
        StartAgain("disconnect", 300, _ => Server.Disconnect(ByeReason.Finished));
        StartAgain("remove", 300, random => Remove(random.Next(2) == 0 ? Id : OtherId));
        StartAgain("lock", 700, LockFor);
        StartAgain("display", 100, _ =>
        {
            _isOtherScreen = !_isOtherScreen;
            Server.ScreenChanged();
        });
        StartAgain("pair", 150, PairGuest);
        StartAgain("mirror", 60, Mirror);
        StartAgain("window", 5, random =>
        {
            _ = (Server.Status, Server.IsMirroring, Server.IsPenBusy);
            _agent.Pen.Choose(PenSettings.Default with { Feel = (PenFeel)random.Next(3) });
        });
        // The program quits in the middle of it all.
        Start("end", _ =>
        {
            // Longer when the threads met so that something hasn't happened yet.
            for (var turn = UsualTurns; turn == UsualTurns || (turn < MostTurns && !HasAllHappened(drawn)); turn += 100)
            {
                _turns.WaitFor(turn);
                drawn = _agent.Paper.Contacts;
            }

            Server.Dispose();
            _turns.Pass(200);
            _turns.End();
        });

        var stuck = _turns.JoinAll();
        _isStuck = stuck is not null;

        Assert.Empty(_errors);
        Assert.True(!_isStuck, stuck);
        Assert.Null(_agent.Paper.Mistake);
        Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact);
        Assert.Null(Server.Status.ConnectedKeyId);
        Assert.False(Server.IsMirroring);
        Assert.True(
            HasAllHappened(drawn),
            $"{drawn} touches, never: {string.Join(", ", MustHappen.Where(what => !_happened.ContainsKey(what)))}. "
            + $"But: {string.Join(", ", _happened.Select(one => $"{one.Key} ({one.Value})"))}");

        void Start(string name, Action<Random> work)
        {
            var random = new Random(seed + (1_000 * number++));
            _turns.Start(name, () => Guard(name, work, random));
        }

        // Turns and not time, so that a busy PC doesn't end the run before the threads had work.
        void StartAgain(string name, int everyTurns, Action<Random> action) => Start(name, random =>
        {
            while (!_turns.IsOver)
            {
                action(random);
                _turns.Pass(random.Next(1, 2 * everyTurns));
            }
        });
    }

    private static string Goodbye(ByeReason reason) => $"an iPad read the goodbye \"{reason}\"";

    private bool HasAllHappened(long drawn) => drawn > 50 && MustHappen.All(_happened.ContainsKey);

    private void Note(string what) => _happened.AddOrUpdate(what, 1, (_, times) => times + 1);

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
            _turns.End();
        }
    }

    private void Tick()
    {
        while (!_turns.IsOver)
        {
            _agent.Advance(10 * Ms);
            _agent.Pen.Tick();
            if (_turns.Now % 10 == 0)
                Server.Tick();
            _turns.Next();
        }

        // As in the program: the pen's ticks go on until the end.
        _agent.Pen.Tick();
    }

    private void PauseAndResume()
    {
        Server.Pause();
        _turns.Pass(3);
        Server.Resume();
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
                var before = _agent.Paper.Contacts;
                _agent.IsOpen = false;
                // At the latest the next of the server's ticks sees it.
                _turns.Pass(25);
                var drawn = _agent.Paper.Contacts;
                _turns.Pass(random.Next(1, 30));
                if (!_turns.IsOver)
                {
                    Assert.Equal(drawn, _agent.Paper.Contacts);
                    // Only when there was something to stop.
                    if (drawn > before)
                        Note(Locked);
                }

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
            Note(Code);
        }
        catch (ObjectDisposedException)
        {
            return; // The program is over.
        }
        catch (InvalidOperationException)
        {
            Note(Refused);
            return;
        }

        var mailbox = new Mailbox();
        using var guest = new TestClient(secret.KeyId, secret.Secret);
        Server.Receive(guest.Init, mailbox);
        if (mailbox.TakeReply() is { } reply)
        {
            guest.Finish(reply);
            Server.Receive(guest.Seal(seq => new Message.DeviceName(seq, "Guest")), mailbox);
            if (_agent.Question is { } question)
            {
                Note(Asked);
                if (random.Next(4) != 0)
                    Server.AnswerPairing(question, random.Next(3) != 0);
                Store(guest, mailbox);
            }
        }

        if (random.Next(2) == 0)
            Server.HidePairingCode();
        else
            Server.ForgetPairingCode();
    }

    private void Store(TestClient guest, Mailbox mailbox)
    {
        var added = _agent.Added;
        foreach (var message in mailbox.Take(guest))
        {
            if (message is Message.PairingKey own)
                Server.Receive(guest.Seal(seq => new Message.PairingKeyAck(seq, own.KeyId)), mailbox);
        }

        if (_agent.Added > added)
            Note(Added);
    }

    private void Mirror(Random random)
    {
        Server.SignSeen();
        if (Server.AskToMirror() is { } question && Server.AnswerMirroring(question, random.Next(5) != 0))
            Note(Mirrored);
        Server.LookBeforePicture();
        if (Server.MirrorState == MirrorState.Running)
            Note(MirrorSeen);
        // Until the iPad has shown a picture, which this one never does, the pen waits.
        _turns.Pass(random.Next(1, 40));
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
            for (var i = 0; !_turns.IsOver; i++)
            {
                if (setsPace)
                    _turns.Lead(i);
                else
                    _turns.Pass(1);

                if (mailbox.Ended is { } reason)
                    Note(Goodbye(reason));
                if (client is null || mailbox.Ended is not null || random.Next(1_000) == 0)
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
}
#endif
