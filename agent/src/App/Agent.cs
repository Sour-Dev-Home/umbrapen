using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Injection;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
#if DEBUG
using Umbrapen.Platform.Capture;
#endif

namespace Umbrapen.App;

/// <summary>Puts the agent's parts together, and takes them apart in the order that never leaves the pen down.</summary>
internal sealed class Agent : IDisposable
{
    private const int PenPeriodMs = 10;
    private const int ServerPeriodMs = 100;
    private const int ConnectionPeriodMs = 1000;

    // Far more than a write of a few hundred bytes takes, and short enough that Quit doesn't seem to hang.
    private static readonly TimeSpan LastSaveLimit = TimeSpan.FromSeconds(2);

    private readonly DeviceStore _store;
    private readonly SyntheticPointerSink _sink;
    private readonly PenInput _pen;
    private readonly SessionServer _server;
    private readonly Connection _connection;
    private readonly Action<Action> _post;
    private readonly MessageThread _messages;
    private readonly DesktopWatch _desktopWatch;
    private readonly RepeatingTimer _penTimer;
    private readonly RepeatingTimer _serverTimer;
    private readonly RepeatingTimer _connectionTimer;
    private readonly EventLog _events;
#if DEBUG
    private readonly StrokeLog? _strokeLog;
#endif
    private PauseHotkey? _pauseKey;
    private int _errors;
    private bool _disposed;

    /// <param name="store">The paired devices. The agent disposes it.</param>
    /// <param name="events">The event log. The agent disposes it.</param>
    /// <param name="settingsPath">The file with what the user chose about the pen.</param>
    /// <param name="post">Runs an action on the window's thread later.</param>
    /// <param name="crash">For what nobody catches on the thread for messages.</param>
    /// <param name="crashReports">Whether crash reports leave the memory out. Without that, no mirroring.</param>
    public Agent(
        DeviceStore store, EventLog events, string settingsPath, Action<Action> post, CrashHandler crash,
        CrashReports crashReports)
    {
        (_store, _events, _post, _messages) = (store, events, post, new MessageThread(crash));
        var clock = new SystemClock();
        var monitor = MainScreen();
        _sink = new SyntheticPointerSink(monitor);
#if DEBUG
        var delay = new DelayStats(
            () => new GcPauses(GC.CollectionCount(0), (long)GC.GetTotalPauseDuration().TotalMicroseconds));
#else
        DelayStats? delay = null;
#endif
        var desktop = new Desktop();
        var pen = _pen = new PenInput(_sink, monitor, clock, delay, desktop);
        var prompt = new PostedPrompt(post);
        var taps = new TapKeys(new SyntheticKeyboard(), clock);
        events.Add(LogEvent.Started);
        _server = new SessionServer(store, pen, prompt, clock, desktop, delay, taps) { Happened = events.Add };
        var addLost = AgentWiring.LostStrokes(_server, events.AddLost);
        StrokeWatch? watch = null;
#if DEBUG
        MirrorTimings? timings = null;
        var arguments = Environment.GetCommandLineArgs();
        _strokeLog = StrokeLog.For(arguments, Path.GetTempPath(), addLost);
        watch = _strokeLog?.Watch;
        var isScreen = MirrorOption.IsScreenAsked(arguments);
        if (isScreen || MirrorOption.IsAsked(arguments))
        {
            timings = new MirrorTimings();
            var tell = AgentWiring.Notices(post, () => Window!);
            AgentWiring.TurnOnMirroring(
                crashReports,
                () =>
                {
                    if (isScreen)
                        Enable(agreed => new ScreenPictures(agreed, DuplicatedMonitor.Open, () => pen.View));
                    else
                        Enable(agreed => new MadeUpPictures(agreed, () => pen.View));
                },
                tell);

            // 1 ms turns: a picture is due every 16.7 ms.
            void Enable<TSource>(Func<MirrorScope, TSource> pictures)
                where TSource : class, INamedPictureSource => _server.EnableMirroring(
                    pictures, AgentWiring.PenReach(MainMonitor.Read, monitor), () => Window!.SignSaysSeen(post),
                    timings, AgentWiring.MirrorFailures(tell), () => new WaitableTimer(1),
                    AgentWiring.MirrorLosses(tell));
        }
#endif
        pen.Watch = _server.Watch = watch ?? new StrokeWatch(addLost, _ => { });
        // Everything goes on after an error, and the user hears about the first one.
        void OnError(Exception e)
        {
            _server.SayPenFailed();
            if (Interlocked.Exchange(ref _errors, 1) != 0)
                return;
            post(() => Window!.Report(AgentWiring.PenProblem));
        }

        _connection = new Connection(
            _server, store, clock, ConnectionParts.Real(_server, clock, OnError),
            problem => post(() => Window!.Explain(problem)));
        Window = new WindowModel(
            _server, store, clock, _connection,
            new PenModel(
                settingsPath, ChosenSettings.For(pen.Choose, taps),
                new PenGuard(clock, () => _server.Status.LastPenInputUs), pressing: () => pen.Pressing01),
#if DEBUG
            new DelayModel(delay, DelayFolderBeside(settingsPath), () => taps.CountedWhileOff, timings),
#endif
            new ReportModel(
                events.Read, events.TryDelete, MonitorSize.ReadAll, System.Windows.Clipboard.SetText,
                System.Windows.Clipboard.GetText, TimeProvider.System, () => _connection.Refused.All));
        prompt.Window = Window;
        // A notice of its own, so that it doesn't use up the one report of a later error.
        _desktopWatch = _messages.Run(
            () => new DesktopWatch(_server, OnError, AgentWiring.Notices(post, () => Window!)));
        AgentWiring.WaitFromTheStart(_server, _connection);
        _penTimer = new RepeatingTimer("pen watchdog", PenPeriodMs, pen.Tick, OnError);
        // A touch that waits is sent when it is due, and not up to 10 ms later.
        pen.Wake = _penTimer.WakeAfter;
        _serverTimer = new RepeatingTimer("sessions", ServerPeriodMs, _server.Tick, OnError);
        // Its own thread, because closing the port can take 2 s.
        _connectionTimer = new RepeatingTimer("connection", ConnectionPeriodMs, _connection.Tick, OnError);
    }

    public WindowModel Window { get; }

    /// <summary>What the iPad covers now, or null without a session. It never waits.</summary>
    public PenView? View => _pen.View;

    /// <summary>Starts to listen for the pause shortcut. False when another program already uses it.</summary>
    public bool RegisterPauseKey()
    {
        var pressed = AgentWiring.PauseKey(
            () => _server.StopPictures(LogEvent.ScreenPaused), _post, () => Window.SetPaused(!Window.IsPaused));
        _pauseKey = _messages.Run(() => new PauseHotkey(pressed));
        return _pauseKey.IsRegistered;
    }

    /// <summary>
    /// After a crash: lets go of the pen, and nothing can move it again. Nothing else, because the rest waits for
    /// threads that may be the one that failed. It may throw.
    /// </summary>
    public void LiftPen() => AgentWiring.LetGo(_server, _pen);

    /// <summary>
    /// The same without the server, whose lock another thread may hold and never give back. It may throw, or hang when
    /// that thread also holds the pen's.
    /// </summary>
    public void LiftPenAlone() => _pen.LetGo();

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        // A disk that hangs keeps the old file, whole.
        AgentWiring.TakeApart(
            ReleasePen, () => Window.Pen.FinishSaving(LastSaveLimit), _store.Dispose, ExitNotice.Show);
    }

    private void ReleasePen()
    {
        try
        {
            // First, because it lifts the pen; the open port then has nothing left to reach.
            _server.Dispose();
        }
        finally
        {
            try
            {
                _connectionTimer.Dispose();
                _connection.Dispose();
            }
            finally
            {
                _serverTimer.Dispose();
                _penTimer.Dispose();
                // Removing the pen's device ends a contact even when no lift worked.
                _sink.Dispose();
                _messages.Run(() =>
                {
                    _desktopWatch.Dispose();
                    _pauseKey?.Dispose();
                });
                _messages.Dispose();
#if DEBUG
                // Last: the end of the session above left its count to write.
                _strokeLog?.Dispose();
#endif
                _events.Add(LogEvent.Closed);
                _events.Dispose();
            }
        }
    }

#if DEBUG
    private static DelayFiles DelayFolderBeside(string settingsPath) => new(
        Path.Combine(Path.GetDirectoryName(settingsPath)!, "delay"), TimeProvider.System,
        folder => Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose());
#endif

    // [NEEDS VERIFICATION] On a PC with a screen to the left of or above the main one: injection counts from the
    // corner of all screens together, window positions from the main screen's.
    private static PenRegion MainScreen()
    {
        var all = SystemInformation.VirtualScreen;
        var main = Screen.PrimaryScreen!.Bounds;
        return new PenRegion(main.Left - all.Left, main.Top - all.Top, main.Width, main.Height);
    }
}
