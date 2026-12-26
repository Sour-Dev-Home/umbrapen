#if DEBUG
using System.Buffers.Text;
using System.IO;
using Umbrapen.App;
using Umbrapen.App.Tests;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Injection;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>
/// The agent's parts, put together as the program does it, with a made-up pen device, network, clock and iPad. It
/// keeps nothing about what was done, so whatever grows is the program's.
/// </summary>
internal sealed class Desk : IDisposable
{
    private const long Ms = World.Ms;
    private const int ServerPeriodMs = 100;
    private static readonly PenRegion Monitor = new(0, 0, 1920, 1080);

    private readonly Queue<Action> _posted = new();
    private readonly DeviceStore _store;
    private readonly PenInput _pen;
    private readonly TestNetwork _network = new();
    private readonly Connection _connection;
    private ushort _stroke;

    public Desk()
    {
        _store = DeviceStore.Open(Path.Combine(Folder, "devices.dat"), TimeProvider.System);
        _pen = new PenInput(new SyntheticPointerSink(Monitor, () => Device), Monitor, World, Delay);
        var taps = new TapKeys(Keyboard, World);
        var prompt = new PostedPrompt(_posted.Enqueue);
        Log = new EventLog(Path.Combine(Folder, EventLog.FileName), LogTime, fileLimit: TimeSpan.FromSeconds(10));
        Server = new SessionServer(_store, _pen, prompt, World, World, Delay, taps) { Happened = Log.Add };
        Server.EnableMirroring<MadeUpPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => World.Reach, signSaysSeen: null);
        _pen.Watch = Server.Watch = new StrokeWatch(
            (loss, part) =>
            {
                Lost++;
                Log.AddLost(loss, part);
            },
            _ => { });
        _connection = new Connection(
            Server, _store, World, _network.Parts(Server), problem => _posted.Enqueue(() => Window!.Explain(problem)));
        Window = new WindowModel(
            Server, _store, World, _connection,
            new PenModel(
                Path.Combine(Folder, "settings.json"), ChosenSettings.For(_pen.Choose, taps),
                new PenGuard(World, () => Server.Status.LastPenInputUs), pressing: () => _pen.Pressing01),
            new DelayModel(Delay, new DelayFiles(Path.Combine(Folder, "delay"), LogTime, _ => { })),
            new ReportModel(
                Log.Read, Log.TryDelete, () => [new MonitorSize(1920, 1080, 100)], _ => { }, () => "", LogTime,
                () => _connection.Refused.All));
        prompt.Window = Window;
        Window.SetPauseShortcut(works: true);
        // The first second, in which the pen is withheld.
        Later(2_000);
    }

    public string Folder { get; } = Directory.CreateTempSubdirectory("umbrapen-leaks-").FullName;

    public World World { get; } = new();

    public NoDevice Device { get; } = new();

    public CountingKeyboard Keyboard { get; } = new();

    public TestTime LogTime { get; } = new();

    public DelayStats Delay { get; } = new();

    public EventLog Log { get; }

    public SessionServer Server { get; }

    public WindowModel Window { get; }

    /// <summary>How many strokes weren't drawn whole.</summary>
    public int Lost { get; private set; }

    /// <summary>Time passes with everything that the program does meanwhile.</summary>
    /// <param name="ms">How long, in whole seconds.</param>
    /// <param name="client">An iPad that is still there, or null.</param>
    public void Later(long ms, TestClient? client = null)
    {
        for (var left = ms; left > 0; left -= ServerPeriodMs)
        {
            World.NowMicros += ServerPeriodMs * Ms;
            Server.Tick();
            _pen.Tick();
            if (left % 1_000 != 0)
                continue;
            var now = (ulong)World.NowMicros;
            client?.Send(Server, seq => new Message.Pong(seq, now, now, now));
            client?.Received.Clear();
            _connection.Tick();
        }

        LogTime.Pass(TimeSpan.FromMilliseconds(ms));
        Refresh();
    }

    public void Refresh()
    {
        while (_posted.TryDequeue(out var action))
            action();
        Window.Refresh();
    }

    /// <summary>A new iPad scans the code and asks to be let in.</summary>
    public TestClient Asks()
    {
        Window.AddDevice();
        Assert.Equal(WindowPage.Code, Window.Page);
        var content = Base64Url.DecodeFromChars(Window.CodeText.AsSpan(Window.CodeText!.IndexOf('#') + 1));
        var client = new TestClient(content[1..17], content[17..]);
        client.Shake(Server);
        client.Send(Server, seq => new Message.DeviceName(seq, "My iPad"));
        client.Received.Clear();
        Refresh();
        Assert.Equal(WindowPage.Question, Window.Page);
        World.NowMicros += 500 * Ms;
        return client;
    }

    /// <summary>The user says yes, and the iPad gets its key.</summary>
    public Message.PairingKey Allow(TestClient client)
    {
        Window.Answer(allow: true);
        Refresh();
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(Server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        Assert.Equal(WindowPage.Paired, Window.Page);
        return key;
    }

    /// <summary>A paired iPad opens a pen session.</summary>
    public TestClient Connect(Message.PairingKey key)
    {
        var client = new TestClient(key.KeyId.ToArray(), key.Key.ToArray());
        World.Activate(Server, client);
        client.Send(Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        client.Received.Clear();
        Refresh();
        Assert.True(Window.IsConnected);
        return client;
    }

    /// <summary>One stroke of ten frames.</summary>
    /// <param name="client">The iPad that draws.</param>
    /// <param name="isWhole">Whether its start arrives.</param>
    public void Stroke(TestClient client, bool isWhole = true)
    {
        _stroke++;
        for (var i = isWhole ? 0 : 1; i < 10; i++)
        {
            var phase = i switch { 0 => PenPhase.Down, 9 => PenPhase.Up, _ => PenPhase.Move };
            World.NowMicros += 4 * Ms;
            var now = (ulong)World.NowMicros;
            var place = 0.1f + (i * 0.05f);
            var sample = new PenSample(now, place, place, 0.5f, 1, 0.5f, float.NaN, phase, default, 0);
            client.Send(Server, seq => new Message.PenFrame(
                seq, _stroke, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, _pen.View!.Number));
        }
    }

    /// <summary>Fingers move the view to a part of the monitor and back, and tap for undo.</summary>
    public void UseFingers(TestClient client)
    {
        Later(1_000, client);
        foreach (var size in new[] { 0.5f, 1f })
        {
            var now = (ulong)World.NowMicros;
            client.Send(Server, seq => new Message.WantedView(seq, now, 0, 0, size));
        }

        client.Send(Server, seq => new Message.ButtonEvent(
            seq, (ulong)World.NowMicros, ButtonKind.TwoFingerTap, ButtonPhase.Ended));
        Later(1_000, client);
    }

    /// <summary>The user presses "Add iPad" on a network that won't do.</summary>
    public void AddOnAPublicNetwork()
    {
        _network.Network = new HomeNetwork.NotPrivate();
        Window.AddDevice();
        Assert.NotNull(Window.Notice);
        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        // The made-up network's own record.
        _network.Opened.Clear();
    }

    public void Dispose()
    {
        try
        {
            Server.Dispose();
            _connection.Dispose();
            _pen.LetGo();
            Assert.True(Window.Pen.FinishSaving(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            _store.Dispose();
            Log.Dispose();
            Directory.Delete(Folder, recursive: true);
        }
    }
}
#endif
