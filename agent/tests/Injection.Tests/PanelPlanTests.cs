using Umbrapen.Core.Pen;
using Umbrapen.PenTest;

namespace Umbrapen.Injection.Tests;

/// <summary>What <c>PenTest panel</c> sends, and in which order and rows.</summary>
public sealed class PanelPlanTests
{
    private const int Count = 29;

    private static readonly (int X, int Y) Panel = (100, 200);
    private static readonly (int X, int Y) Second = (100, 260);
    private static readonly PenRegion Area = new(400, 100, 600, 620);
    private static readonly IReadOnlyList<PanelRound> Rounds = PanelPlan.Rounds(Panel, Second, Area);

    [Fact]
    public void Every_way_comes_in_each_of_three_mixed_blocks_and_the_one_without_a_wait_five_times()
    {
        Assert.Equal(Count, Rounds.Count);
        Assert.Equal(Enumerable.Range(1, Count), Rounds.Select(r => r.Row));
        var blocks = new[] { Rounds.Take(10), Rounds.Skip(10).Take(10), Rounds.Skip(20) };
        foreach (var block in blocks)
            Assert.Equal(Enum.GetValues<PanelWay>(), block.Select(r => r.Way).Distinct().Order());
        Assert.Equal(5, Rounds.Count(r => r.Way == PanelWay.AtOnce));
        Assert.All(
            Enum.GetValues<PanelWay>().Where(w => w != PanelWay.AtOnce),
            w => Assert.Equal(3, Rounds.Count(r => r.Way == w)));
        Assert.Equal(3, blocks.Select(b => string.Join(",", b.Select(r => r.Way))).Distinct().Count());
        // The control needs a label on the canvas before it, as every later round has.
        Assert.NotEqual(PanelWay.NoTap, Rounds[0].Way);
    }

    [Fact]
    public void Rows_go_down_the_area_with_a_wider_gap_between_blocks()
    {
        Assert.Equal(Count, Rounds.Count);
        var gaps = Rounds.Zip(Rounds.Skip(1), (a, b) => b.Y - a.Y).ToList();
        var row = gaps[0];
        Assert.True(row >= 12);
        Assert.Equal(Enumerable.Range(0, Count - 1).Select(i => i is 9 or 19 ? 2 * row : row), gaps);
    }

    [Fact]
    public void The_colour_changes_from_tap_to_tap_and_stays_for_a_row_without_one()
    {
        var tapped = Rounds.Where(r => r.Tap.Count > 0).ToList();
        Assert.Equal(Enumerable.Range(0, tapped.Count).Select(i => (i % 2) + 1), tapped.Select(r => r.Colour));
        foreach (var round in tapped)
            Assert.Equal(PlaceOf(round), Place(round.Tap[0]));
        foreach (var (before, round) in Rounds.Zip(Rounds.Skip(1)).Where(p => p.Second.Tap.Count == 0))
            Assert.Equal(before.Colour, round.Colour);
    }

    [Fact]
    public void The_table_names_each_rows_colour_and_way()
    {
        var table = PanelPlan.Table(Rounds);

        Assert.Equal(Count + 1, table.Count);
        foreach (var (round, line) in Rounds.Zip(table.Skip(1)))
        {
            var cells = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal($"{round.Row}", cells[0]);
            Assert.Equal(round.Colour == 1 ? "first" : "second", cells[1]);
            Assert.Equal($"{(int)round.Way + 1}", cells[2]);
        }
    }

    [Theory]
    [InlineData((int)PanelWay.Hover8, 8)]
    [InlineData((int)PanelWay.Hover16, 16)]
    [InlineData((int)PanelWay.Hover33, 33)]
    [InlineData((int)PanelWay.Hover66, 66)]
    public void A_hover_way_hovers_at_the_start_for_its_time_before_it_touches(int way, int lead)
    {
        var line = Line((PanelWay)way);
        var touch = line.FindIndex(s => s.State.Contact == PenContact.Contact);

        Assert.True(touch > 0);
        Assert.Equal(lead, line.Take(touch + 1).Skip(1).Sum(s => s.WaitMs));
        Assert.All(line.Take(touch), s => Assert.Equal(PenContact.Hover, s.State.Contact));
        Assert.All(line.Take(touch), s => Assert.Equal((line[touch].State.X, line[touch].State.Y), Place(s)));
        Assert.All(line.Take(touch + 1).Skip(1), s => Assert.InRange(s.WaitMs, 1, 9));
    }

    [Theory]
    [InlineData((int)PanelWay.AtOnce)]
    [InlineData((int)PanelWay.NoTap)]
    public void The_way_without_a_wait_begins_with_the_touch_itself(int way) =>
        Assert.Equal(PenContact.Contact, Line((PanelWay)way)[0].State.Contact);

    [Fact]
    public void Two_places_are_hovered_and_touched_without_a_wait()
    {
        var line = Line(PanelWay.TwoPlaces);

        Assert.Equal((PenContact.Hover, PenContact.Contact), (line[0].State.Contact, line[1].State.Contact));
        // The sink adds the second hover, at the place of the touch.
        Assert.Equal((0, line[1].State.X - 6, line[1].State.Y), (line[1].WaitMs, line[0].State.X, line[0].State.Y));
    }

    [Fact]
    public void A_moving_hover_comes_from_40_pixels_beside_the_start()
    {
        var line = Line(PanelWay.MovingHover);
        var touch = line.FindIndex(s => s.State.Contact == PenContact.Contact);
        var xs = line.Take(touch + 1).Select(s => s.State.X).ToList();

        Assert.Equal(40, xs[^1] - xs[0]);
        Assert.Equal(xs.Order().Distinct(), xs);
        Assert.Equal(33, line.Take(touch + 1).Skip(1).Sum(s => s.WaitMs));
    }

    [Fact]
    public void Each_tap_is_on_its_colour_and_the_pen_leaves_for_a_pause()
    {
        Assert.Equal(Count, Rounds.Count);
        foreach (var round in Rounds.Where(r => r.Way != PanelWay.NoTap))
        {
            Assert.All(
                round.Tap.SkipLast(1),
                s => Assert.Equal((PenContact.Contact, PlaceOf(round)), (s.State.Contact, Place(s))));
            Assert.Equal(PenContact.OutOfRange, round.Tap[^1].State.Contact);
            Assert.Equal(400, round.Line[0].WaitMs);
        }

        Assert.All(Rounds.Where(r => r.Way == PanelWay.NoTap), r => Assert.Empty(r.Tap));
    }

    [Fact]
    public void A_short_tap_hovers_for_16_ms_and_touches_one_place_for_16_ms()
    {
        var line = Line(PanelWay.ShortTap);
        var touch = line.FindIndex(s => s.State.Contact == PenContact.Contact);
        var lift = line.FindIndex(s => s.State.Contact == PenContact.OutOfRange);

        Assert.Equal(16, line.Take(touch + 1).Skip(1).Sum(s => s.WaitMs));
        Assert.Equal(16, line.Take(lift + 1).Skip(touch + 1).Sum(s => s.WaitMs));
        Assert.Single(line.Take(lift).Select(Place).Distinct());
        Assert.Equal(lift, line.Count - 1);
    }

    [Fact]
    public void The_pen_never_hovers_outside_the_area()
    {
        // Over a panel, a hovering pen can open a window that covers the next place.
        var hovers = Rounds.SelectMany(r => r.Steps).Where(s => s.State.Contact == PenContact.Hover).ToList();

        Assert.NotEmpty(hovers);
        Assert.All(hovers, s => Assert.True(Inside(Area, s), $"{s}"));
    }

    [Fact]
    public void The_smallest_area_has_12_pixels_for_each_row_and_gap()
    {
        Assert.Contains("at once", PanelPlan.Table(Rounds)[1], StringComparison.Ordinal);
        Assert.Null(Marked(372));
        Assert.Contains("300 by 372", Marked(371), StringComparison.Ordinal);

        static string? Marked(int height) => PanelPlan.Problem(
            new PenRegion(0, 0, 1200, 800), Panel, (124, 200), (400, 100), (700, 100 + height));
    }

    [Fact]
    public void The_label_comes_after_the_line_left_of_it_with_as_many_ticks_as_the_way()
    {
        Assert.Equal(Count, Rounds.Count);
        foreach (var round in Rounds)
        {
            var ticks = round.Label.Where(s => s.State.Contact == PenContact.Contact)
                .Select(s => s.State.X).Distinct().ToList();
            var lineStart = round.Line.First(s => s.State.Contact == PenContact.Contact).State.X;

            Assert.Equal((int)round.Way + 1, ticks.Count);
            Assert.True(ticks.Max() < lineStart - 10);
            Assert.Equal((int)round.Way + 1, round.Label.Count(s => s.State.Contact == PenContact.OutOfRange));
        }
    }

    [Fact]
    public void The_pen_touches_only_the_two_colours_and_the_area_and_ends_each_part_away()
    {
        Assert.Equal(Count, Rounds.Count);
        foreach (var step in Rounds.SelectMany(r => r.Steps).Where(s => s.State.Contact == PenContact.Contact))
            Assert.True(Place(step) == Panel || Place(step) == Second || Inside(Area, step), $"{step}");
        foreach (var round in Rounds)
        {
            Assert.Equal(PenContact.OutOfRange, round.Line[^1].State.Contact);
            Assert.Equal(PenContact.OutOfRange, round.Label[^1].State.Contact);
        }
    }

    [Fact]
    public void With_the_four_countdowns_the_run_stays_around_75_seconds()
    {
        var ms = Rounds.SelectMany(r => r.Steps).Sum(s => s.WaitMs);

        // Four countdowns of 7 s and 3 s of warning come on top.
        Assert.InRange(ms, 30_000, 46_000);
    }

    [Fact]
    public void Places_marked_as_asked_are_taken() =>
        Assert.Null(PanelPlan.Problem(new PenRegion(0, 0, 1200, 800), Panel, (124, 200), (400, 100), (1000, 680)));

    [Theory]
    [InlineData(1300, 200, 100, 260, 400, 100, 1000, 680)] // The first colour outside the window.
    [InlineData(100, 200, 1300, 260, 400, 100, 1000, 680)] // The second outside it.
    [InlineData(100, 200, 100, 260, 400, 100, 1300, 680)] // A corner outside it.
    [InlineData(100, 200, 100, 260, 1000, 680, 400, 100)] // The corners in the wrong order.
    [InlineData(100, 200, 100, 260, 400, 100, 650, 680)] // Too narrow.
    [InlineData(100, 200, 100, 260, 400, 100, 1000, 430)] // Too low.
    [InlineData(500, 200, 100, 260, 400, 100, 1000, 680)] // The first colour inside the area.
    [InlineData(100, 200, 500, 260, 400, 100, 1000, 680)] // The second inside it.
    [InlineData(100, 200, 116, 216, 400, 100, 1000, 680)] // The two colours too close.
    public void Other_places_are_refused(int px, int py, int sx, int sy, int fx, int fy, int tx, int ty) =>
        Assert.NotNull(PanelPlan.Problem(new PenRegion(0, 0, 1200, 800), (px, py), (sx, sy), (fx, fy), (tx, ty)));

    private static List<PanelStep> Line(PanelWay way)
    {
        Assert.Equal(Count, Rounds.Count);
        return [.. Rounds.First(r => r.Way == way).Line];
    }

    private static (int X, int Y) PlaceOf(PanelRound round) => round.Colour == 1 ? Panel : Second;

    private static (int X, int Y) Place(PanelStep step) => (step.State.X, step.State.Y);

    private static bool Inside(PenRegion region, PanelStep step) =>
        region.Limit(step.State.X, step.State.Y) == Place(step);
}
