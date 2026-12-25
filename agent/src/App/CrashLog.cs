using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// The event log's file without the program that keeps it: for an error before there is an <see cref="EventLog"/>, and
/// for the message after a crash. It never tidies the file up, because a new copy may be running and use it.
/// </summary>
/// <param name="path">The event log's file.</param>
/// <param name="time">The PC's time.</param>
/// <param name="fileLimit">How long to wait for the file, usually 1 s. Only tests give one, for a busy PC.</param>
internal sealed class CrashLog(string path, TimeProvider time, TimeSpan? fileLimit = null)
{
    private readonly TimeSpan _limit = fileLimit ?? TimeSpan.FromSeconds(1);
    private readonly EventFile _file = new(path);

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    /// <summary>Writes one entry now. It may throw or take long.</summary>
    public void Add(LogEvent what) => _file.Add(new EventLine(UtcNow, what, StrokeLoss.None), UtcNow);

    /// <summary>The events, the oldest first, or null when they can't be read, or not in time.</summary>
    public IReadOnlyList<EventLine>? Read()
    {
        IReadOnlyList<EventLine>? lines = null;
        return Bounded.TryRun(() => lines = _file.Read(UtcNow), _limit) ? lines : null;
    }

    /// <summary>Deletes the file. False when that didn't work, or not in time.</summary>
    public bool TryDelete() => Bounded.TryRun(_file.Delete, _limit);
}
