using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using static Umbrapen.Session.Tests.Sessions.HeldTouchDesk;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// Krita loses a stroke that begins on its canvas right after a tap on a panel, unless the pen hovered there a moment
/// before (docs/reference/target-apps.md). Which touches wait, and what the pen does then.
/// </summary>
public sealed class HeldTouchTests : IDisposable
{
    private readonly HeldTouchDesk _desk = new();

    public void Dispose() => _desk.Dispose();

    [Fact]
    public void A_touch_far_from_the_last_one_hovers_there_for_16_ms_first()
    {
        _desk.TapOnThePanel();

        _desk.Send(PenPhase.Down, Canvas, stroke: 2);
        Assert.Equal(["0 hover 500"], _desk.Log);
        _desk.PassTo(15);
        Assert.Single(_desk.Log);
        _desk.PassTo(16);

        Assert.Equal(["0 hover 500", "16 touch 500 512"], _desk.Log);
        // Asked for at once, and again at each tick that comes before the time.
        Assert.Equal([16 * Ms, 6 * Ms, 1 * Ms], _desk.Wakes);
    }

    [Fact]
    public void What_comes_meanwhile_follows_at_once_in_order_with_its_pressure()
    {
        _desk.TouchTheCanvas();
        _desk.PassTo(6);
        _desk.Pressure01 = 0.25f;
        _desk.Send(PenPhase.Move, 0.51f, stroke: 2);
        _desk.PassTo(12);
        _desk.Pressure01 = 0.75f;
        _desk.Send(PenPhase.Move, 0.52f, stroke: 2);
        _desk.PassTo(16);
        _desk.PassTo(20);
        _desk.Send(PenPhase.Move, 0.53f, stroke: 2);

        Assert.Equal(
            ["0 hover 500", "16 touch 500 512", "16 touch 509 256", "16 touch 519 768", "20 touch 529 768"], _desk.Log);
    }

    [Fact]
    public void A_frame_that_comes_after_the_wait_brings_the_touch_along_without_a_tick()
    {
        _desk.TouchTheCanvas();

        _desk.World.NowMicros += 17 * Ms;
        _desk.Send(PenPhase.Move, 0.51f, stroke: 2);

        Assert.Equal(["0 hover 500", "17 touch 500 512", "17 touch 509 512"], _desk.Log);
    }

    [Fact]
    public void A_new_stroke_during_the_wait_loses_nothing_of_the_one_before()
    {
        _desk.TouchTheCanvas();
        _desk.PassTo(5);
        _desk.Send(PenPhase.Down, 0.51f, stroke: 3);

        Assert.Equal(["0 hover 500", "5 touch 500 512", "5 hover 500", "5 touch 509 512"], _desk.Log);
    }

    [Theory]
    [InlineData(150, 0.9f)] // Quick, however far: a rhythm game.
    [InlineData(199, 0.9f)]
    [InlineData(200, 0.06f)] // Near: handwriting, dots.
    [InlineData(990, 0.1f)]
    public void A_quick_touch_and_a_near_one_go_out_at_once(int afterMs, float x)
    {
        _desk.TapOnThePanel(afterMs);

        _desk.Send(PenPhase.Down, x, stroke: 2);

        Assert.StartsWith("0 touch", Assert.Single(_desk.Log), StringComparison.Ordinal);
        Assert.Empty(_desk.Wakes);
    }

    [Theory]
    [InlineData(200, 0.11f)]
    [InlineData(1_000, 0.05f)] // Long after: the panel may lie right beside the drawing.
    public void One_further_away_and_one_after_a_long_pause_wait(int afterMs, float x)
    {
        _desk.TapOnThePanel(afterMs);

        _desk.Send(PenPhase.Down, x, stroke: 2);

        Assert.StartsWith("0 hover", Assert.Single(_desk.Log), StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_touch_of_all_does_not_wait()
    {
        _desk.Pen.Start();

        _desk.Send(PenPhase.Down, Canvas);

        Assert.Equal(["0 touch 500 512"], _desk.Log);
    }

    [Fact]
    public void A_touch_beside_where_the_last_stroke_began_does_not_wait()
    {
        // As in hatching: the next line begins beside the beginning of the last.
        _desk.Send(PenPhase.Down, 0.2f);
        _desk.Send(PenPhase.Move, 0.6f);
        _desk.Send(PenPhase.Up, 0.6f);
        _desk.Pass(400);
        _desk.Pen.Start();

        _desk.Send(PenPhase.Down, 0.22f, stroke: 2);

        Assert.Equal(["0 touch 219 512"], _desk.Log);
    }

    [Fact]
    public void A_pen_that_already_hovered_near_the_place_does_not_wait()
    {
        _desk.TapOnThePanel();
        _desk.Send(PenPhase.Hover, 0.48f);
        _desk.PassTo(8);
        _desk.Send(PenPhase.Hover, 0.49f);
        _desk.PassTo(16);

        _desk.Send(PenPhase.Down, 0.5f, stroke: 2);

        Assert.Equal(["0 hover 479", "8 hover 490", "16 touch 500 512"], _desk.Log);
    }

    [Fact]
    public void A_pen_that_has_only_just_come_waits_for_the_rest()
    {
        _desk.TapOnThePanel();
        _desk.Send(PenPhase.Hover, 0.3f);
        _desk.PassTo(20);
        _desk.Send(PenPhase.Hover, 0.49f);
        _desk.PassTo(30);

        _desk.Send(PenPhase.Down, 0.5f, stroke: 2);
        _desk.PassTo(35);
        Assert.Equal(["0 hover 300", "20 hover 490", "30 hover 500"], _desk.Log);
        _desk.PassTo(36);

        Assert.Equal("36 touch 500 512", _desk.Log[^1]);
        Assert.Equal([6 * Ms, 1 * Ms], _desk.Wakes);
    }

    [Fact]
    public void A_pen_that_drifted_a_little_and_rests_beside_the_place_does_not_wait()
    {
        _desk.TapOnThePanel();
        _desk.Send(PenPhase.Hover, 0.5f);
        _desk.PassTo(8);
        // Near where it began to hover, and the touch is near this, but not near the beginning.
        _desk.Send(PenPhase.Hover, 0.5395f);
        _desk.PassTo(60);

        _desk.Send(PenPhase.Down, 0.5415f, stroke: 2);

        Assert.Equal(["0 hover 500", "8 hover 539", "60 touch 541 512"], _desk.Log);
    }

    [Fact]
    public void A_pen_that_drifted_waits_only_for_the_rest()
    {
        _desk.TapOnThePanel();
        _desk.Send(PenPhase.Hover, 0.5f);
        _desk.PassTo(4);
        _desk.Send(PenPhase.Hover, 0.5395f);
        _desk.PassTo(8);

        _desk.Send(PenPhase.Down, 0.5415f, stroke: 2);
        _desk.PassTo(16);

        Assert.Equal(["0 hover 500", "4 hover 539", "8 hover 541", "16 touch 541 512"], _desk.Log);
    }

    [Fact]
    public void A_touch_that_began_too_light_to_draw_counts_as_hovering()
    {
        _desk.Input.Choose(new PenSettings(PenFeel.Custom, Custom: new PressureCurve(0.2f, 1, 1)));
        _desk.TapOnThePanel();
        _desk.Pressure01 = 0.1f;
        _desk.Send(PenPhase.Down, 0.5f, stroke: 2);
        _desk.PassTo(16);

        _desk.Pressure01 = 1;
        _desk.Send(PenPhase.Move, 0.5f, stroke: 2);

        Assert.Equal(["0 hover 500", "16 touch 500 1024"], _desk.Log);
    }

    [Fact]
    public void An_eraser_hovers_as_one()
    {
        _desk.TapOnThePanel();
        _desk.Traits = SampleTraits.Eraser;

        _desk.Send(PenPhase.Down, Canvas, stroke: 2);
        _desk.PassTo(16);

        Assert.Equal(["0 hover 500 eraser", "16 touch 500 512 eraser"], _desk.Log);
    }

    [Fact]
    public void The_touch_counts_for_finger_taps_and_for_mirroring_from_the_start()
    {
        _desk.TouchTheCanvas();

        Assert.True(_desk.Input.IsStrokeOpen);
        Assert.Equal(_desk.World.NowMicros, _desk.Input.LastContactUs);
    }
}
