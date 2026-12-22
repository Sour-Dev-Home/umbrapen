using Umbrapen.Core.Pen;
using Umbrapen.PenTest;

namespace Umbrapen.Injection.Tests;

/// <summary>PenTest's own verdict: it must not pass a pen that doesn't work.</summary>
public class ComparisonTests
{
    private static readonly List<PenState> Sent = [.. TestStrokes.In(new PenRegion(100, 100, 400, 400))];

    [Fact]
    public void A_perfect_run_has_no_problems() => Assert.Empty(Comparison.Problems(Sent, Sent));

    [Fact]
    public void The_test_strokes_use_all_of_the_pressure_and_both_tilts()
    {
        Assert.Contains(Sent, s => s.Pressure == PenState.MaxPressure);
        Assert.Contains(Sent, s => s.TiltXDeg < -40 && s.TiltYDeg < -20);
        Assert.Contains(Sent, s => s.TiltXDeg > 40 && s.TiltYDeg > 20);
    }

    [Fact]
    public void Losing_any_one_stroke_is_a_problem()
    {
        var lines = Sent.Where(s => s.Contact == PenContact.Contact).Select(s => s.Y).Distinct().ToList();
        Assert.Equal(3, lines.Count);

        foreach (var y in lines)
            Assert.NotEmpty(Comparison.Problems(Sent, [.. Sent.Where(s => s.Y != y)]));
    }

    [Fact]
    public void Swapped_tilts_are_a_problem() =>
        Assert.NotEmpty(Comparison.Problems(
            Sent, [.. Sent.Select(s => s with { TiltXDeg = s.TiltYDeg, TiltYDeg = s.TiltXDeg })]));

    [Fact]
    public void Constant_pressure_is_a_problem() =>
        Assert.NotEmpty(Comparison.Problems(
            Sent, [.. Sent.Select(s => s.Contact == PenContact.Contact ? s with { Pressure = 512 } : s)]));

    [Fact]
    public void Receiving_nothing_is_a_problem() => Assert.NotEmpty(Comparison.Problems(Sent, []));
}
