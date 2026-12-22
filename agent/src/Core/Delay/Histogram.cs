namespace Umbrapen.Core.Delay;

/// <summary>
/// Counts of durations in buckets, with the exact maximum. A bucket holds what is above the edge before it, up to its
/// own edge; one more takes what is above the last edge. It never fills up: it only counts. Not thread-safe.
/// </summary>
internal sealed class Histogram(int[] edgesUs)
{
    private readonly long[] _counts = new long[edgesUs.Length + 1];
    private long _count;
    private long _negative;
    private long _maxUs;

    public void Add(long us)
    {
        var at = Array.BinarySearch(edgesUs, (int)Math.Clamp(us, int.MinValue, int.MaxValue));
        _counts[at < 0 ? ~at : at]++;
        SetMax(us);
        _count++;
        if (us < 0)
            _negative++;
    }

    /// <summary>Adds counts that were made with the same edges elsewhere, and their longest duration.</summary>
    public void Add(ReadOnlySpan<ushort> counts, long maxUs)
    {
        var added = 0L;
        for (var i = 0; i < counts.Length; i++)
        {
            _counts[i] += counts[i];
            added += counts[i];
        }

        if (added == 0)
            return;
        SetMax(maxUs);
        _count += added;
    }

    public void Clear()
    {
        Array.Clear(_counts);
        (_count, _negative, _maxUs) = (0, 0, 0);
    }

    public void CopyTo(Histogram other)
    {
        _counts.CopyTo(other._counts.AsSpan());
        (other._count, other._negative, other._maxUs) = (_count, _negative, _maxUs);
    }

    public DelayPart Part() => _count == 0
        ? default
        : new DelayPart(_count, Percentile(50), Percentile(95), Percentile(99), _maxUs, _negative);

    private void SetMax(long us) => _maxUs = _count == 0 ? us : Math.Max(_maxUs, us);

    // Nearest rank: the edge of the first bucket that, with those before it, holds this share of the samples.
    private long Percentile(int percent)
    {
        var rank = ((_count * percent) + 99) / 100;
        var seen = 0L;
        var bucket = 0;
        while (bucket < _counts.Length - 1 && (seen += _counts[bucket]) < rank)
            bucket++;
        return bucket == edgesUs.Length ? _maxUs : Math.Min(edgesUs[bucket], _maxUs);
    }
}
