#if DEBUG
using System.IO;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Writes down the strokes that weren't drawn from their start, only with <c>--log-lost-strokes</c>. The pen's threads
/// only leave a line in a <see cref="WriteQueue{T}"/>.
/// </summary>
internal sealed class StrokeLog : IDisposable
{
    public const string Option = "--log-lost-strokes";
    public const string FileName = "umbrapen-lost-strokes.log";

    // More than anyone can draw, and few enough that a client that makes strokes up can't keep the disk busy.
    private const int LossesPerSecond = 10;

    private readonly WriteQueue<Event> _queue;

    // Only used inside the watch's lock.
    private readonly RateLimit _losses;

    /// <param name="write">Writes one line. It may take long, and it may throw.</param>
    /// <param name="time">For the lines' local time.</param>
    /// <param name="lost">Also told of each lost stroke, or null. Must not wait or throw.</param>
    /// <param name="quitLimit">How long the end waits for the last lines. Only tests give one, for a busy PC.</param>
    public StrokeLog(
        Action<string> write, TimeProvider time, Action<StrokeLoss, LostPart>? lost = null, TimeSpan? quitLimit = null)
    {
        _losses = new RateLimit(LossesPerSecond, TimeSpan.FromSeconds(1), time);
        _queue = new WriteQueue<Event>(
            (at, what) => write(new StrokeLine(
                TimeZoneInfo.ConvertTime(at, time.LocalTimeZone).DateTime, what.Loss, what.Part, what.FineStrokes)
                .ToString()),
            time,
            quitLimit);
        Watch = new StrokeWatch(
            (loss, part) =>
            {
                lost?.Invoke(loss, part);
                if (_losses.TryTake())
                    _queue.Leave(new Event(loss, part, 0));
            },
            count => _queue.Leave(new Event(StrokeLoss.None, LostPart.All, count)));
    }

    /// <summary>What finds the lost strokes. For the pen and the server.</summary>
    public StrokeWatch Watch { get; }

    /// <summary>The record in this folder, or null without the start option. No file is made before the first line.</summary>
    /// <param name="arguments">As Windows gives them: the program's own name first.</param>
    /// <param name="folder">Where the file goes.</param>
    /// <param name="lost">Also told of each lost stroke, or null. Must not wait or throw.</param>
    /// <param name="quitLimit">How long the end waits for the last lines. Only tests give one, for a busy PC.</param>
    public static StrokeLog? For(
        IReadOnlyList<string> arguments,
        string folder,
        Action<StrokeLoss, LostPart>? lost = null,
        TimeSpan? quitLimit = null) =>
        arguments.Skip(1).Contains(Option)
            ? new StrokeLog(new StrokeFile(Path.Combine(folder, FileName)).Add, TimeProvider.System, lost, quitLimit)
            : null;

    /// <summary>Waits a bounded time for the lines that are left.</summary>
    public void Dispose() => _queue.Dispose();

    private readonly record struct Event(StrokeLoss Loss, LostPart Part, int FineStrokes);
}
#endif
