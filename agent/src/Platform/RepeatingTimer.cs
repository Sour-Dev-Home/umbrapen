namespace Umbrapen.Platform;

/// <summary>
/// Calls an action at a steady pace on a thread of its own, one call at a time. An action that throws is reported and
/// called again at the next turn, because the pen's watchdog must never stop by accident.
/// </summary>
public sealed class RepeatingTimer : IDisposable
{
    private readonly ManualResetEvent _stop = new(false);
    private readonly WaitableTimer _turns;
    private readonly WaitableTimer _extraTurn = new();

    // Never held while something waits.
    private readonly Lock _waking = new();
    private readonly Thread _thread;
    private readonly Action _action;
    private readonly Action<Exception> _onError;
    private bool _disposed;

    /// <param name="name">The thread's name, for debugging.</param>
    /// <param name="periodMs">The time between two calls. Turns missed by a slow action are skipped.</param>
    /// <param name="action">What to call.</param>
    /// <param name="onError">Told about each exception, on the timer's thread. It must not throw.</param>
    /// <exception cref="System.ComponentModel.Win32Exception">Windows refused to create the timer.</exception>
    public RepeatingTimer(string name, int periodMs, Action action, Action<Exception> onError)
    {
        (_action, _onError) = (action, onError);
        _turns = new WaitableTimer(periodMs);
        _thread = new Thread(Run) { Name = name, IsBackground = true };
        _thread.Start();
    }

    /// <summary>
    /// Asks for one call more, this many microseconds from now, on the same thread. A newer wish takes the place of the
    /// one before. From any thread, and it never waits for the action. When Windows refuses, the usual turns still come.
    /// </summary>
    public void WakeAfter(long us)
    {
        lock (_waking)
        {
            if (!_disposed)
                _ = _extraTurn.TurnOnceAfter(us);
        }
    }

    /// <summary>Waits for a call that is under way; none starts afterwards. Not to be called by the action.</summary>
    public void Dispose()
    {
        lock (_waking)
        {
            if (_disposed)
                return;
            _disposed = true;
        }

        _stop.Set();
        _thread.Join();
        _turns.Dispose();
        _extraTurn.Dispose();
        _stop.Dispose();
    }

    private void Run()
    {
        // The stop comes first: when both are ready, the lower index wins.
        WaitHandle[] signals = [_stop, _turns, _extraTurn];
        while (WaitHandle.WaitAny(signals) != 0)
        {
            try
            {
                _action();
            }
#pragma warning disable CA1031 // Any exception: a timer that stops would leave the pen down (threat 8).
            catch (Exception e)
#pragma warning restore CA1031
            {
                _onError(e);
            }
        }
    }
}
