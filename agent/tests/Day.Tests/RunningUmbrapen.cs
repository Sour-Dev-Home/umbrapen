using System.IO;
using System.Net;
using Umbrapen.App;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Injection;
using Umbrapen.Network;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>
/// One run of Umbrapen: its real parts, put together, started and taken apart as <c>Agent</c> does it, with its timers
/// and its window's thread in turns on the day's clock. Only the edges are made up: the pen's device, the keyboard,
/// what Windows says and the socket.
/// </summary>
internal sealed partial class RunningUmbrapen : IDisposable
{
    private const long ServerPeriodUs = 100 * DayClock.Ms;
    private const long ConnectionPeriodUs = DayClock.Second;
    private const long RefreshPeriodUs = 250 * DayClock.Ms;
    private static readonly PenRegion Monitor = new(0, 0, 1920, 1080);

    private readonly Pc _pc;
    private readonly Queue<Action> _posted = new();
    private readonly Queue<Action> _saves = new();
    private readonly List<Line> _lines = [];
    private readonly DeviceStore _store;
    private readonly PenInput _pen;
    private readonly EventLog _log;
    private readonly Connection _connection;
    private Listener? _listener;
    private bool _hasTurnedAway;
    private long _serverDueUs;
    private long _connectionDueUs;
    private long _refreshDueUs;

    public RunningUmbrapen(Pc pc)
    {
        _pc = pc;
        var nowUs = pc.Clock.NowMicros;
        (_serverDueUs, _connectionDueUs, _refreshDueUs) = (nowUs, nowUs, nowUs);
        Keyboard = new MadeUpKeyboard(pc.Judge, () => JudgeMovement("a key"));
        pc.Truth.Started(pc.IsOpen);
        _store = DeviceStore.Open(pc.Disk.Devices, pc.Clock);
        JudgeDevices();
        var delay = new DelayStats();
        _pen = new PenInput(new SyntheticPointerSink(Monitor, pc.Pen.Plug), Monitor, pc.Clock, delay, pc);
        var prompt = new PostedPrompt(_posted.Enqueue);
        var taps = new TapKeys(Keyboard, pc.Clock);
        _log = new EventLog(pc.Disk.Events, pc.Clock, fileLimit: TimeSpan.FromSeconds(10));
        _log.Add(LogEvent.Started);
        Server = new SessionServer(_store, _pen, prompt, pc.Clock, pc, delay, taps) { Happened = _log.Add };
        _pen.Watch = Server.Watch = new StrokeWatch(AgentWiring.LostStrokes(Server, _log.AddLost), _ => { });
        var addresses = new PcAddresses();
        _connection = new Connection(
            Server, _store, pc.Clock,
            new ConnectionParts(
                () => ConnectionParts.Look(() => pc.Place.Read(), addresses), () => pc.Firewall, Listen),
            HearLost);
        Window = new WindowModel(
            Server, _store, pc.Clock, _connection,
            new PenModel(
                pc.Disk.Settings, ChosenSettings.For(_pen.Choose, taps),
                new PenGuard(pc.Clock, () => Server.Status.LastPenInputUs), Write, _saves.Enqueue,
                () => _pen.Pressing01),
            new DelayModel(delay, new DelayFiles(pc.Disk.Delay, pc.Clock, _ => { })),
            new ReportModel(
                _log.Read, _log.TryDelete, () => [new MonitorSize(1920, 1080, 100)], _ => { }, () => "", pc.Clock,
                () => _connection.Refused.All));
        JudgeSettings();
        ReadEveryText();
        ButtonsSinceUs = nowUs;
        Window.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(WindowModel.Home))
                ButtonsSinceUs = _pc.Clock.NowMicros;
        };
        prompt.Window = Window;
        Window.SetPauseShortcut(works: true);
        TellTick();
        AgentWiring.WaitFromTheStart(Server, _connection);
    }

    public SessionServer Server { get; }

    public WindowModel Window { get; }

    public MadeUpKeyboard Keyboard { get; }

    /// <summary>Where it listens, or null.</summary>
    public NetworkAdapter? Port { get; private set; }

    /// <summary>It was killed while it saved, and does nothing any more.</summary>
    public bool IsDying { get; private set; }

    public bool IsGone { get; private set; }

    /// <summary>Until then the server's timer doesn't come, as on a PC that has no time for it.</summary>
    public long StalledUntilUs { get; set; }

    /// <summary>Until then the window's thread waits for something, and what is posted to it waits too.</summary>
    public long WindowBusyUntilUs { get; set; }

    /// <summary>Since when the user has seen the buttons that the first page has now.</summary>
    public long ButtonsSinceUs { get; private set; }

    /// <summary>What the pen shows now.</summary>
    public byte? View => _pen.View?.Number;

    public bool IsTapsOn => Window.Pen.IsTapsOn;

    /// <summary>How many listen to the events of what lives as long as the program.</summary>
    public int Subscribers => Leak.Tests.Subscribers.Of(Window, Window.Pen, Server, _connection, _store, _pen, _log);

    /// <summary>All timers and the window's thread, when they are due.</summary>
    public void Step()
    {
        if (IsDying || IsGone)
            return;
        var nowUs = _pc.Clock.NowMicros;
        CarryPackets();
        if (IsDying)
            return;
        TickPen();
        if (nowUs >= _serverDueUs && nowUs >= StalledUntilUs)
        {
            _serverDueUs = nowUs + ServerPeriodUs;
            TellTick();
            Server.Tick();
            JudgeSession();
        }

        if (nowUs >= _connectionDueUs)
        {
            _connectionDueUs = nowUs + ConnectionPeriodUs;
            LookAtNetwork();
        }

        if (nowUs >= WindowBusyUntilUs)
            RunWindow(nowUs);
        while (!IsDying && _saves.TryDequeue(out var save))
            save();
        JudgePen();
    }

    /// <summary>The user does something in the window, after everything that came before it.</summary>
    public void Click(Action act)
    {
        Drain();
        act();
        if (IsDying)
            return;
        Refresh();
        JudgePen();
    }

    /// <summary>
    /// The connection's timer comes only after this time: nobody says which timer is the first one after a sleep.
    /// </summary>
    public void LookLater(long us) => _connectionDueUs = _pc.Clock.NowMicros + us;

    /// <summary>What Windows says about the session or about sleep, which counts at once.</summary>
    /// <param name="message">The message.</param>
    /// <param name="kind">Which one of its kind.</param>
    /// <param name="learn">Tells the truth of it.</param>
    public void Hear(int message, nint kind, Action learn)
    {
        DesktopWatch.Pass(message, kind, Server, error => throw new InvalidOperationException("The pen broke", error));
        learn();
        JudgePen();
    }

    public Line Connect(Line line)
    {
        _lines.Add(line);
        return line;
    }

    /// <summary>One packet from the network, on the way that the listener has.</summary>
    public void Take(Packet packet, Line line)
    {
        if (IsDying || IsGone)
            return;
        _pc.Truth.EndSilent();
        var before = Server.Status;
        var last = line.Last;
        _delivering = packet;
        try
        {
            if (packet.What is Message.PairingKeyAck)
                Save(_pc.Disk.Devices, () => Server.Receive(packet.Bytes, line));
            else
                Server.Receive(packet.Bytes, line);
        }
        finally
        {
            _delivering = null;
            NoteWaiting(packet);
        }

        Learn(packet, before, ReferenceEquals(last, line.Last) ? null : line.Last);
    }

    /// <summary>Removes an iPad, which saves the list.</summary>
    public void Remove(DeviceRow device) => Save(_pc.Disk.Devices, () => Window.Remove(device));

    /// <summary>The user quits: everything is taken apart in the program's own order.</summary>
    public void Quit()
    {
        while (_saves.TryDequeue(out var save))
            save();
        if (IsDying)
            return;
        AgentWiring.TakeApart(
            () =>
            {
                Server.Dispose();
                _connection.Dispose();
                _pen.LetGo();
                _log.Add(LogEvent.Closed);
                _log.Dispose();
            },
            () => Window.Pen.FinishSaving(TimeSpan.FromSeconds(2)), _store.Dispose, _ => { });
        IsGone = true;
        _pc.Judge.Require(Rule.UpWhenAlone, !_pc.Pen.IsDown, "It is down after Umbrapen has quit");
        _pc.Truth.EndCurrent();
    }

    /// <summary>
    /// The process ends, however that happens: only what Windows itself closes then. The program does nothing here.
    /// </summary>
    public void Dispose()
    {
        if (IsGone)
            return;
        IsGone = true;
        foreach (var line in _lines)
            line.Close();
        _store.Dispose();
        _log.Dispose();
    }

    private void CarryPackets()
    {
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            var line = _lines[i];
            line.Deliver();
            // One that the server closed is cut a second later at the latest.
            if (line.IsClosed)
                line.End();
            if (!line.IsEnded)
                continue;
            _lines.RemoveAt(i);
            _pc.Judge.Saw(Rule.ProofsAreForgotten);
        }

        _pc.Judge.Require(
            Rule.ProofsAreForgotten, Server.Proofs <= 2 * _lines.Count, $"{Server.Proofs} for {_lines.Count}");
    }

    private void RunWindow(long nowUs)
    {
        Drain();
        if (nowUs < _refreshDueUs)
            return;
        _refreshDueUs = nowUs + RefreshPeriodUs;
        Refresh();
    }

    private void Drain()
    {
        while (_posted.TryDequeue(out var action))
            action();
    }

    private void Refresh()
    {
        Drain();
        Window.Refresh();
        JudgeWindow();
    }

    private bool Write(string path, PenSettings settings)
    {
        var isSaved = false;
        _pc.SettingsBeingSaved = settings;
        Save(path, () => isSaved = SettingsFile.TryWrite(path, settings));
        if (isSaved && !IsDying)
            _pc.SavedSettings = settings;
        if (!IsDying)
            _pc.SettingsBeingSaved = null;
        return isSaved;
    }

    /// <summary>Saves a file, with whatever the day has in store for the next save.</summary>
    private void Save(string path, Action save)
    {
        var next = _pc.NextSave;
        if (!File.Exists(path) && next is NextSave.Busy or NextSave.Blocked)
            next = NextSave.Usual;
        _pc.NextSave = NextSave.Usual;
        switch (next)
        {
            case NextSave.Usual:
                save();
                break;
            case NextSave.Busy:
                Disk.HoldForAMoment(path, save);
                break;
            case NextSave.Blocked:
                using (Disk.Hold(path))
                    save();
                break;
            default:
                // Nothing that it says or does after this gets out.
                IsDying = true;
                _pc.Pen.ProgramIsKilled();
                var hasSaved = Disk.CutOff(path, save, next switch
                {
                    NextSave.KillWhileWriting => KillPoint.WhileWriting,
                    NextSave.KillBeforeReplacing => KillPoint.BeforeReplacing,
                    _ => KillPoint.AfterReplacing,
                });
                _pc.KillsWhileSaving += hasSaved ? 1 : 0;
                break;
        }
    }

    private OpenPort Listen(NetworkAdapter adapter)
    {
        Port = _pc.Listen(adapter);
        _portPlace = adapter;
        var listener = _listener = new Listener(this);
        return new OpenPort(
            new Uri($"http://{adapter.Address}:47810/"), listener.Close, () => listener.IsBroken, () => listener.Refused);
    }

    /// <summary>A stranger's connections are turned away because of where they come from.</summary>
    public void TurnAway(int count, bool isFromOutside)
    {
        _listener!.Refused += new RefusedSenders(count, isFromOutside ? count : 0);
        _hasTurnedAway |= isFromOutside;
    }

    /// <summary>The port stays open and takes no connection any more, or takes them again.</summary>
    public void BreakPort(bool isBroken) => _listener!.IsBroken = isBroken;

    /// <summary>Whether a new connection gets in.</summary>
    public bool IsPortBroken => Port is not null && _listener!.IsBroken;

    /// <summary>Ends what the real one ends, in its order (<c>PageListener.Close</c>).</summary>
    private sealed class Listener(RunningUmbrapen program)
    {
        public RefusedSenders Refused { get; set; } = new(0, 0);

        public bool IsBroken { get; set; }

        public void Close(ByeReason reason)
        {
            program.Port = null;
            program.Server.Disconnect(reason);
            program.Server.HidePairingCode();
            foreach (var line in program._lines)
                line.End();
            program.Server.Disconnect(reason);
            program._pc.Truth.EndCurrent();
            program._pc.Truth.PortClosed();
        }
    }
}
