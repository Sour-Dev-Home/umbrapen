using System.IO;

namespace Umbrapen.App;

/// <summary>
/// How a second start asks the running copy to show its window. It carries no data. Another program of the user can
/// use it too: to show the window, or to take the name first, and then a second start only shows an error.
/// </summary>
internal sealed class ShowSignal : IDisposable
{
    private readonly EventWaitHandle _signal;
    private readonly RegisteredWaitHandle _wait;

    private ShowSignal(EventWaitHandle signal, Action asked)
    {
        _signal = signal;
        _wait = ThreadPool.RegisterWaitForSingleObject(
            _signal, (_, _) => asked(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>
    /// Starts to listen. Nothing when another program already uses the name: the app works without this, and an event
    /// made by somebody else may never stop asking.
    /// </summary>
    /// <param name="name">Without a prefix, so it belongs to the user's own Windows session.</param>
    /// <param name="asked">Called on another thread at each request.</param>
    public static ShowSignal? TryCreate(string name, Action asked)
    {
        try
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var isOurs);
            if (isOurs)
                return new ShowSignal(signal, asked);
            signal.Dispose();
        }
        catch (Exception error) when (IsNameTaken(error))
        {
        }

        return null;
    }

    /// <summary>Asks the running copy. False when there is none, or it can't be reached.</summary>
    public static bool TryAsk(string name)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(name, out var signal))
                return false;
            using (signal)
                return signal.Set();
        }
        catch (Exception error) when (IsNameTaken(error))
        {
            return false;
        }
    }

    private static bool IsNameTaken(Exception error) =>
        error is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException;

    public void Dispose()
    {
        _ = _wait.Unregister(null);
        _signal.Dispose();
    }
}
