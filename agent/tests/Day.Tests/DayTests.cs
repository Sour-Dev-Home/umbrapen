using System.Diagnostics;
using System.Globalization;
using Umbrapen.Leak.Tests;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Day.Tests;

/// <summary>
/// Hours of use in random order, on one clock that only the test moves. <see cref="Rule"/> lists what must hold after
/// every step. A failure prints the seed, the step, the last 20 steps and the few steps that are enough for it, and
/// <c>scripts/dev/day.sh</c> runs that day again. A seed means the same day only as long as this project stays as it is.
/// </summary>
public sealed class DayTests
{
    private const string SeedVariable = "UMBRAPEN_DAY_SEED";
    private const string StepsVariable = "UMBRAPEN_DAY_STEPS";
    private const string OnlyVariable = "UMBRAPEN_DAY_ONLY";
    private const string MinutesVariable = "UMBRAPEN_DAY_MINUTES";
    private const int Steps = 300;
    private const int FixedDays = 7;

    private Pc? _pc;

    /// <summary>With a control: a rule that nothing could have broken says nothing.</summary>
    [Fact]
    public void Fixed_days_break_no_rule_and_put_every_rule_to_the_test()
    {
        var all = new Tally();
        foreach (var seed in Enumerable.Range(1, FixedDays * LongRun.Times))
            all.Add(OneDay(seed, Enumerable.Range(0, Steps)));

        Report(all);
        Assert.Equal([], Day.StepNames.Except(all.Taken.Keys));
        // Three times, so that a small change of the steps doesn't leave one out.
        Assert.Equal([], Rule.All.Select(rule => rule.Name).Where(rule => all.Tested.GetValueOrDefault(rule) < 3));
        Assert.True(all.Strokes > 100, $"{all.Strokes} strokes");
        Assert.True(all.KillsWhileSaving > 0, "No kill in the middle of a save");
    }

    /// <summary>
    /// The same day again and again, in one Umbrapen that is never started again. The files are left out: the list of
    /// what happened has its own limit and its own test.
    /// </summary>
    [Fact]
    public void Day_after_day_leaves_nothing_behind()
    {
        const int Seed = 1;
        // So few days say little about native memory, which Windows hands out in large pieces: Leak.Tests looks closer.
        using var growth = new Growth(bytesEach: 4_000, nativeBytesEach: 3_000_000)
        {
            Links = () => _pc is null ? 0 : _pc.Umbrapen.Subscribers,
        };
        using var pc = new Pc(Seed);
        _pc = pc;
        growth.AssertNone(few: 3, _ =>
        {
            var day = new Day(pc, Seed) { MayEnd = false };
            day.Run(Enumerable.Range(0, 40));
            day.End();
        });
        Assert.Equal(1, pc.Starts);
    }

    [Fact(Explicit = true)]
    public void The_day_that_was_asked_for()
    {
        var seed = Asked(SeedVariable) ?? throw new InvalidOperationException($"{SeedVariable} has no seed");
        var only = Environment.GetEnvironmentVariable(OnlyVariable);
        Report(OneDay(seed, string.IsNullOrEmpty(only)
            ? Enumerable.Range(0, Asked(StepsVariable) ?? Steps)
            : only.Split(',').Select(number => int.Parse(number, CultureInfo.InvariantCulture))));
    }

    [Fact(Explicit = true)]
    public void As_many_days_as_fit()
    {
        var limit = TimeSpan.FromMinutes(Asked(MinutesVariable) ?? 5);
        var (all, clock) = (new Tally(), Stopwatch.StartNew());
        while (clock.Elapsed < limit)
            all.Add(OneDay(Random.Shared.Next(), Enumerable.Range(0, Steps)));
        Report(all);
    }

    private static int? Asked(string variable) =>
        int.TryParse(
            Environment.GetEnvironmentVariable(variable), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
            out var number)
            ? number
            : null;

    private static Tally OneDay(int seed, IEnumerable<int> numbers)
    {
        int[] steps = [.. numbers];
        try
        {
            return Run(seed, steps);
        }
        catch (DayFailedException failed)
        {
            var enough = Shortest(seed, [.. steps.TakeWhile(step => step != failed.Step), failed.Step], failed.Rule);
            throw new DayFailedException(
                $"{failed.Message}\nThese {enough.Length} steps are enough: bash scripts/dev/day.sh --seed {seed} "
                + $"--only {string.Join(',', enough)}\n"
                + "How to keep what it found: the first lines of scripts/dev/day.sh.",
                failed, failed.Step, failed.Rule);
        }
    }

    private static Tally Run(int seed, int[] steps)
    {
        var clock = Stopwatch.StartNew();
        using var pc = new Pc(seed);
        var day = new Day(pc, seed);
        day.Run(steps);
        return Tally.Of(pc, day, steps.Length, clock.Elapsed);
    }

    /// <summary>
    /// Leaves out steps as long as the same rule breaks. Each step has its own random numbers, so the others stay much
    /// as they were. Not longer than 20 seconds: a day that is still long says enough.
    /// </summary>
    private static int[] Shortest(int seed, int[] steps, string rule)
    {
        var clock = Stopwatch.StartNew();
        for (var piece = steps.Length / 2; piece > 0; piece /= 2)
        {
            for (var at = steps.Length - piece; at > -piece && clock.Elapsed < TimeSpan.FromSeconds(20); at -= piece)
            {
                int[] fewer = [.. steps[..Math.Max(at, 0)], .. steps[(at + piece)..]];
                if (Breaks(seed, fewer, rule))
                    steps = fewer;
            }
        }

        return steps;
    }

    private static bool Breaks(int seed, int[] steps, string rule)
    {
        try
        {
            Run(seed, steps);
            return false;
        }
        catch (DayFailedException failed)
        {
            return failed.Rule == rule;
        }
    }

    private static void Report(Tally tally) => TestContext.Current.TestOutputHelper?.WriteLine(tally.ToString());
}
