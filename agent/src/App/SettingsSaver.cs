using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Saves the pen settings away from the window's thread, so that a disk that hangs holds up neither Pause nor
/// Ctrl+Alt+P. One write at a time; a choice made meanwhile waits, and only the latest one is written.
/// </summary>
/// <param name="write">Writes the settings; false when it couldn't.</param>
/// <param name="nowUs">The time now in microseconds, to tell a slow write.</param>
/// <param name="run">Runs the writing. Null means a thread of its own, which doesn't keep the program alive.</param>
internal sealed class SettingsSaver(Func<PenSettings, bool> write, Func<long> nowUs, Action<Action>? run = null)
{
    // Far longer than a write of a few hundred bytes takes.
    private const long SlowUs = 2_000_000;

    // A plain object, not a Lock: Wait needs Monitor's signal.
    private readonly object _gate = new();
    private bool _isWriting;
    private long _startedUs;
    private PenSettings? _next;
    private volatile bool _hasFailed;

    /// <summary>Whether the last write that ended, or the last try to start one, couldn't save.</summary>
    public bool HasFailed => _hasFailed;

    /// <summary>Whether the write under way has taken long.</summary>
    public bool IsSlow
    {
        get
        {
            lock (_gate)
                return _isWriting && nowUs() - _startedUs > SlowUs;
        }
    }

    /// <summary>Returns at once.</summary>
    public void Save(PenSettings settings)
    {
        lock (_gate)
        {
            _next = settings;
            if (_isWriting)
                return;
            _isWriting = true;
            _startedUs = nowUs();
        }

        try
        {
            (run ?? OnOwnThread)(WriteAll);
        }
#pragma warning disable CA1031 // Whatever kept the thread from starting, nothing was saved, and the next choice tries again.
        catch (Exception)
#pragma warning restore CA1031
        {
            lock (_gate)
            {
                (_isWriting, _next, _hasFailed) = (false, null, true);
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>
    /// Waits this long at most for the writing to end. True when the latest settings are in the file then.
    /// </summary>
    public bool Wait(TimeSpan limit)
    {
        lock (_gate)
            return (!_isWriting || Monitor.Wait(_gate, limit)) && !_hasFailed;
    }

    private static void OnOwnThread(Action writing) =>
        new Thread(() => writing()) { Name = "pen settings", IsBackground = true }.Start();

    private void WriteAll()
    {
        while (true)
        {
            PenSettings settings;
            lock (_gate)
            {
                if (_next is null)
                {
                    _isWriting = false;
                    Monitor.PulseAll(_gate);
                    return;
                }

                (settings, _next) = (_next, null);
                _startedUs = nowUs();
            }

            try
            {
                _hasFailed = !write(settings);
            }
#pragma warning disable CA1031 // An error on this thread would end the program without letting go of the pen.
            catch (Exception)
#pragma warning restore CA1031
            {
                _hasFailed = true;
            }
        }
    }
}
