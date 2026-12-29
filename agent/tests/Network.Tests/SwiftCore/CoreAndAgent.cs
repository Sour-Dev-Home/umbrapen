using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>
/// The Swift core on one side, the agent's listener, session server and pen on the other, and the network between them.
/// It carries every datagram as it is, over a real WebSocket on the loopback address, and can lose or hold it.
/// Both sides have one simulated clock, which goes on only when nothing is on its way.
/// </summary>
internal sealed partial class CoreAndAgent : IDisposable
{
    private const int StepMs = 50; // The server wants a tick every 100 ms.

    // The agent refuses a suite that it doesn't know, and answers in order. So this answer means that everything sent
    // before it was handled, and that everything the agent said before it has arrived. The key is not the Swift core's.
    private static readonly byte[] Marker = [1, 2, .. Listening.Id, .. new byte[48]];
    private static readonly byte[] MarkerAnswer = Datagram.Refused(Listening.Id, RefusalReason.UpdateRequired);

    private readonly CoreProcess _core;
    private readonly Listening _listening;
    private readonly Queue<string> _events = [];
    private readonly Queue<string> _held = [];
    private PenInput? _pen;
    private Connection? _connection;
    private ushort _stroke;

    private CoreAndAgent(CoreProcess core)
    {
        _core = core;
        _listening = new Listening(
            pen: world => _pen = new PenInput(Pen, new PenRegion(0, 0, 1920, 1080), world));
    }

    public RecordingPen Pen { get; } = new();

    public World World => _listening.World;

    public SessionServer Server => _listening.Server;

    public List<string> Statuses { get; } = [];

    public string Status => Statuses.LastOrDefault("");

    /// <summary>The number of the PC's view and its corner, as the app is told of them.</summary>
    public string View { get; private set; } = "none";

    /// <summary>A PC's curves that the app is told, which this one never does (ADR 0017).</summary>
    public List<string> Curves { get; } = [];

    /// <summary>What the app is told of mirroring: <c>lost</c>, <c>ended</c>, or an offer with all that it holds.</summary>
    public List<string> MirrorNotices { get; } = [];

    /// <summary>The key id of the first handshake on each connection.</summary>
    public List<string> Tried { get; } = [];

    /// <summary>The paired devices, without the harness's own.</summary>
    public List<string> KeyIdsOnPC => [.. World.Devices.Skip(1).Select(device => Convert.ToHexString(device.KeyId))];

    /// <summary>How often the PC closed a connection by itself. The iPad is told each time.</summary>
    public int ClosesFromPC { get; private set; }

    /// <summary>What the iPad sends gets lost.</summary>
    public bool LosesFromIPad { get; set; }

    /// <summary>What the PC sends stays on its way.</summary>
    public bool HoldsFromPC { get; set; }

    /// <summary>An iPad on which the app was just installed.</summary>
    public static async Task<CoreAndAgent> StartAsync(CoreProcess core)
    {
        var both = new CoreAndAgent(core);
        await both.TellAsync($"install {both.World.NowMicros}");
        return both;
    }

    /// <summary>Scans a new code of the PC, as far as the PC's question.</summary>
    /// <param name="ofRelease">The code that a release shows. A development build shows a web address.</param>
    public async Task ScanAsync(bool ofRelease = false)
    {
        var code = Server.ShowPairingCode();
        var at = new Uri(_listening.Listener.Origin + "/");
        var text = AppCode.Draw(IPAddress.Parse(at.Host), at.Port, code, Encoding.ASCII.GetString);
#if DEBUG
        if (!ofRelease)
            text = PairingLink.Create(at, code);
#else
        _ = ofRelease;
#endif
        await TellAsync("pair " + text);
        await PassUntilAsync(() => World.Question is not null && Status == "waitingForApproval", 1_000);
        Assert.Equal("Test pad", World.Question!.DeviceName);
    }

    public void Answer(bool allow) => Server.AnswerPairing(World.Question!, allow);

    public async Task PairAsync(bool ofRelease = false)
    {
        await ScanAsync(ofRelease);
        Answer(allow: true);
        await PassUntilAsync(() => Status == "connected", 1_000);
    }

    /// <summary>Gives a command to the Swift core and carries what it causes, until nothing is on its way.</summary>
    public async Task<List<string>> TellAsync(string command)
    {
        var answers = await CommandAsync(command);
        await SettleAsync();
        return answers;
    }

    /// <summary>The key ids that the iPad stored: the proven one and the unproven one.</summary>
    public async Task<string> StoredAsync() => (await CommandAsync("stored")).Single()["stored ".Length..];

    /// <returns>Whether the Swift core sent the frame.</returns>
    public async Task<bool> DrawAsync(PenPhase phase, double x, double y, double pressure = 1)
    {
        if (phase == PenPhase.Down)
            _stroke++;
        var draw = string.Create(
            CultureInfo.InvariantCulture, $"draw {_stroke} {(int)phase} {x} {y} {pressure}");
        return (await TellAsync(draw)).Single() == "drawn true";
    }

    public async Task PassAsync(int ms, int stepMs = StepMs)
    {
        for (var passed = 0; passed < ms; passed += stepMs)
        {
            World.NowMicros += stepMs * World.Ms;
            // The iPad first, so that both clocks say the same when the agent's pings arrive.
            await CommandAsync($"tick {World.NowMicros}");
            Server.Tick();
#if DEBUG
            Server.SignSeen();
#endif
            _pen!.Tick();
            await SettleAsync();
        }
    }

    public async Task PassUntilAsync(Func<bool> condition, int atMostMs)
    {
        for (var passed = 0; !condition(); passed += StepMs)
        {
            Assert.True(passed < atMostMs, $"Not within {atMostMs} ms. Statuses: {string.Join(", ", Statuses)}");
            await PassAsync(StepMs);
        }
    }

    /// <summary>The connection breaks off. Both ends see it close, or neither does.</summary>
    public async Task LoseConnectionAsync(bool silently)
    {
        _connection!.IsDead = true;
        _held.Clear();
        if (silently)
            return;
        _connection.Socket.Dispose();
        await TellAsync($"closed {_connection.Number}");
    }

    /// <summary>Pauses while a session is open, and brings the goodbye to the iPad.</summary>
    public async Task PauseAsync()
    {
        Server.Pause();
        // A paused server doesn't answer the marker. The goodbye is all that it still sends.
        var goodbye = await Listening.ReceiveAsync(_connection!.Socket);
        Assert.NotNull(goodbye);
        await TellAsync($"received {_connection.Number} {Convert.ToHexString(goodbye)}");
    }

    /// <summary>Brings the oldest packet that is held to the iPad.</summary>
    public async Task ReleaseOneAsync()
    {
        await CommandAsync(_held.Dequeue());
        await SettleAsync();
    }

    public async Task ReleaseAsync()
    {
        HoldsFromPC = false;
        while (_held.Count > 0)
            await ReleaseOneAsync();
    }

    public void Dispose()
    {
        _connection?.Socket.Dispose();
        _listening.Dispose();
    }

    private async Task<List<string>> CommandAsync(string command)
    {
        var answers = new List<string>();
        foreach (var line in await _core.TellAsync(command))
        {
            var words = line.Split(' ');
            switch (words[0])
            {
                case "open":
                    // Never anywhere else, whatever the program says.
                    Assert.Equal(_listening.Listener.Host, words[2]);
                    _connection?.Socket.Dispose();
                    _connection = new Connection(int.Parse(words[1], CultureInfo.InvariantCulture),
                        await _listening.OpenAsync());
                    _events.Enqueue($"opened {words[1]}");
                    break;
                case "send":
                    await SendAsync(Current(words[1]), Convert.FromHexString(words[2]));
                    break;
                case "close":
                    await CloseAsync(Current(words[1]));
                    break;
                case "status":
                    Statuses.Add(words[1]);
                    break;
                case "view":
                    View = line["view ".Length..];
                    break;
                case "curve":
                    Curves.Add(line["curve ".Length..]);
                    break;
                case "mirror":
                    MirrorNotices.Add(line["mirror ".Length..]);
                    break;
                default:
                    answers.Add(line);
                    break;
            }
        }

        return answers;
    }

    private Connection Current(string number)
    {
        Assert.Equal(_connection?.Number.ToString(CultureInfo.InvariantCulture), number);
        return _connection!;
    }

    private async Task SendAsync(Connection connection, byte[] datagram)
    {
        if (connection.IsDead || LosesFromIPad)
            return;
        if (!connection.HasSent && Datagram.TryReadInit(datagram, out var init))
            Tried.Add(Convert.ToHexString(init.KeyId));
        connection.HasSent = true;
        connection.IsUnsettled = true;
        // From the first sealed packet on, the agent also sends without being asked.
        connection.IsActive |= datagram[0] == (byte)PacketKind.Sealed;
        await Listening.SendAsync(connection.Socket, datagram);
    }

    /// <summary>What was sent just before still arrives, as the transport promises (spec-v0 §7).</summary>
    private async Task CloseAsync(Connection connection)
    {
        _connection = null;
        _held.Clear();
        if (!connection.IsDead && connection.Socket.State == WebSocketState.Open)
        {
            await connection.Socket.CloseOutputAsync(
                WebSocketCloseStatus.NormalClosure, null, Listening.Patience());
            await Listening.DrainAsync(connection.Socket);
        }

        connection.Socket.Dispose();
    }

    /// <summary>Carries what is on its way in both directions, and what that causes, until nothing is.</summary>
    private async Task SettleAsync()
    {
        var isAsked = false;
        while (true)
        {
            if (_events.TryDequeue(out var next))
            {
                await CommandAsync(next);
                continue;
            }

            if (_connection is not { IsDead: false } connection || Server.Status.IsPaused)
                return;
            // Not on every step before the first sealed packet: the listener allows 8 packets a second until then.
            if (!connection.IsUnsettled && (isAsked || !connection.IsActive))
                return;
            (isAsked, connection.IsUnsettled) = (true, false);
            await Listening.SendAsync(connection.Socket, Marker);
            while (true)
            {
                var packet = await Listening.ReceiveAsync(connection.Socket);
                if (packet is null)
                {
                    // Behind the goodbye that came before it, and at the same moment, as the app's transport tells it.
                    connection.IsDead = true;
                    ClosesFromPC++;
                    (HoldsFromPC ? _held : _events).Enqueue($"closed {connection.Number}");
                    break;
                }

                if (packet.AsSpan().SequenceEqual(MarkerAnswer))
                    break;
                (HoldsFromPC ? _held : _events).Enqueue(
                    $"received {connection.Number} {Convert.ToHexString(packet)}");
            }
        }
    }

    private sealed class Connection(int number, ClientWebSocket socket)
    {
        public int Number { get; } = number;

        public ClientWebSocket Socket { get; } = socket;

        /// <summary>Nothing gets through any more.</summary>
        public bool IsDead { get; set; }

        public bool HasSent { get; set; }

        /// <summary>Something was sent since the last marker.</summary>
        public bool IsUnsettled { get; set; }

        public bool IsActive { get; set; }
    }
}
