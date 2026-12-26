using System.Globalization;

namespace Umbrapen.Day.Tests;

/// <summary>What happened in some days, so that a test that did nothing can't pass for one that found nothing.</summary>
internal sealed class Tally
{
    private int _days;
    private int _steps;
    private int _starts;
    private int _downAtKill;
    private double _hours;
    private double _seconds;

    public Dictionary<string, int> Taken { get; } = [];

    public Dictionary<string, int> Tested { get; } = [];

    public int Strokes { get; private set; }

    public int KillsWhileSaving { get; private set; }

    public static Tally Of(Pc pc, Day day, int steps, TimeSpan took)
    {
        var tally = new Tally
        {
            _days = 1,
            _steps = steps,
            _starts = pc.Starts,
            _downAtKill = pc.Pen.EndedByKill,
            _hours = (pc.Clock.NowMicros - DayClock.StartUs) / (60.0 * DayClock.Minute),
            _seconds = took.TotalSeconds,
            Strokes = pc.Pen.Downs,
            KillsWhileSaving = pc.KillsWhileSaving,
        };
        Add(tally.Taken, day.Taken);
        Add(tally.Tested, pc.Judge.Tested);
        return tally;
    }

    public void Add(Tally other)
    {
        _days += other._days;
        _steps += other._steps;
        _starts += other._starts;
        _downAtKill += other._downAtKill;
        _hours += other._hours;
        _seconds += other._seconds;
        Strokes += other.Strokes;
        KillsWhileSaving += other.KillsWhileSaving;
        Add(Taken, other.Taken);
        Add(Tested, other.Tested);
    }

    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{_days} days, {_steps} steps, {_hours:F1} h in {_seconds:F1} s; {Strokes} strokes, {_starts} starts, "
        + $"{KillsWhileSaving} kills while saving, {_downAtKill} with the pen down\n"
        + $"Steps: {List(Taken)}\nRules: {List(Tested)}");

    private static string List(Dictionary<string, int> counts) =>
        string.Join("; ", counts.OrderByDescending(one => one.Value).Select(one => $"{one.Value} {one.Key}"));

    private static void Add(Dictionary<string, int> to, IReadOnlyDictionary<string, int> from)
    {
        foreach (var (name, count) in from)
            to[name] = to.GetValueOrDefault(name) + count;
    }
}
