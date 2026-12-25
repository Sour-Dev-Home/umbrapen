using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// The process's one handler for the unexpected, on whatever thread it happens. Nobody knows what still works then, and
/// .NET ends a process whose background thread failed. So it lets go of the pen, has another process say what happened,
/// and ends this one.
/// </summary>
/// <param name="steps">What it does, one after the other.</param>
/// <param name="patience">How many times its limits it waits. Only tests give more than 1, for a busy PC.</param>
#pragma warning disable CA1001 // It lives as long as the process, and a thread may wait here until that ends.
internal sealed class CrashHandler(CrashSteps steps, int patience = 1)
#pragma warning restore CA1001
{
    /// <summary>Longer than a lift takes. After that the process ends anyway, and Windows takes its pen away.</summary>
    internal static readonly TimeSpan LiftLimit = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan LiftAloneLimit = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ClearLimit = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RecordLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShowLimit = TimeSpan.FromSeconds(5);

    private readonly ManualResetEventSlim _hasLifted = new();
    private readonly ManualResetEventSlim _hasCleared = new();
    private readonly ManualResetEventSlim _hasEnded = new();
    private int _failedThread;
    private bool _isPenUp;

    /// <summary>
    /// Handles what nobody caught on any thread of the process. Called once, on the window's thread. A stack overflow,
    /// a fail-fast and an access violation in native code never get here: Windows ends the process at once.
    /// </summary>
    public void WatchProcess()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Handle(e.ExceptionObject as Exception, isWindow: false);
        // The tray icon's. Without this, Windows Forms shows a window of its own with the stack trace.
        System.Windows.Forms.Application.ThreadException += (_, e) => Handle(e.Exception, isWindow: true);
        Watch(Dispatcher.CurrentDispatcher, isWindow: true);
    }

    /// <summary>Handles what nobody caught on this dispatcher's thread.</summary>
    public void Watch(Dispatcher dispatcher, bool isWindow) => dispatcher.UnhandledException += (_, e) =>
    {
        e.Handled = true;
        Handle(e.Exception, isWindow);
    };

    /// <summary>
    /// Ends the program because of this error. Only the first one counts. It is called on the thread that failed and
    /// keeps it: when the handler of a background thread returns, .NET ends the process before the message is there.
    /// </summary>
    public void Handle(Exception? error, bool isWindow)
    {
        var thread = Environment.CurrentManagedThreadId;
        var first = Interlocked.CompareExchange(ref _failedThread, thread, 0);
        if (first != 0)
        {
            // An error of the steps themselves, on their own thread: they go on.
            if (first != thread)
                _hasEnded.Wait();
            return;
        }

        new Thread(() => Finish(error, isWindow)) { Name = "crash" }.Start();
        // Here and not on that thread: this one still holds the locks it held when it failed, because .NET runs no
        // "finally" before an unhandled exception's handler. Nobody else could lift the pen.
        _isPenUp = Try(steps.Lift);
        _hasLifted.Set();
        _ = Try(steps.Clear);
        _hasCleared.Set();
        _hasEnded.Wait();
    }

    private void Finish(Exception? error, bool isWindow)
    {
        try
        {
            var isPenUp = _hasLifted.Wait(LiftLimit * patience)
                ? _isPenUp
                : Bounded.TryRun(steps.LiftAlone, LiftAloneLimit * patience);
            _hasCleared.Wait(ClearLimit * patience);
            Bounded.TryRun(() => steps.Record(CrashPlace.Of(error, isWindow)), RecordLimit * patience);
            if (steps.Show is not { } show || !Bounded.TryRun(() => show(isPenUp), ShowLimit * patience))
            {
                // Time to read a box that ends with the program. But a pen that may be down goes first: the end of the
                // program usually lifts it.
                Bounded.TryRun(() => steps.ShowPlainly(isPenUp), isPenUp ? ExitNotice.BoxLimit + ShowLimit : ShowLimit);
            }
        }
        finally
        {
            steps.End();
            _hasEnded.Set();
        }
    }

    private static bool Try(Action step)
    {
        try
        {
            step();
            return true;
        }
#pragma warning disable CA1031 // The program ends anyway, and the user must still hear of it.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }
}
