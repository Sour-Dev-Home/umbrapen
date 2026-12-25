using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Remembers for 7 days what happened to the connection, the pen and the PC's screen on the iPad. It stays on this PC,
/// and holds what <see cref="EventLine"/> can hold. Any thread may add to it: none waits for the disk.
/// </summary>
internal sealed class EventLog : IDisposable
{
    public const string FileName = "events.log";

    // Per kind of source, so that a client that makes strokes up can't push out the rest. All of them together stay
    // under the file's size for 7 days, so nothing that a client does makes an entry go early (EventLogTests). It can
    // use up its own kind's places, though: then real events of that kind are missing. A restart begins them again.
    internal const int MostInAStretch = 40;
    internal static readonly TimeSpan Stretch = TimeSpan.FromHours(4);

    private static readonly TimeSpan TrimEvery = TimeSpan.FromHours(1);

    // The window waits for these two.
    private readonly TimeSpan _readLimit;
    private readonly TimeSpan _deleteLimit;

    private readonly Lock _turn = new();
    private readonly RateLimit[] _limits;
    private readonly RateLimit _leftOut;
    private readonly EventFile _file;
    private readonly TimeProvider _time;
    private readonly WriteQueue<(LogEvent What, StrokeLoss Loss)> _queue;
    private readonly ITimer _trim;

    /// <param name="path">The file. It is made with the first event.</param>
    /// <param name="time">The PC's time: without it nobody knows when 7 days are over.</param>
    /// <param name="fileLimit">
    /// How long to wait for the file. Only tests give one, because a busy PC may take longer than the usual limits:
    /// 1 s, and 2 s to delete.
    /// </param>
    public EventLog(string path, TimeProvider time, TimeSpan? fileLimit = null)
    {
        (_file, _time) = (new EventFile(path), time);
        (_readLimit, _deleteLimit) = (fileLimit ?? TimeSpan.FromSeconds(1), fileLimit ?? TimeSpan.FromSeconds(2));
        _limits = [.. Enum.GetValues<Source>().Select(_ => new RateLimit(MostInAStretch, Stretch, time))];
        _leftOut = new RateLimit(1, Stretch, time);
        _queue = new WriteQueue<(LogEvent What, StrokeLoss Loss)>(
            (at, one) => _file.Add(new EventLine(at.UtcDateTime, one.What, one.Loss), UtcNow), time);
        // At the start too: the program may not have run for days.
        _trim = time.CreateTimer(
            _ => _queue.TryUseFile(() => _file.Trim(UtcNow), _readLimit), null, TimeSpan.Zero, TrimEvery);
    }

    /// <summary>What has a limit of its own.</summary>
    internal enum Source
    {
        Strokes,
        Connection,
        Failures,
        Others,
    }

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    /// <summary>Remembers an event, unless too many came. Never waits and never throws.</summary>
    public void Add(LogEvent what) => Add(what, StrokeLoss.None);

    /// <summary>The same for a lost stroke.</summary>
    public void AddLost(StrokeLoss loss, LostPart part) =>
        Add(part == LostPart.All ? LogEvent.StrokeNotDrawn : LogEvent.StrokeLostStart, loss);

    /// <summary>
    /// Writes the entry about a crash after everything that is left, whatever the limits say: there is one in a run.
    /// False when it isn't in the file, or not in time.
    /// </summary>
    public bool TryAddLast(LogEvent what, TimeSpan limit) =>
        _queue.TryUseFile(() => _file.Add(new EventLine(UtcNow, what, StrokeLoss.None), UtcNow), limit);

    /// <summary>What it remembers, the oldest first, or null when the file can't be read, or not in time.</summary>
    public IReadOnlyList<EventLine>? Read()
    {
        IReadOnlyList<EventLine>? lines = null;
        return _queue.TryUseFile(() => lines = _file.Read(UtcNow), _readLimit) ? lines : null;
    }

    /// <summary>Forgets everything, also what isn't written yet. False when the file couldn't be deleted.</summary>
    public bool TryDelete() => _queue.TryUseFile(_file.Delete, _deleteLimit);

    /// <summary>Waits a bounded time for the events that are left.</summary>
    public void Dispose()
    {
        _trim.Dispose();
        _queue.Dispose();
    }

    private void Add(LogEvent what, StrokeLoss loss)
    {
        lock (_turn)
        {
            if (_limits[(int)SourceOf(what)].TryTake())
                _queue.Leave((what, loss));
            else if (_leftOut.TryTake())
                _queue.Leave((LogEvent.LeftOut, StrokeLoss.None));
        }
    }

    private static Source SourceOf(LogEvent what) => what switch
    {
        LogEvent.StrokeNotDrawn or LogEvent.StrokeLostStart => Source.Strokes,
        LogEvent.Connected or LogEvent.Disconnected or LogEvent.ConnectionLost
            or LogEvent.ConnectionLostWhileDrawing or LogEvent.ConnectionLostEarlier => Source.Connection,
        LogEvent.PenOffLocked or LogEvent.PenOffSleep or LogEvent.PenOffGap or LogEvent.PenBack
            or LogEvent.PenFailed => Source.Failures,
        _ => Source.Others,
    };
}
