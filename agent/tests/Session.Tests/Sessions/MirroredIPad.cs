using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// A server with the real pen behind it, and an iPad that is shown the monitor: both of its connections, on a clock
/// that only the test moves.
/// </summary>
internal sealed class MirroredIPad : IDisposable
{
    public const long Ms = World.Ms;
    public static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    public static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)0xB, 16)];
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    private readonly List<IDisposable> _owned = [];
    private PictureChannel? _channel;
    private object _connection = new();
    private ulong _answered;
    private ushort _stroke;

    /// <param name="followsMonitor">
    /// Whether the server follows <see cref="Monitor"/>, as in the program, and the pen's reach comes from it. Otherwise the
    /// test says what the pen reaches (<see cref="World.Reach"/>).
    /// </param>
    public MirroredIPad(bool followsMonitor = false)
    {
        Assert.True(World.TryAdd(Id, Key, "iPad"));
        Assert.True(World.TryAdd(OtherId, Key, "Other iPad"));
        Pen = new PenInput(Sink, new PenRegion(0, 0, 1920, 1080), World);
        var taps = new TapKeys(Keyboard, World);
        Server = new SessionServer(World, Pen, World, World, World, taps: taps)
        {
            Monitor = followsMonitor ? penMonitor => MonitorLook.Of(Monitor, penMonitor) : null,
        };
        Server.EnableMirroring<NoPictures>(
            _ => throw new InvalidOperationException("No pictures here."),
            () => followsMonitor ? MonitorLook.Of(Monitor, Pen.Monitor) : World.Reach,
            signSaysSeen: null, lost: Losses.Add, monitorChanged: MonitorEnds.Add);
        for (var i = 0; i < 20; i++)
            Server.Tick();
        Client = Connect(Id);
        Assert.True(Server.AnswerMirroring(Server.AskToMirror()!, show: true));
        TakeOffer();
        Show();
        Sink.States.Clear();
    }

    public World World { get; } = new();

    /// <summary>The main monitor, or null when Windows doesn't say.</summary>
    public MonitorPlace? Monitor { get; set; } = new MonitorPlace("one", new PenRegion(0, 0, 1920, 1080), 0);

    /// <summary>What was told when another monitor ended the pictures: whether the iPad had shown one.</summary>
    public List<bool> MonitorEnds { get; } = [];

    /// <summary>What was told when the pictures were lost for another reason.</summary>
    public List<PictureLoss> Losses { get; } = [];

    public Recorder Sink { get; } = new();

    public CountingKeyboard Keyboard { get; } = new();

    public PenInput Pen { get; }

    public SessionServer Server { get; }

    /// <summary>The pen session, or null while the iPad is away.</summary>
    public TestClient? Client { get; private set; }

    public Mirroring Mirroring => Server.CurrentMirroring!;

    /// <summary>How often the pen touched the screen.</summary>
    public int Contacts => Sink.States.Count(state => state.Contact == PenContact.Contact);

    public void Dispose()
    {
        Server.Dispose();
        foreach (var owned in _owned)
            owned.Dispose();
    }

    /// <summary>A new session of a paired iPad, with its Hello.</summary>
    public TestClient Connect(byte[] keyId)
    {
        var client = new TestClient(keyId, Key);
        _owned.Add(client);
        World.Activate(Server, client);
        client.Send(Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1920, 1080));
        return client;
    }

    /// <summary>The same iPad connects again. A tick later the PC may offer the pictures.</summary>
    public void Return()
    {
        Client = Connect(Id);
        Server.Tick();
    }

    /// <summary>What a client that is still there does with the newest ping.</summary>
    public void AnswerPing(TestClient client)
    {
        var ping = client.Messages().OfType<Message.Ping>().Last();
        var now = (ulong)World.NowMicros;
        client.Send(Server, seq => new Message.Pong(seq, ping.SentUs, now, now));
    }

    /// <summary>The offers that came since the last look. The page would take each one.</summary>
    public List<Message.MirrorOffer> Offers() => [.. Client!.Messages().OfType<Message.MirrorOffer>()];

    /// <summary>Takes the one offer there must be, and opens the picture connection.</summary>
    public Message.MirrorOffer TakeOffer()
    {
        var offer = Assert.Single(Offers());
        _channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        _owned.Add(_channel);
        _connection = new object();
        _answered = 0;
        Assert.True(Mirroring.TryReceive(Shown(0), _connection));
        if (!KeepsPlace)
            Mirroring.PlaceIsBack(_connection);
        return offer;
    }

    /// <summary>The picture connections opened from now on keep their place at the listener, until the test gives it back.</summary>
    public bool KeepsPlace { get; set; }

    /// <summary>The connection that took the newest offer.</summary>
    public object Connection => _connection;

    /// <summary>Whether the PC sends this content and the iPad has answered it.</summary>
    public bool Sends(byte content, bool answers = true)
    {
        var isPicture = content == 1;
        if (!Mirroring.TrySeal(isPicture ? World.Picture() : [content], new byte[64], isPicture ? World.NowMicros : null, out _))
            return false;
        if (answers)
            Answer();
        return true;
    }

    public void Answer() => Assert.True(Mirroring.TryReceive(Shown(++_answered), _connection));

    public void Show() => Assert.True(Sends(1));

    /// <summary>The iPad was told that it is paused and has wiped the picture.</summary>
    public void GoDark() => Assert.True(Sends(3));

    /// <summary>
    /// Time passes in steps of a second with everything that the app does: ticks, a look at the sign, and an iPad that
    /// answers while it is there.
    /// </summary>
    public void Pass(long ms, bool seesSign = true)
    {
        for (var left = ms; left > 0; left -= 1_000)
        {
            World.NowMicros += Math.Min(left, 1_000) * Ms;
            var now = (ulong)World.NowMicros;
            Client?.Send(Server, seq => new Message.Pong(seq, now, now, now));
            Server.Tick();
            if (seesSign)
                Server.SignSeen();
        }
    }

    /// <summary>The Wi-Fi is gone. Passes the 3 s after which the PC knows.</summary>
    public void Drop()
    {
        Client = null;
        Pass(3_001);
    }

    /// <summary>Brings a running mirroring to where a test begins.</summary>
    public void Reach(MirrorState state)
    {
        if (state is MirrorState.Paused or MirrorState.AwayPaused)
        {
            Pass(600_000);
            GoDark();
        }

        if (state is MirrorState.Away or MirrorState.AwayPaused)
            Drop();

        Assert.Equal(state, Server.MirrorState);
    }

    public void Finger(MirrorSignalKind kind = MirrorSignalKind.Touch, long ageMs = 0) => Client!.Send(
        Server, seq => new Message.MirrorSignal(seq, (ulong)(World.NowMicros - (ageMs * Ms)), kind));

    /// <summary>One frame of the Pencil. A Down begins a new stroke.</summary>
    /// <param name="phase">What the Pencil does.</param>
    /// <param name="ageMs">How long ago, by the iPad's clock.</param>
    public void Pencil(PenPhase phase, long ageMs = 0)
    {
        if (phase == PenPhase.Down)
            _stroke++;
        var at = (ulong)(World.NowMicros - (ageMs * Ms));
        var sample = new PenSample(at, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        Client!.Send(Server, seq => new Message.PenFrame(
            seq, _stroke, at, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, Pen.View!.Number));
    }

    public void Stroke()
    {
        Pencil(PenPhase.Down);
        Pencil(PenPhase.Move);
        Pencil(PenPhase.Up);
    }

    public void Undo()
    {
        // Two taps in 100 ms count as one.
        World.NowMicros += 200 * Ms;
        Client!.Send(Server, seq => new Message.ButtonEvent(
            seq, (ulong)World.NowMicros, ButtonKind.TwoFingerTap, ButtonPhase.Ended));
        World.NowMicros += 200 * Ms;
        Server.Tick();
        Client.Send(Server, seq => new Message.ToolEvent(
            seq, (ulong)World.NowMicros, ToolId.Undo, ButtonPhase.Ended));
    }

    private byte[] Shown(ulong count)
    {
        Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
        var packet = new byte[2_000];
        Assert.True(_channel!.TrySeal(
            shown[..Codec.Encode(new Message.PictureShown((uint)count, count), shown)], packet, out var length));
        return packet[..length];
    }

    internal sealed class Recorder : IPenSink
    {
        public List<PenState> States { get; } = [];

        public bool Apply(in PenState state)
        {
            States.Add(state);
            return true;
        }

        public int Lifts { get; private set; }

        public bool FailsToLift { get; set; }

        /// <summary>Runs when the pen is lifted.</summary>
        public Action? OnLift { get; set; }

        /// <summary>The monitors it was given.</summary>
        public List<PenRegion> Followed { get; } = [];

        public bool Lift()
        {
            OnLift?.Invoke();
            if (FailsToLift)
                throw new InvalidOperationException("The pen broke");
            Lifts++;
            return true;
        }

        public void Follow(PenRegion monitor) => Followed.Add(monitor);

        public void Dispose()
        {
        }
    }
}
