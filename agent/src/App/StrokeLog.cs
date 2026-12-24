#if DEBUG
using System.IO;
using System.Threading.Channels;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Writes down the strokes that weren't drawn from their start, only with <c>--log-lost-strokes</c>. The pen's threads
/// only leave a line in a queue; a line that finds it full is dropped, and an error of the file stays here.
/// </summary>
internal sealed class StrokeLog : IDisposable
{
    public const string Option = "--log-lost-strokes";
    public const string FileName = "umbrapen-lost-strokes.log";

    // Far more than anyone draws while a line is written.
    private const int QueuedLines = 64;

    // More than anyone can draw, and few enough that a client that makes strokes up can't keep the disk busy.
    private const int LossesPerSecond = 10;

    // Far longer than a line takes, and short enough that Quit doesn't seem to hang.
    private static readonly TimeSpan LastLinesLimit = TimeSpan.FromSeconds(1);

    private readonly Channel<Event> _events =
        Channel.CreateBounded<Event>(new BoundedChannelOptions(QueuedLines) { SingleReader = true });

    // When each of the last losses was queued. Only used inside the watch's lock.
    private readonly Queue<long> _lossTimes = new(LossesPerSecond);

    private readonly Action<string> _write;
    private readonly TimeProvider _time;
    private readonly Task _writing;

    /// <param name="write">Writes one line. It may take long, and it may throw.</param>
    /// <param name="time">For the lines' local time.</param>
    public StrokeLog(Action<string> write, TimeProvider time)
    {
        (_write, _time) = (write, time);
        Watch = new StrokeWatch(
            LeaveLoss, count => Leave(new Event(time.GetTimestamp(), StrokeLoss.None, LostPart.All, count)));
        _writing = Task.Run(WriteAll);
    }

    /// <summary>What finds the lost strokes. For the pen and the server.</summary>
    public StrokeWatch Watch { get; }

    /// <summary>The record in this folder, or null without the start option. No file is made before the first line.</summary>
    /// <param name="arguments">As Windows gives them: the program's own name first.</param>
    /// <param name="folder">Where the file goes.</param>
    public static StrokeLog? For(IReadOnlyList<string> arguments, string folder) =>
        arguments.Skip(1).Contains(Option)
            ? new StrokeLog(new StrokeFile(Path.Combine(folder, FileName)).Add, TimeProvider.System)
            : null;

    /// <summary>Waits a bounded time for the lines that are left.</summary>
    public void Dispose()
    {
        _events.Writer.TryComplete();
        _writing.Wait(LastLinesLimit);
    }

    private void LeaveLoss(StrokeLoss loss, LostPart part)
    {
        var now = _time.GetTimestamp();
        if (_lossTimes.Count == LossesPerSecond)
        {
            if (_time.GetElapsedTime(_lossTimes.Peek(), now) < TimeSpan.FromSeconds(1))
                return;
            _lossTimes.Dequeue();
        }

        _lossTimes.Enqueue(now);
        Leave(new Event(now, loss, part, 0));
    }

    // Never waits: false when the queue is full, and then the line is gone.
    private void Leave(in Event what) => _events.Writer.TryWrite(what);

    private async Task WriteAll()
    {
        await foreach (var what in _events.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                // Back from now, because the line may have waited for a slow disk.
                var at = _time.GetUtcNow() - _time.GetElapsedTime(what.Timestamp);
                var local = TimeZoneInfo.ConvertTime(at, _time.LocalTimeZone).DateTime;
                _write(new StrokeLine(local, what.Loss, what.Part, what.FineStrokes).ToString());
            }
#pragma warning disable CA1031 // Whatever is wrong with the file, the next line is tried again and the pen goes on.
            catch (Exception)
#pragma warning restore CA1031
            {
                // Told to nobody: an exception's text can hold a path.
            }
        }
    }

    /// <summary>
    /// What a pen's thread leaves. A timestamp counts from the PC's start and says no date: the writer finds that, so
    /// that the pen's threads never ask for it.
    /// </summary>
    private readonly record struct Event(long Timestamp, StrokeLoss Loss, LostPart Part, int FineStrokes);
}
#endif
