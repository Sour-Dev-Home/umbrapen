using System.Windows.Forms;
using Umbrapen.Core.Pen;
using Umbrapen.Injection;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>Puts the agent's parts together, and takes them apart in the order that never leaves the pen down.</summary>
internal sealed class Agent : IDisposable
{
    private const int PenPeriodMs = 10;
    private const int ServerPeriodMs = 100;

    // There is no listener yet, so the QR code leads nowhere.
    private static readonly Uri Client = new("http://localhost/");

    private readonly DeviceStore _store;
    private readonly SyntheticPointerSink _sink;
    private readonly SessionServer _server;
    private readonly RepeatingTimer _penTimer;
    private readonly RepeatingTimer _serverTimer;
    private int _errors;
    private bool _disposed;

    /// <param name="store">The paired devices. The agent disposes it.</param>
    /// <param name="post">Runs an action on the window's thread later.</param>
    public Agent(DeviceStore store, Action<Action> post)
    {
        _store = store;
        var clock = new SystemClock();
        _sink = new SyntheticPointerSink(MainScreen());
        var pen = new PenInput(_sink, MainScreen(), clock);
        var prompt = new PostedPrompt(post);
        _server = new SessionServer(store, pen, prompt, clock);
        Window = new WindowModel(_server, store, clock, Client);
        prompt.Window = Window;
        // Both go on after an error, and the user hears about the first one.
        void OnError(Exception e)
        {
            if (Interlocked.Exchange(ref _errors, 1) == 0)
                post(() => Window.Report($"The pen had a problem ({e.GetType().Name}). If it doesn't draw, restart Umbrapen."));
        }

        _penTimer = new RepeatingTimer("pen watchdog", PenPeriodMs, pen.Tick, OnError);
        _serverTimer = new RepeatingTimer("sessions", ServerPeriodMs, _server.Tick, OnError);
    }

    public WindowModel Window { get; }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            _server.Dispose();
        }
        finally
        {
            _serverTimer.Dispose();
            _penTimer.Dispose();
            // Removing the pen's device ends a contact even when no lift worked.
            _sink.Dispose();
            _store.Dispose();
        }
    }

    // [NEEDS VERIFICATION] On a PC with a screen to the left of or above the main one: injection counts from the
    // corner of all screens together, window positions from the main screen's.
    private static PenRegion MainScreen()
    {
        var all = SystemInformation.VirtualScreen;
        var main = Screen.PrimaryScreen!.Bounds;
        return new PenRegion(main.Left - all.Left, main.Top - all.Top, main.Width, main.Height);
    }
}
