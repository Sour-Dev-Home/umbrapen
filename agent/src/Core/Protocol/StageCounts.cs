namespace Umbrapen.Core.Protocol;

/// <summary>
/// How often the page measured each duration of one stage (spec-v0 §3, "Diagnostics"): a count for each of
/// <see cref="BucketCount"/> buckets, and the longest.
/// </summary>
/// <param name="MaxUs">The longest, in microseconds.</param>
/// <param name="Counts">One count for each bucket, shortest first.</param>
public readonly record struct StageCounts(uint MaxUs, ReadOnlyMemory<ushort> Counts)
{
    public const int BucketCount = 24;

    /// <summary>The most a count may be: 250 a second for a minute.</summary>
    public const ushort MaxCount = 15_000;

    public const uint MaxTimeUs = 60_000_000;

    /// <summary>
    /// The upper edge of each bucket but the last, in microseconds. A bucket holds what is above the edge before it;
    /// the last one, everything above the last edge.
    /// </summary>
    public static ReadOnlySpan<int> EdgesUs =>
    [
        0, 100, 200, 500, 1_000, 2_000, 3_000, 4_000, 5_000, 6_000, 8_000, 10_000, 12_000, 16_000, 20_000, 25_000,
        33_000, 50_000, 75_000, 100_000, 150_000, 250_000, 500_000,
    ];
}
