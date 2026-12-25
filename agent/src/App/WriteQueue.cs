using System.Threading.Channels;

namespace Umbrapen.App;

/// <summary>
/// Stands between threads that must never wait for the disk, such as the pen's, and the file. What finds the queue full
/// is dropped, and an error of the file stays here.
/// </summary>
internal sealed class WriteQueue<T> : IDisposable
{
    // Far more than happens while a line is written.
    private const int Places = 64;

    // Far longer than a line takes, and short enough that Quit doesn't seem to hang.
    private static readonly TimeSpan UsualQuitLimit = TimeSpan.FromSeconds(1);

    private readonly Channel<(long Timestamp, T What)> _left =
        Channel.CreateBounded<(long Timestamp, T What)>(new BoundedChannelOptions(Places));

    // Whoever uses the file. Nothing is taken from the queue outside it, so nothing is between the queue and the file.
    private readonly Lock _file = new();
    private readonly Action<DateTimeOffset, T> _write;
    private readonly TimeProvider _time;
    private readonly TimeSpan _quitLimit;
    private readonly Task _writing;

    /// <param name="write">Writes one, with the time when it was left. It may take long, and it may throw.</param>
    /// <param name="time">For that time.</param>
    /// <param name="quitLimit">How long the end waits for what is left. Only tests give one, for a busy PC.</param>
    public WriteQueue(Action<DateTimeOffset, T> write, TimeProvider time, TimeSpan? quitLimit = null)
    {
        (_write, _time, _quitLimit) = (write, time, quitLimit ?? UsualQuitLimit);
        _writing = Task.Run(WriteAll);
    }

    /// <summary>
    /// Never waits. A timestamp counts from the PC's start and says no date: the writer finds that, so that the pen's
    /// threads never ask for it.
    /// </summary>
    public void Leave(T what) => _left.Writer.TryWrite((_time.GetTimestamp(), what));

    /// <summary>
    /// Writes what was left so far, then does something with the file while nobody else uses it. Waits a bounded time: false when it took longer, and
    /// then it may still happen, or when it threw.
    /// </summary>
    /// <param name="use">What to do.</param>
    /// <param name="limit">How long to wait.</param>
    public bool TryUseFile(Action use, TimeSpan limit)
    {
        var using_ = Task.Run(() =>
        {
            lock (_file)
            {
                // At most as many as there are places, however quickly new ones come.
                for (var i = 0; i < Places && _left.Reader.TryRead(out var one); i++)
                    Write(one);
                use();
            }
        });
        try
        {
            return using_.Wait(limit);
        }
        catch (AggregateException)
        {
            // The caller only hears that it didn't work: an exception's text can hold a path.
            return false;
        }
    }

    /// <summary>Waits a bounded time for what is left.</summary>
    public void Dispose()
    {
        _left.Writer.TryComplete();
        _writing.Wait(_quitLimit);
    }

    private async Task WriteAll()
    {
        while (await _left.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            lock (_file)
            {
                if (_left.Reader.TryRead(out var one))
                    Write(one);
            }
        }
    }

    private void Write((long Timestamp, T What) one)
    {
        try
        {
            // Back from now, because it may have waited for a slow disk.
            _write(_time.GetUtcNow() - _time.GetElapsedTime(one.Timestamp), one.What);
        }
#pragma warning disable CA1031 // Whatever is wrong with the file, the next one is tried again and the pen goes on.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Told to nobody: an exception's text can hold a path.
        }
    }
}
