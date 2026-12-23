using Umbrapen.Core.Pen;

namespace Umbrapen.App.Tests;

/// <summary>When the PC shows the edge of what the iPad covers. That it looks right is checked by hand.</summary>
public sealed class OutlineRuleTests
{
    private const long Second = 1_000_000;

    // The second screen lies to the left, so the main one doesn't begin at the corner of them all.
    private static readonly PenRegion Monitor = new(1920, 0, 1000, 800);
    private static readonly PenView Whole = new(1, Monitor, Monitor, Monitor);
    private static readonly PenView Part = Whole with { Number = 2, Shown = new PenRegion(2020, 80, 500, 400) };

    private readonly OutlineRule _rule = new();

    [Fact]
    public void It_shows_while_the_view_moves_and_a_second_longer()
    {
        Assert.Null(_rule.Look(Whole, 0));

        Assert.Equal(new PenRegion(100, 80, 500, 400), _rule.Look(Part, 10));
        Assert.NotNull(_rule.Look(Part, 10 + Second - 1));
        Assert.Null(_rule.Look(Part, 10 + Second));

        // Back to the whole area is a move too.
        Assert.Equal(new PenRegion(0, 0, 1000, 800), _rule.Look(Whole with { Number = 3 }, 3 * Second));
    }

    [Fact]
    public void The_beginning_and_the_end_of_a_session_show_nothing()
    {
        Assert.Null(_rule.Look(null, 0));
        Assert.Null(_rule.Look(Whole, 1));
        Assert.NotNull(_rule.Look(Part, 2));
        Assert.Null(_rule.Look(null, 3));
        Assert.Null(_rule.Look(Part, 4));
    }

    [Fact]
    public void Another_number_or_another_drawing_area_shows_nothing()
    {
        Assert.Null(_rule.Look(Whole, 0));
        Assert.Null(_rule.Look(Whole with { Number = 2 }, 1));

        var area = new PenRegion(1920, 0, 500, 400);
        Assert.Null(_rule.Look(new PenView(3, Monitor, area, area), 2));
    }
}
