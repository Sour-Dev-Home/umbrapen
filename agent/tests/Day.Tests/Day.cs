using System.Globalization;
using System.Text;

namespace Umbrapen.Day.Tests;

/// <summary>A day broke a rule, or the program threw. Its text has all that is needed to see it again.</summary>
internal sealed class DayFailedException(string text, Exception cause, int step, string rule) : Exception(text, cause)
{
    /// <summary>The number of the step.</summary>
    public int Step => step;

    /// <summary>The broken rule's name, or the exception's.</summary>
    public string Rule => rule;
}

/// <summary>
/// One day with Umbrapen: steps picked at random, in an order that only the seed decides. Each step draws from a random
/// source of its own, so that a day with some steps left out is still nearly the same day.
/// </summary>
internal sealed partial class Day(Pc pc, int seed)
{
    private const int Shown = 20;
    private const int MostPicks = 50;

    private readonly Queue<string> _last = new();
    private readonly StringBuilder _said = new();
    private Random _random = new(seed);

    public static IEnumerable<string> StepNames => AllSteps.Select(step => step.Name);

    /// <summary>How often each kind of step was taken.</summary>
    public Dictionary<string, int> Taken { get; } = [];

    /// <summary>Whether Umbrapen may end, which it doesn't while its own memory is measured.</summary>
    public bool MayEnd { get; init; } = true;

    /// <param name="numbers">The numbers of the steps to take.</param>
    public void Run(IEnumerable<int> numbers)
    {
        foreach (var number in numbers)
        {
            _random = new Random(unchecked((seed * 7919) + number));
            _said.Clear();
            var begunUs = pc.Clock.NowMicros;
            try
            {
                var step = Pick();
                _said.Append(step.Name);
                Taken[step.Name] = Taken.GetValueOrDefault(step.Name) + 1;
                step.Do(this);
                // The next step comes sooner or later.
                pc.Pass(_random.Next(1, 60) * Pc.StepUs);
            }
            catch (Exception e) when (e is not DayFailedException)
            {
                Remember(number, begunUs);
                throw Failed(number, e);
            }

            Remember(number, begunUs);
        }
    }

    /// <summary>Adds to what the list of steps says about this one.</summary>
    private void Say(string what) => _said.Append(", ").Append(what);

    private Step Pick()
    {
        var all = AllSteps.Sum(step => step.Weight);
        for (var i = 0; i < MostPicks; i++)
        {
            var at = _random.Next(all);
            var picked = AllSteps.First(step => (at -= step.Weight) < 0);
            if (picked.Fits(this))
                return picked;
        }

        return Nothing;
    }

    private void Remember(int number, long begunUs)
    {
        var at = DateTime.UnixEpoch.AddMicroseconds(begunUs - DayClock.StartUs);
        _last.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{number,5}  {at:HH:mm:ss.ff}  {_said}"));
        if (_last.Count > Shown)
            _last.Dequeue();
    }

    private DayFailedException Failed(int number, Exception cause)
    {
        var what = cause is BrokenRuleException ? cause.Message : cause.ToString();
        return new DayFailedException(
            $"Seed {seed}, step {number}: {what}\nThe last steps:\n{string.Join('\n', _last)}\n"
            + $"The same day again: bash scripts/dev/day.sh --seed {seed} --steps {number + 1}",
            cause, number, (cause as BrokenRuleException)?.Rule.Name ?? cause.GetType().Name);
    }

    /// <summary>One thing that can happen.</summary>
    /// <param name="Weight">How often, compared with the others.</param>
    /// <param name="Name">What it is, for the list.</param>
    /// <param name="Fits">Whether it can happen now.</param>
    /// <param name="Do">Lets it happen.</param>
    private sealed record Step(int Weight, string Name, Func<Day, bool> Fits, Action<Day> Do);
}
