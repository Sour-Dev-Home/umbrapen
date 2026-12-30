using System.Collections.Concurrent;
using System.Net;
using System.Windows.Media;
using Umbrapen.App;
using Umbrapen.Network;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// One Umbrapen on one port, as the program has it: the product's session server, its Connection, which opens and closes
/// the port and looks after it once a second, and its listener. Around them a made-up network, firewall and pen.
/// </summary>
internal sealed class MadeUpPc : IDisposable
{
    private const int ServerTickMs = 100;
    private const int LookMs = 1_000;

    /// <summary>How old the last finished look may be: spec-v0 §6. On purpose not the product's own constant.</summary>
    private const long WatchedForUs = 5_000_000;

    private static readonly NetworkAdapter Home = new(
        "home", 1, IsLan: true, HasRouter: true, NetworkCategory.Private,
        new Guid("11111111-1111-1111-1111-111111111111"), TestNetwork.Pc, TestNetwork.PrefixBits);

    private readonly SessionServer _server;
    private readonly Connection _connection;
    private readonly PcAddresses _pc = new();
    private readonly int _number;
    private volatile bool _isOver;
    private QrSecret? _code;
    private long _made;

    // Of the looks.
    private int _slowMs;
    private int _yesesTried;
    private long _lastLookUs = Note.NowUs;
    private long _heldFromUs;
    private long _heldToUs;

    /// <param name="number">The port's.</param>
    /// <param name="world">Everything around the server.</param>
    /// <param name="mirrors">Whether it can show an iPad pictures, which are made up. Each time somebody says yes first.</param>
    public MadeUpPc(int number, PcWorld world, bool mirrors = false)
    {
        _number = number;
        World = world;
        _pc.Set([TestNetwork.Pc, TestNetwork.PcSecond]);
        _server = new SessionServer(world, world, world, world, world);
        world.OnAsk = request => _server.AnswerPairing(request, allow: true);
        _connection = new Connection(
            _server, new DeviceStore(() => world.Devices), world,
            new ConnectionParts(Find, () => FirewallAccess.Allowed, Listen, KeepCode) { WaitsAtStart = false },
            problem => Problems.Enqueue(problem.ToString()));
        if (!mirrors)
            return;
        // The sign on the screen is always there and always says it.
        _server.EnableMirroring(
            agreed => new MadeUpPictures(agreed, () => Interlocked.Increment(ref _made)), () => world.Reach, () => true,
            failure => Problems.Enqueue("pictures: " + failure.GetType().Name));
    }

    public PcWorld World { get; }

    public SessionServer Server => _server;

    /// <summary>How many pictures were made.</summary>
    public long Made => Interlocked.Read(ref _made);

    /// <summary>The listener that was opened last, also when it is closed by now.</summary>
    public PenListener? Listener { get; private set; }

    public WatchedPort? Port { get; private set; }

    public long DroppedPackets => _server.DroppedPackets;

    public bool IsOpen => _connection.IsOpen;

    public WaitEnd LastEnd => _connection.LastEnd;

    /// <summary>Why the port closed or couldn't open, when nobody asked for that.</summary>
    public ConcurrentQueue<string> Problems { get; } = new();

    /// <summary>When the long look had been going on for too long, and when a later one had ended. 0: not yet.</summary>
    public (long FromUs, long ToUs) Held => (Volatile.Read(ref _heldFromUs), Volatile.Read(ref _heldToUs));

    /// <summary>Runs the program's two timers, each on a thread of its own as there.</summary>
    /// <param name="onTick">Runs after each tick of the server.</param>
    public void Run(Action? onTick = null)
    {
        _server.Tick();
        Repeat("sessions", ServerTickMs, () =>
        {
            _server.Tick();
            _server.SignSeen();
            onTick?.Invoke();
        });
        Repeat("connection", LookMs, Look);
    }

    /// <summary>One tick and one look, for a clock that goes on only between them.</summary>
    public void Step()
    {
        _server.Tick();
        _server.SignSeen();
        _connection.Tick();
    }

    /// <summary>"Connect iPad".</summary>
    public string Click() => _connection.StartWaiting()?.ToString() ?? "";

    /// <summary>"Stop waiting".</summary>
    public void Stop() => _connection.StopWaiting();

    /// <summary>"Pause", in the order of the program's window (WindowModel.cs). The next look closes the port.</summary>
    public void Pause()
    {
        var connected = _server.Status.ConnectedKeyId;
        _server.Pause();
        _connection.Pause(connected);
    }

    public void Resume()
    {
        _server.Resume();
        _connection.Resume();
    }

    /// <summary>"Remove", in the window's order.</summary>
    public void Remove(byte who)
    {
        var id = PcWorld.KeyOf(who).Id;
        _server.Removing(id);
        World.Forget(who);
        _server.Remove(id);
    }

    /// <summary>
    /// "Mirroring", and a yes to its question, as soon as the pen may draw. False when it can't be asked in this time.
    /// </summary>
    public bool Show(TimeSpan within)
    {
        for (var untilUs = Note.NowUs + (long)within.TotalMicroseconds; Note.NowUs < untilUs; Thread.Sleep(10))
        {
            if (_server.AskToMirror() is { } question)
                return _server.AnswerMirroring(question, show: true);
        }

        return false;
    }

    /// <summary>When somebody said yes in <see cref="ShowUntilSeen"/>.</summary>
    public ConcurrentQueue<long> Yeses { get; } = new();

    /// <summary>How often somebody tried to say yes in <see cref="ShowUntilSeen"/>, also when the PC didn't take it.</summary>
    public int YesesTried => Volatile.Read(ref _yesesTried);

    /// <summary>Says yes, and again whenever that is over, until the iPad has taken an offer.</summary>
    public void ShowUntilSeen(TimeSpan within)
    {
        Volatile.Write(ref _yesesTried, 0);
        for (var untilUs = Note.NowUs + (long)within.TotalMicroseconds; Note.NowUs < untilUs; Thread.Sleep(10))
        {
            if (_server.CurrentMirroring is { IsConnected: true })
                return;
            // Noted before, because the offer goes out with the yes.
            var atUs = Note.NowUs;
            if (_server.IsMirroringAgreed)
                continue;
            Interlocked.Increment(ref _yesesTried);
            if (Show(TimeSpan.FromSeconds(1)))
                Yeses.Enqueue(atUs);
        }
    }

    /// <summary>"Add iPad", and what the code holds.</summary>
    public QrSecret ShowCode() =>
        _connection.StartPairing() is PairingStart.Ready && _code is { } code
            ? code
            : throw new InvalidOperationException("No code.");

    /// <summary>The next look waits so long for the network, as when Windows answers slowly.</summary>
    public void SlowDownOneLook(int milliseconds) => Volatile.Write(ref _slowMs, milliseconds);

    public void Dispose()
    {
        _isOver = true;
        _connection.Dispose();
        _server.Dispose();
    }

    private void Repeat(string name, int everyMs, Action act)
    {
        var thread = new Thread(() =>
        {
            while (!_isOver)
            {
                Thread.Sleep(everyMs);
                act();
            }
        })
        { IsBackground = true, Name = name };
        thread.Start();
    }

    private void Look()
    {
        var beganUs = Note.NowUs;
        _connection.Tick();
        var endedUs = Note.NowUs;
        // From this side alone, without asking the product whether it holds up anybody. What the look found is from when
        // it began, so after a long one the port waits for the next.
        if (_heldFromUs == 0 && endedUs - _lastLookUs > WatchedForUs)
            Volatile.Write(ref _heldFromUs, _lastLookUs + WatchedForUs);
        if (_heldFromUs != 0 && _heldToUs == 0 && endedUs - beganUs <= WatchedForUs)
            Volatile.Write(ref _heldToUs, endedUs);
        _lastLookUs = beganUs;
    }

    private HomeNetwork.Found Find()
    {
        if (Interlocked.Exchange(ref _slowMs, 0) is > 0 and var milliseconds)
            Thread.Sleep(milliseconds);
        return new HomeNetwork.Found(Home);
    }

    private OpenPort Listen(NetworkAdapter adapter, Func<bool> isWatched)
    {
        Listener = Listeners.Start(
            _number, TestNetwork.Pc, _pc, _server, World, isWatched,
            address => Port = new WatchedPort(ListeningSocket.Open(address)));
        return ConnectionParts.Of(Listener);
    }

    private ImageSource KeepCode(IPEndPoint port, QrSecret secret)
    {
        // A copy: Connection erases the secret after this.
        _code = new QrSecret([.. secret.KeyId], [.. secret.Secret]);
        return new ImageSource();
    }
}
