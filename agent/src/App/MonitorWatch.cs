using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>
/// Reads the main monitor over and over on a thread of its own, for the server's tick (<see cref="MonitorReadings"/>).
/// <see cref="AgentWiring.FollowTheMonitor"/> starts it.
/// </summary>
/// <param name="read">Asks Windows. It may wait, or never come back.</param>
/// <param name="clock">The time.</param>
/// <param name="onError">Told about each reading that threw, on the thread that reads. It must not throw.</param>
internal sealed class MonitorWatch(Func<MonitorPlace?> read, IClock clock, Action<Exception> onError) : IDisposable
{
    // Twice for each tick, so that the pen follows another resolution within about 150 ms.
    private const int PeriodMs = 50;

    // How long the end waits for a reading. Its thread is a background thread, so it can't keep the process alive.
    private static readonly TimeSpan _endLimit = TimeSpan.FromSeconds(1);

    private readonly MonitorReadings _readings = new(read, clock);
    private RepeatingTimer? _timer;

    /// <summary>The main monitor, or null when nobody knows. From any thread, and it never waits.</summary>
    public MonitorPlace? Newest => _readings.Newest;

    /// <summary>Begins to read. Once.</summary>
    public void Start() => _timer = new RepeatingTimer("monitor", PeriodMs, _readings.Read, onError);

    /// <summary>
    /// No reading starts afterwards. One that hangs is left behind: the store of the paired devices is let go after this,
    /// and without that Umbrapen couldn't start again.
    /// </summary>
    public void Dispose()
    {
        if (_timer is { } timer)
            _ = Bounded.TryRun(timer.Dispose, _endLimit);
    }
}
