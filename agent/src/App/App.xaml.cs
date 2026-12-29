using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Umbrapen.Core;
using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>Starts the agent with its tray icon, and stops it.</summary>
#pragma warning disable CA1001 // WPF calls OnExit, not Dispose; that is where the fields are disposed.
internal sealed partial class App : Application
#pragma warning restore CA1001
{
    private const string SignalName = "Umbrapen.ShowWindow";
    private static readonly TimeSpan RefreshPeriod = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan RecordLimit = TimeSpan.FromSeconds(1);

    // The process that crashed ends itself right after it started the message.
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(10);

    private Agent? _agent;
    private TrayIcon? _tray;
    private ShowSignal? _signal;
    private MainWindow? _window;
    private DispatcherTimer? _refresh;
    private Action? _stopOutline;
    private int _isOpening;

    // Before the first window (ADR 0022). On the graphics card WPF makes a device for the windows and another one for the
    // outline, 512 handles each with a graphics driver we measured, and more seem to stay after the monitor was off
    // [NEEDS VERIFICATION]. Pictures for the iPad never went this way.
    public App() => RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

    /// <summary>Whether the real agent runs, with its pen, tray icon and window. Never in a test.</summary>
    public bool HasAgent => _agent is not null;

    /// <summary>The event log, once the agent begins to start.</summary>
    public EventLog? Events { get; private set; }

    /// <summary>For a copy that was started as administrator.</summary>
    public void Refuse() => Stop("Umbrapen doesn't run as administrator. Please start it normally.");

    /// <summary>For a copy that doesn't know which folder is its own. It writes nothing.</summary>
    public void RefuseWithoutFolder() => Stop(
        "Umbrapen didn't start, because Windows didn't say clearly where Umbrapen keeps its files. Nothing was changed. "
        + "Please try again. If that doesn't help, restart Windows.");

    /// <param name="folder">Where this copy keeps everything.</param>
    /// <param name="crash">For what nobody catches.</param>
    /// <param name="crashReports">What Windows said about leaving the memory out of crash reports.</param>
    public void StartAgent(OwnFolder folder, CrashHandler crash, CrashReports crashReports)
    {
        DeviceStore store;
        try
        {
            store = DeviceStore.Open(Path.Combine(folder.Place, "devices.dat"), TimeProvider.System);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (ShowSignal.TryAsk(SignalFor(folder)))
                Shutdown();
            else
                Stop("Umbrapen's list of iPads can't be opened. Another program may be using it. Please try again.");
            return;
        }

        Events = new EventLog(Path.Combine(folder.Place, EventLog.FileName), TimeProvider.System);
        _agent = new Agent(
            store, Events, folder.Place, action => Dispatcher.BeginInvoke(action), crash, crashReports);
        Show(_agent, _agent.Window, folder);
    }

    /// <summary>
    /// Shows the message after a crash and nothing else: no pen, no port, no tray icon, and the list of iPads stays
    /// free for the copy that "Start again" starts.
    /// </summary>
    /// <param name="after">What the copy that crashed said.</param>
    /// <param name="own">This copy's own folder, or null when it isn't clear.</param>
    /// <param name="crashed">The folder of the copy that crashed, or null when it isn't clear.</param>
    public void ShowCrash(AfterProblem after, OwnFolder? own, OwnFolder? crashed)
    {
        var log = LogIn(crashed);
        var report = new ReportModel(
            () => log?.Read(), () => log?.TryDelete() ?? false, MonitorSize.ReadAll, Clipboard.SetText,
            Clipboard.GetText, TimeProvider.System, refused: null);
        var window = new CrashWindow(new CrashModel(
            after.IsPenUp, () => Task.Run(() => after.Crashed?.WaitForEnd(EndLimit) ?? true),
            () => CrashMessage.StartAgain(own, crashed), report));
        window.Closed += (_, _) => Shutdown();
        window.Open();
    }

    /// <summary>After a crash, on the thread that failed: lets go of the pen, for good. It may throw.</summary>
    public void LiftPen() => _agent?.LiftPen();

    /// <summary>The same without the sessions, on another thread, when that takes too long. It may throw.</summary>
    public void LiftPenAlone() => _agent?.LiftPenAlone();

    /// <summary>After a crash: takes the outline off the monitor, and the tray icon, which would stay behind.</summary>
    public void ClearScreen() => Dispatcher.Invoke(() =>
    {
        _stopOutline?.Invoke();
        _tray?.Dispose();
    });

    /// <summary>
    /// Writes the entry about a crash, through the event log when there is one. Nothing without a folder. It may throw.
    /// </summary>
    public static void Record(EventLog? events, OwnFolder? folder, LogEvent what)
    {
        if (events is null)
            LogIn(folder)?.Add(what);
        else
            events.TryAddLast(what, RecordLimit);
    }

    /// <summary>The event log's file in this folder, for a crash. Nothing without a folder.</summary>
    internal static CrashLog? LogIn(OwnFolder? folder) =>
        folder is null ? null : new CrashLog(Path.Combine(folder.Place, EventLog.FileName), TimeProvider.System);

    /// <summary>A name for each kind of copy, so that starting one never shows the other's window.</summary>
    internal static string SignalFor(OwnFolder folder) =>
        folder.Family is null ? SignalName : $"{SignalName}.{folder.Family}";

    private void Show(Agent agent, WindowModel model, OwnFolder folder)
    {
        _window = new MainWindow(model);
        _tray = new TrayIcon(model, _window.Open, Quit);
        _window.Hidden += _tray.ExplainHiding;
        _signal = ShowSignal.TryCreate(SignalFor(folder), OnAsked);
        model.SetPauseShortcut(agent.RegisterPauseKey());
#if DEBUG
        // Both here and not in the windows themselves: a test that makes one must never open it.
        model.NeedsAttention += _window.Open;
        MirrorSign.Follow(model, new SignFile(Path.Combine(folder.Place, "sign.json")));
#endif
        _window.Open();

        model.PropertyChanged += (_, e) =>
        {
            if (model.Tells(e.PropertyName) && !_window.IsOnScreen)
                _tray.PointToNotice();
        };
        _refresh = new DispatcherTimer(RefreshPeriod, DispatcherPriority.Normal, OnTick, Dispatcher);
        _refresh.Start();
        _stopOutline = ViewOutline.Follow(() => agent.View, new SystemClock());

        void OnTick(object? sender, EventArgs e)
        {
            model.Refresh();
            _tray.Refresh();
        }
    }

    // On another thread. One request at a time, however often another program asks.
    private void OnAsked()
    {
        if (Interlocked.Exchange(ref _isOpening, 1) == 1)
            return;
        // After the user's own clicks and keys, so that many requests can't hold those up.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            Volatile.Write(ref _isOpening, 0);
            _window?.Open();
        });
    }

    private void Quit()
    {
        _window?.IsQuitting = true;
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _window?.IsQuitting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // The pen first: nothing that fails here may leave it down.
        try
        {
            _agent?.Dispose();
        }
        finally
        {
            _signal?.Dispose();
            _tray?.Dispose();
        }

        base.OnExit(e);
    }

    // Before there is an agent, so there is no pen to let go of.
    private void Stop(string reason)
    {
        MessageBox.Show(reason, "Umbrapen", MessageBoxButton.OK, MessageBoxImage.Warning);
        Shutdown(1);
    }
}
