namespace Umbrapen.App;

/// <summary>At most so many in any stretch of this length. Its owner takes turns.</summary>
internal sealed class RateLimit(int count, TimeSpan stretch, TimeProvider time)
{
    // When each of the last ones was taken.
    private readonly Queue<long> _taken = new(count);

    public bool TryTake()
    {
        var now = time.GetTimestamp();
        if (_taken.Count == count)
        {
            if (time.GetElapsedTime(_taken.Peek(), now) < stretch)
                return false;
            _taken.Dequeue();
        }

        _taken.Enqueue(now);
        return true;
    }
}
