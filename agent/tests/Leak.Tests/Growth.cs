using System.Diagnostics;
using System.Globalization;
using System.IO;
using Umbrapen.Tests.Shared;

// Each test measures the whole process.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Umbrapen.Leak.Tests;

/// <summary>
/// Finds what grows with the number of repetitions. After a warm-up it does something n times and then 4n times, and
/// compares how much more the process holds after each. What is made only once counts the same in both and cancels out,
/// so what is left belongs to the repetitions. A leak shows in each round, and something else that happens to grow or
/// shrink doesn't: only what is never within its limit, in up to five rounds, fails the test.
/// </summary>
/// <param name="bytesEach">How many bytes of .NET's memory each repetition may seem to leave behind.</param>
/// <param name="nativeBytesEach">
/// The same for all other memory. It is taken in large pieces, so its limits are only for pictures and windows.
/// </param>
internal sealed class Growth(double bytesEach, double nativeBytesEach) : IDisposable
{
    private const int MaxRounds = 5;
    private const int Longer = 4;

    // Memory can come once, late: the test of mirroring once had 2 MB of buffers more for a while. To tell it from a
    // list, look so far ahead that a list would have grown again: one that is full takes twice its room, and a
    // Dictionary up to 2.4 times. The price: a large leak that is rare, such as once in 180 pairings, can pass too.
    private const double UntilItGrowsAgain = 2.5;

    // How many handles, threads and the like may come and go by themselves between two measurements, however many
    // repetitions there are: with more of them, a leak in only a few is seen too.
    private const double CountInAll = 10;

    // With few repetitions, still less than one for each.
    private const double MostCountEach = 0.5;

    // Whatever goes wrong, a test never fills the PC. All of them together stay far below it.
    private const long MostPrivateBytes = 1_200_000_000;

    // Only against a test that hangs: a busy PC may be many times as slow as usual.
    private static readonly TimeSpan MostTime = TimeSpan.FromMinutes(5) * LongRun.Times;

    private readonly List<WeakReference> _watched = [];
    private readonly CancellationTokenSource _deadline = new(MostTime);
    private int _number;

    /// <summary>For everything that waits for another thread.</summary>
    public CancellationToken Deadline => _deadline.Token;

    /// <summary>Counts what only the test knows, such as who listens to an event. It must not grow either.</summary>
    public Func<int> Links { get; init; } = () => 0;

    /// <summary>A folder whose files must not grow either, or null.</summary>
    public string? Folder { get; init; }

    /// <summary>This object must be gone when nobody uses it any more. From any thread.</summary>
    public T Watch<T>(T one)
        where T : class
    {
        lock (_watched)
            _watched.Add(new WeakReference(one));
        return one;
    }

    /// <param name="few">How many repetitions are the shorter run. The long version has more.</param>
    /// <param name="once">One repetition, from its number.</param>
    /// <param name="mostTimes">How many times as many repetitions the long version may have.</param>
    public void AssertNone(int few, Action<int> once, int mostTimes = int.MaxValue)
    {
        few *= Math.Min(LongRun.Times, mostTimes);
        var clock = Stopwatch.StartNew();
        // Twice as long as it seems to need: a cache that still fills up in the shorter run would hide a small leak.
        Repeat(2 * few, once);
        HashSet<string>? outside = null;
        var held = new List<(int Number, List<Figure> Figures)>();
        List<Figure>? last = null;
        var report = "";
        for (var round = 0; round < MaxRounds && outside is not { Count: 0 }; round++)
        {
            var before = Measure(few);
            held.Add((_number, before));
            Repeat(few, once);
            var middle = Measure(few);
            held.Add((_number, middle));
            Repeat(Longer * few, once);
            var after = Measure(few);
            var each = ForEach(few, before, middle, after);
            var now = last is null
                ? Outside(each)
                : Outside(
                    each,
                    Since(last, after, (Longer + 1) * few),
                    [
                        .. held.Where((one, i) => i == 0 || _number >= UntilItGrowsAgain * one.Number)
                            .Select(one => Since(one.Figures, after, _number - one.Number)),
                    ]);
            outside = outside is null ? [.. now] : [.. outside.Intersect(now)];
            last = after;
            report += "\n" + string.Join(", ", each.Select(
                one => string.Create(CultureInfo.InvariantCulture, $"{one.Name} {one.Value:F2} ({one.Limit:G3})")));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
            CultureInfo.InvariantCulture, $"{_number} repetitions in {clock.Elapsed.TotalSeconds:F1} s{report}"));
        Assert.True(
            outside is { Count: 0 },
            $"Grows or falls with each repetition: {string.Join(", ", outside!)}.{Kept()}\n"
            + $"Each round, for one of them:{report}");
    }

    public void Dispose() => _deadline.Dispose();

    /// <summary>What the longer run left more than the shorter one, for one repetition.</summary>
    private static List<Figure> ForEach(int few, List<Figure> before, List<Figure> middle, List<Figure> after) =>
    [
        .. before.Zip(middle, after).Select(m => m.First with
        {
            Value = (m.Third.Value - m.Second.Value - (m.Second.Value - m.First.Value)) / ((Longer - 1.0) * few),
        }),
    ];

    /// <summary>What was left between two measurements, for one repetition.</summary>
    private static List<Figure> Since(List<Figure> from, List<Figure> to, int times) =>
        [.. from.Zip(to).Select(m => m.First with { Value = (m.Second.Value - m.First.Value) / times })];

    /// <summary>
    /// What is outside its limit. Far below is no pass: what an earlier test left and only now goes would hide a leak.
    /// </summary>
    /// <param name="each">The longer run compared with the shorter one.</param>
    /// <param name="round">
    /// The whole round, which is as good. WPF keeps megabytes for a while after a few windows and not after many, but
    /// two rounds end alike.
    /// </param>
    /// <param name="all">
    /// All rounds together, which may not grow either. A list doubles its room now and then, and a round without that
    /// wouldn't show what is added to it. Counted from the first measurement, and for memory also from each later
    /// one that is long enough ago (<see cref="UntilItGrowsAgain"/>): what came once is level from one of them on.
    /// </param>
    private static IEnumerable<string> Outside(
        List<Figure> each, List<Figure>? round = null, List<List<Figure>>? all = null) =>
        each.Where((one, i) => !(one.IsWithin || round?[i].IsWithin == true)
                || all?.Take(one.MayComeOnce ? all.Count : 1).All(since => since[i].Value > one.Limit) == true)
            .Select(one => one.Name);

    private void Repeat(int times, Action<int> once)
    {
        for (var i = 0; i < times; i++)
        {
            _deadline.Token.ThrowIfCancellationRequested();
            once(_number++);
            // Asking takes a while, and nothing here takes a gigabyte in 16 times.
            if (_number % 16 == 0)
                Assert.InRange(Usage.PrivateNow(), 0, MostPrivateBytes);
        }
    }

    /// <summary>What the watched objects that are still there are.</summary>
    private string Kept()
    {
        lock (_watched)
        {
            var kept = _watched.Select(one => one.Target?.GetType().Name).OfType<string>().CountBy(name => name);
            return string.Concat(kept.Select(kind => $" Still there: {kind.Value} {kind.Key}."));
        }
    }

    private List<Figure> Measure(int few)
    {
        // Once before, so that what is gone can leave the list.
        _ = Usage.Now();
        int watched;
        lock (_watched)
        {
            _watched.RemoveAll(one => !one.IsAlive);
            // Its own places would count as growth.
            _watched.TrimExcess();
            watched = _watched.Count;
        }

        var usage = Usage.Now();
        var files = Folder is null
            ? 0
            : new DirectoryInfo(Folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
        var countEach = Math.Min(MostCountEach, CountInAll / ((Longer - 1) * few));
        return
        [
            new("objects that must be gone", countEach, watched), new("links", countEach, Links()),
            new("managed bytes", bytesEach, usage.ManagedBytes) { MayComeOnce = true },
            new("native bytes", nativeBytesEach, usage.NativeBytes) { MayComeOnce = true },
            new("handles", countEach, usage.Handles), new("threads", countEach, usage.Threads),
            new("GDI objects", countEach, usage.Drawing), new("USER objects", countEach, usage.Windows),
            new("timers", countEach, usage.Timers), new("bytes on the disk", bytesEach, files),
        ];
    }

    /// <param name="Name">What is measured.</param>
    /// <param name="Limit">How much of it one repetition may seem to leave behind.</param>
    /// <param name="Value">How much there is, or how much for one repetition.</param>
    private readonly record struct Figure(string Name, double Limit, double Value)
    {
        /// <summary>
        /// Whether one jump that stays is no leak. Only for memory: no such jump of anything else has been seen.
        /// </summary>
        public bool MayComeOnce { get; init; }

        public bool IsWithin => Math.Abs(Value) <= Limit;
    }
}
