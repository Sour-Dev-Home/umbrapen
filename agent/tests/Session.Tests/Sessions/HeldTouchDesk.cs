using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>An iPad, the server and a pen that writes down what it did and when, for the touches that wait.</summary>
internal sealed class HeldTouchDesk : IDisposable
{
    public const long Ms = World.Ms;
    public const float Panel = 0.05f;
    public const float Canvas = 0.5f;
    private static readonly byte[] KeyId = new byte[16];

    private readonly List<TestClient> _others = [];
    private readonly ushort _caps;
    private long _serverTickUs;

    /// <param name="hasOwnFeel">Whether the iPad changes the pressure itself, so that 0 is too light to draw.</param>
    public HeldTouchDesk(bool hasOwnFeel = false)
    {
        _caps = hasOwnFeel ? Message.Hello.OwnPenFeel : (ushort)0;
        Pen = new PenLog(World);
        Assert.True(World.TryAdd(KeyId, new byte[32], "iPad"));
        var watch = new StrokeWatch(
            (loss, part) =>
            {
                Lost.Add($"{loss} {part}");
                OnLost?.Invoke();
            },
            count => Lost.Add($"fine {count}"));
        Input = new PenInput(Pen, new PenRegion(0, 0, 1000, 1000), World, Delay, World)
        {
            Watch = watch,
            Wake = Wakes.Add,
        };
        Server = new SessionServer(World, Input, World, World, World, Delay) { Watch = watch };
        World.Activate(Server, Client);
        SayHello(width: 100);
    }

    public World World { get; } = new();

    public PenLog Pen { get; }

    public DelayStats Delay { get; } = new();

    /// <summary>What the record of lost strokes heard.</summary>
    public List<string> Lost { get; } = [];

    public Action? OnLost { get; set; }

    /// <summary>In how many microseconds the pen asked for a tick, each time.</summary>
    public List<long> Wakes { get; } = [];

    public PenInput Input { get; }

    public SessionServer Server { get; }

    public TestClient Client { get; } = new(KeyId, new byte[32]);

    public float Pressure01 { get; set; } = 0.5f;

    public SampleTraits Traits { get; set; }

    /// <summary>What the pen did since <see cref="TapOnThePanel"/>, with the time in ms.</summary>
    public List<string> Log => Pen.Log;

    public int Touches => Log.Count(line => line.Contains("touch", StringComparison.Ordinal));

    public void Dispose()
    {
        OnLost = null;
        Pen.Broken = null;
        Server.Dispose();
        Client.Dispose();
        foreach (var other in _others)
            other.Dispose();
    }

    public void SayHello(float width) =>
        Client.Send(Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, _caps, width, 100));

    /// <summary>From here on the log counts the time from 0.</summary>
    public void TapOnThePanel(int thenMs = 400)
    {
        Send(PenPhase.Down, Panel);
        Pass(50);
        Send(PenPhase.Up, Panel);
        Pass(thenMs);
        Pen.Start();
        Wakes.Clear();
    }

    /// <summary>A touch on the canvas that waits until 16.</summary>
    public void TouchTheCanvas(float x = Canvas)
    {
        TapOnThePanel();
        Send(PenPhase.Down, x, stroke: 2);
    }

    /// <summary>A tap of 5 ms on the canvas. The time is 17: its touch is out since 16, and its lift waits until 21.</summary>
    public void TapOnTheCanvas()
    {
        TouchTheCanvas();
        PassTo(5);
        Send(PenPhase.Up, Canvas, stroke: 2);
        PassTo(16);
        PassTo(17);
    }

    public void PassTo(int ms) => Pass(((Pen.StartUs - World.NowMicros) / Ms) + ms);

    /// <summary>
    /// Time passes, with a tick every 10 ms and one at the end, as the pen's own timer comes when it was asked to.
    /// </summary>
    public void Pass(long ms)
    {
        for (var left = ms; left > 0; left -= 10)
        {
            World.NowMicros += Math.Min(left, 10) * Ms;
            Input.Tick();
            if (World.NowMicros - _serverTickUs < 100 * Ms)
                continue;
            _serverTickUs = World.NowMicros;
            Server.Tick();
        }
    }

    public void Send(PenPhase phase, float x, ushort stroke = 1, long ageMs = 0) => Client.Send(Server, seq =>
    {
        var now = (ulong)(World.NowMicros - (ageMs * Ms));
        var pressure01 = phase is PenPhase.Down or PenPhase.Move ? Pressure01 : 0;
        var sample = new PenSample(now, x, 0.5f, pressure01, float.NaN, float.NaN, float.NaN, phase, Traits, 0);
        return new Message.PenFrame(
            seq, stroke, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, Input.View?.Number ?? 0);
    });

    /// <summary>Another iPad scans the code, so that the PC asks whether to allow it.</summary>
    public void AskToPair()
    {
        var code = Server.ShowPairingCode();
        var device = new TestClient(code.KeyId, code.Secret);
        _others.Add(device);
        device.Shake(Server);
        device.Send(Server, seq => new Message.DeviceName(seq, "new"));
        Assert.NotNull(World.Question);
    }

    /// <summary>The same iPad connects anew, before its old connection is known to be lost.</summary>
    public void ConnectAnew()
    {
        var again = new TestClient(KeyId, new byte[32]);
        _others.Add(again);
        World.Activate(Server, again);
    }

    internal sealed class PenLog(World world) : IPenSink
    {
        private bool _isAway = true;

        public List<string> Log { get; } = [];

        public long StartUs { get; private set; }

        public bool IsDisposed { get; private set; }

        /// <summary>Which states make it throw.</summary>
        public Func<PenState, bool>? Broken { get; set; }

        public void Start()
        {
            Log.Clear();
            StartUs = world.NowMicros;
        }

        public bool Apply(in PenState state)
        {
            if (Broken?.Invoke(state) == true)
                throw new InvalidOperationException("The pen broke");
            var isAway = state.Contact == PenContact.OutOfRange;
            if (isAway && _isAway)
                return true;
            _isAway = isAway;
            var what = state.Contact switch
            {
                PenContact.Contact => $"touch {state.X} {state.Pressure}",
                PenContact.Hover => $"hover {state.X}",
                _ => "away",
            };
            var tool = (state.Buttons & PenButtons.Eraser) != 0 ? " eraser" : "";
            Log.Add($"{(world.NowMicros - StartUs) / Ms} {what}{tool}");
            return true;
        }

        public bool Lift() => Apply(default);

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
            IsDisposed = true;
            Lift();
        }
    }
}
