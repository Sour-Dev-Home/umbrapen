using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The event log's file without the program that keeps it: for an error before there is an <see cref="EventLog"/>, and
/// for the message after a crash. It never tidies the file up, because a new copy may be running and use it.
/// </summary>
internal sealed class CrashLog(string path, TimeProvider time)
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    private readonly EventFile _file = new(path);

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    /// <summary>Writes one entry now. It may throw or take long.</summary>
    public void Add(LogEvent what) => _file.Add(new EventLine(UtcNow, what, StrokeLoss.None), UtcNow);

    /// <summary>The events, the oldest first, or null when they can't be read, or not in time.</summary>
    public IReadOnlyList<EventLine>? Read()
    {
        IReadOnlyList<EventLine>? lines = null;
        return Bounded.TryRun(() => lines = _file.Read(UtcNow), Limit) ? lines : null;
    }

    /// <summary>Deletes the file. False when that didn't work, or not in time.</summary>
    public bool TryDelete() => Bounded.TryRun(_file.Delete, Limit);
}
