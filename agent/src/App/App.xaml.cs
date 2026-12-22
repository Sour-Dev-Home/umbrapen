using System.IO;
using System.Windows;
using System.Windows.Threading;
using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>Starts the agent with its tray icon, and stops it.</summary>
#pragma warning disable CA1001 // WPF calls OnExit, not Dispose; that is where the fields are disposed.
internal sealed partial class App : Application
#pragma warning restore CA1001
{
    private const string SignalName = "Umbrapen.ShowWindow";
    private static readonly TimeSpan RefreshPeriod = TimeSpan.FromMilliseconds(250);

    private Agent? _agent;
    private TrayIcon? _tray;
    private PauseHotkey? _hotkey;
    private ShowSignal? _signal;
    private MainWindow? _window;
    private DispatcherTimer? _refresh;
    private int _isOpening;
    private bool _isStopping;

    /// <summary>Whether the real agent runs, with its pen, tray icon and window. Never in a test.</summary>
    public bool HasAgent => _agent is not null;

    public void StartAgent()
    {
        DispatcherUnhandledException += OnUnhandled;
        if (Environment.IsPrivilegedProcess)
        {
            Stop("Umbrapen doesn't run as administrator. Please start it normally.");
            return;
        }

        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Umbrapen");
        DeviceStore store;
        try
        {
            store = DeviceStore.Open(Path.Combine(folder, "devices.dat"), TimeProvider.System);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (ShowSignal.TryAsk(SignalName))
                Shutdown();
            else
                Stop("Umbrapen's list of iPads can't be opened. Another program may be using it. Please try again.");
            return;
        }

        _agent = new Agent(store, Path.Combine(folder, "settings.json"), action => Dispatcher.BeginInvoke(action));
        Show(_agent.Window);
    }

    private void Show(WindowModel model)
    {
        _window = new MainWindow(model);
        _tray = new TrayIcon(model, _window.Open, Quit);
        _window.Hidden += _tray.ExplainHiding;
        _signal = ShowSignal.TryCreate(SignalName, OnAsked);
        _hotkey = new PauseHotkey(() => model.SetPaused(!model.IsPaused));
        model.SetPauseShortcut(_hotkey.IsRegistered);
        _window.Open();

        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WindowModel.Notice) && model.Notice is not null && !_window.IsOnScreen)
                _tray.PointToNotice();
        };
        _refresh = new DispatcherTimer(RefreshPeriod, DispatcherPriority.Normal, (_, _) => model.Refresh(), Dispatcher);
        _refresh.Start();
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
            _hotkey?.Dispose();
            _tray?.Dispose();
        }

        base.OnExit(e);
    }

    // The process's one handler for the unexpected: it takes the pen away and ends the app, because nobody knows what
    // still works.
    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Stop($"Umbrapen has to close because of an unexpected error ({e.Exception.GetType().Name}).");
    }

    private void Stop(string reason)
    {
        // The message box goes on handling messages, so another error can arrive behind it.
        if (_isStopping)
            return;
        _isStopping = true;
        _refresh?.Stop();
        _window?.IsQuitting = true;
        try
        {
            _agent?.Dispose();
        }
#pragma warning disable CA1031 // The app ends anyway, and the user must still hear why.
        catch (Exception error)
#pragma warning restore CA1031
        {
            reason += $"\n\nThe pen may not have been let go ({error.GetType().Name}). If it is stuck, restart Windows.";
        }

        // Before the message, so that a new copy started behind it gets both.
        _signal?.Dispose();
        _signal = null;
        _hotkey?.Dispose();
        _hotkey = null;
        MessageBox.Show(reason, "Umbrapen", MessageBoxButton.OK, MessageBoxImage.Warning);
        Shutdown(1);
    }
}
