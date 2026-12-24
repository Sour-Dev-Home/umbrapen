using System.Windows;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.App.Tests;

/// <summary>
/// When and where the PC shows the edge of what the iPad covers. That it looks right is checked by hand.
/// </summary>
public sealed class OutlineRuleTests
{
    private const long Second = 1_000_000;

    // More than the 0.6 s that the longest move takes, and less than the second for which a resting outline shows.
    private const long Rested = 900_000;

    // The second screen lies to the left, so the main one doesn't begin at the corner of them all.
    private static readonly PenRegion Monitor = new(1920, 0, 1000, 800);
    private static readonly PenView Whole = new(1, Monitor, Monitor, ViewFingers.Two);
    private static readonly PenView Part = At(100, 80, 500, 400);
    private static readonly PenView Moved = At(400, 280, 500, 400);

    private const long Fade = 200_000;

    private readonly OutlineRule _rule = new(Fade);

    [Fact]
    public void It_shows_while_the_view_moves_and_a_second_longer()
    {
        Assert.Null(Look(Whole, 0));

        Assert.Equal(new PenRegion(100, 80, 500, 400), Look(Part, 10));
        Assert.NotNull(Look(Part, 10 + Second - 1));
        Assert.Null(Look(Part, 10 + Second));

        // Back again is a move too.
        Assert.Equal(new PenRegion(0, 0, 1000, 800), Look(Whole with { Number = 3 }, 3 * Second));
    }

    [Fact]
    public void The_beginning_and_the_end_of_a_session_show_nothing()
    {
        Assert.Null(Look(null, 0));
        Assert.Null(Look(Whole, 1));
        Assert.NotNull(Look(Part, 2));
        Assert.Null(Look(null, 3));
        Assert.Null(Look(Part, 4));
    }

    [Fact]
    public void Another_number_or_other_switches_show_nothing()
    {
        Assert.Null(Look(Whole, 0));
        Assert.Null(Look(Whole with { Number = 2 }, 1));
        Assert.Null(Look(Whole with { Number = 2, Fingers = ViewFingers.None }, 2));
    }

    [Fact]
    public void It_eases_from_where_it_shows_and_ends_on_the_views_pixels()
    {
        ShowPart();

        Assert.Equal(new PenRegion(100, 80, 500, 400), Look(Moved, 0));
        Assert.True(_rule.IsMoving);
        // After 80 ms, 1/e of the way is left: 110 of 300 pixels, and 74 of 200.
        Assert.Equal(new PenRegion(290, 206, 500, 400), Look(Moved, 80_000));
        Assert.Equal(new PenRegion(400, 280, 500, 400), Look(Moved, Rested));
        Assert.False(_rule.IsMoving);
    }

    [Fact]
    public void All_four_edges_ease_in_a_zoom()
    {
        ShowPart();
        var zoomed = At(200, 180, 300, 200);

        Look(zoomed, 0);

        Assert.Equal(new PenRegion(163, 143, 374, 274), Look(zoomed, 80_000));
        Assert.Equal(new PenRegion(200, 180, 300, 200), Look(zoomed, Rested));
    }

    [Fact]
    public void Where_it_is_depends_on_the_clock_and_not_on_how_often_it_looks()
    {
        ShowPart();
        for (var nowUs = 0L; nowUs < 80_000; nowUs += 4_000)
            Look(Moved, nowUs);

        Assert.Equal(new PenRegion(290, 206, 500, 400), Look(Moved, 80_000));
    }

    [Fact]
    public void A_drag_is_followed_closely_forwards_only_and_without_a_resize()
    {
        ShowPart();
        var before = 100;
        // 600 pixels a second, told 30 times a second and drawn 120 times.
        for (var frame = 0; frame < 60; frame++)
        {
            var told = 100 + (20 * (frame / 4));
            var shown = Look(At(told, 80, 500, 400), frame * 8_333L);

            Assert.NotNull(shown);
            Assert.Equal((500, 400), (shown.Value.Width, shown.Value.Height));
            Assert.InRange(shown.Value.Left, Math.Max(before, told - 60), told);
            before = shown.Value.Left;
        }

        Assert.InRange(before, 300, 379);
    }

    [Fact]
    public void It_shows_for_a_second_after_it_stopped()
    {
        ShowPart();
        var nowUs = 0L;
        Look(Moved, nowUs);
        while (_rule.IsMoving)
            Look(Moved, nowUs += 8_000);

        Assert.InRange(nowUs, 400_000, 600_000);
        Assert.NotNull(Look(Moved, nowUs + Second - 1));
        Assert.Null(Look(Moved, nowUs + Second));
    }

    [Fact]
    public void A_look_that_comes_late_finds_it_at_rest_and_still_shows_it()
    {
        ShowPart();
        Look(Moved, 0);

        Assert.Equal(new PenRegion(400, 280, 500, 400), Look(Moved, 5 * Second));
        Assert.False(_rule.IsMoving);
    }

    [Fact]
    public void It_never_comes_from_an_old_place()
    {
        ShowPart();
        Look(Part, 2 * Second);
        Assert.Equal(new PenRegion(400, 280, 500, 400), Look(Moved, 3 * Second));
        Assert.False(_rule.IsMoving);

        // The session ends on the way to the next place.
        Look(Part, (3 * Second) + 1);
        Assert.True(_rule.IsMoving);
        Look(null, (3 * Second) + 2);
        Assert.False(_rule.IsMoving);
        Look(Part, (3 * Second) + 3);
        Assert.Equal(new PenRegion(400, 280, 500, 400), Look(Moved, (3 * Second) + 4));
    }

    [Fact]
    public void A_move_eases_while_the_outline_still_fades()
    {
        ShowPart();
        Assert.Null(Look(Part, Second));

        Assert.Equal(new PenRegion(100, 80, 500, 400), Look(Moved, Second + Fade - 1));
        Assert.True(_rule.IsMoving);
    }

    [Fact]
    public void A_move_after_the_fade_begins_at_its_new_place()
    {
        ShowPart();
        Assert.Null(Look(Part, Second));

        Assert.Equal(new PenRegion(400, 280, 500, 400), Look(Moved, Second + Fade));
        Assert.False(_rule.IsMoving);
    }

    [Fact]
    public void An_outline_that_no_look_took_away_still_shows()
    {
        ShowPart();

        Assert.Equal(new PenRegion(100, 80, 500, 400), Look(Moved, 3 * Second));
        Assert.True(_rule.IsMoving);
    }

    [Fact]
    public void Pixels_become_units_by_the_monitors_scaling() => Assert.Equal(
        new Rect(100, 80, 400, 320), ViewOutline.InUnits(new PenRegion(125, 100, 500, 400), new DpiScale(1.25, 1.25)));

    [Theory]
    [InlineData(1000, 800, 1000, 799)]
    [InlineData(1920, 1080, 1000, 800)]
    [InlineData(640, 480, 640, 479)]
    [InlineData(0, 0, 1, 1)] // Windows didn't say.
    public void The_window_stays_on_the_monitor_as_it_is_now(int nowWidth, int nowHeight, int width, int height) =>
        Assert.Equal((width, height), ViewOutline.WindowSize(Monitor, (nowWidth, nowHeight)));

    [Fact]
    public void On_another_monitor_it_is_there_at_once()
    {
        ShowPart();
        Look(Moved, 0);
        var other = new PenView(9, new PenRegion(0, 0, 1920, 1080), new PenRegion(10, 20, 640, 480), ViewFingers.Two);

        Assert.Equal(new PenRegion(10, 20, 640, 480), Look(other, 1));
        Assert.False(_rule.IsMoving);
    }

    [Fact]
    public void Without_animations_it_jumps()
    {
        ShowPart();
        Look(Moved, 0);
        // Switched off on the way.
        Assert.Equal(new PenRegion(400, 280, 500, 400), _rule.Look(Moved, 1, isAnimated: false));
        Assert.Equal(new PenRegion(100, 80, 500, 400), _rule.Look(Part, 2, isAnimated: false));
        Assert.False(_rule.IsMoving);
    }

    // A view, by its place on the monitor.
    private static PenView At(int left, int top, int width, int height) =>
        Whole with { Number = 2, Shown = new PenRegion(Monitor.Left + left, Monitor.Top + top, width, height) };

    // The outline is at Part, at rest, a moment before the time 0.
    private void ShowPart()
    {
        Look(Whole, -2);
        Look(Part, -1);
    }

    private PenRegion? Look(PenView? view, long nowUs) => _rule.Look(view, nowUs, isAnimated: true);
}
