using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// A thread that handles the messages of the pause shortcut, a lock and a sleep, and nothing else. The window's own
/// thread can wait for the disk, the port or a pen that hangs, and these must not wait with it (ADR 0016, step 3).
/// </summary>
internal sealed class MessageThread : IDisposable
{
    private readonly Dispatcher _dispatcher;

    /// <param name="crash">For an error in what a message sets off. Those of <see cref="Run{T}"/> are the caller's.</param>
    public MessageThread(CrashHandler crash)
    {
        var made = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            crash.Watch(Dispatcher.CurrentDispatcher, isWindow: false);
            made.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "messages",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = made.Task.GetAwaiter().GetResult();
    }

    /// <summary>Runs this on the thread and waits for it. A window made there gets its messages there.</summary>
    public T Run<T>(Func<T> action) => _dispatcher.Invoke(action);

    /// <inheritdoc cref="Run{T}"/>
    public void Run(Action action) => _dispatcher.Invoke(action);

    public void Dispose() => _dispatcher.InvokeShutdown();
}
