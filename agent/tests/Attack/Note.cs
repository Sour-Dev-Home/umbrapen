using System.Diagnostics;
using System.Text.Json;

namespace Umbrapen.Attack;

/// <summary>What one container saw or measured: one line of JSON for the judge.</summary>
internal sealed class Note
{
    public required string What { get; init; }

    public Dictionary<string, double> Numbers { get; init; } = [];

    /// <summary>How often each error came, by its name.</summary>
    public Dictionary<string, long> Errors { get; init; } = [];

    /// <summary>
    /// From a flood alone: what counts for its strength, in each whole second since it began. For a stranger the answers
    /// that belong to its requests, for one from outside its connections.
    /// </summary>
    public long[] EachSecond { get; init; } = [];

    /// <summary>When each pen frame was due at the iPad, on the clock that all containers share.</summary>
    public long[] DueUs { get; init; } = [];

    /// <summary>
    /// How long after it was due each frame of <see cref="DueUs"/> reached the pen, from the PC. From the iPad of the long
    /// flood: how long after that it began to send it, or -1.
    /// </summary>
    public long[] DelayUs { get; init; } = [];

    /// <summary>
    /// Linux' monotonic clock. Containers on one kernel share it, so a time from one can be compared with one from another.
    /// </summary>
    public static long NowUs => Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1_000_000);

    public static Note Read(string line) => JsonSerializer.Deserialize<Note>(line)!;

    public string Line() => JsonSerializer.Serialize(this);

    public void Print() => Console.WriteLine(Line());
}
