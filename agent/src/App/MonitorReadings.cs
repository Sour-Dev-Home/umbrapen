using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The newest reading of the main monitor, for the server's tick, which must not wait for Windows: a change of the
/// monitors may hold up the calls that read them [NEEDS VERIFICATION]. A thread of its own calls <see cref="Read"/>.
/// </summary>
/// <param name="read">Asks Windows. It may wait.</param>
/// <param name="clock">The time.</param>
internal sealed class MonitorReadings(Func<MonitorPlace?> read, IClock clock)
{
    /// <summary>As long as the ticks may be missing. An older reading says nothing any more.</summary>
    public const long CountsForUs = 1_000_000;

    private volatile Reading? _newest;

    /// <summary>The main monitor, or null when nobody knows. From any thread, and it never waits.</summary>
    public MonitorPlace? Newest =>
        _newest is { } reading && clock.NowMicros - reading.FromUs <= CountsForUs ? reading.Place : null;

    /// <summary>Asks Windows once more.</summary>
    public void Read()
    {
        // Before the call: a reading is as old as its beginning, however long Windows took.
        var fromUs = clock.NowMicros;
        _newest = new Reading(read(), fromUs);
    }

    private sealed record Reading(MonitorPlace? Place, long FromUs);
}
