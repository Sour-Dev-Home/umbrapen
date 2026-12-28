using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using static Umbrapen.Session.Tests.Sessions.HeldTouchDesk;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// A touch that waited doesn't lift in the instant in which it goes out: it lasts as long as it did on the glass, or
/// 16 ms if that was longer (ADR 0014, "The hover before a touch").
/// </summary>
public sealed class HeldLiftTests : IDisposable
{
    private readonly HeldTouchDesk _desk = new();

    public void Dispose() => _desk.Dispose();

    [Fact]
    public void A_tap_shorter_than_the_wait_lasts_as_long_as_on_the_glass()
    {
        _desk.TouchTheCanvas();
        _desk.PassTo(5);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.PassTo(16);
        Assert.Equal(["0 hover 500", "16 touch 500 512"], _desk.Log);
        Assert.Equal(5 * Ms, _desk.Wakes[^1]);
        _desk.PassTo(20);
        Assert.True(_desk.Input.IsStrokeOpen);
        Assert.Equal(2, _desk.Log.Count);
        _desk.PassTo(21);

        Assert.Equal(["0 hover 500", "16 touch 500 512", "21 hover 500"], _desk.Log);
        Assert.False(_desk.Input.IsStrokeOpen);
        Assert.Null(_desk.Input.Pressing01);
        _desk.PassTo(400);
        _desk.Server.Pause();
        Assert.Equal(["fine 2"], _desk.Lost);
    }

    [Theory]
    [InlineData(17, 32)]
    [InlineData(20, 32)]
    [InlineData(31, 32)]
    [InlineData(32, 32)]
    [InlineData(45, 45)] // Its contact was long enough: the lift as ever.
    public void A_longer_tap_lasts_at_least_16_ms(int upAtMs, int liftsAtMs)
    {
        _desk.TouchTheCanvas();
        _desk.PassTo(16);
        _desk.PassTo(upAtMs);

        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.PassTo(liftsAtMs);

        Assert.Equal(["0 hover 500", "16 touch 500 512", $"{liftsAtMs} hover 500"], _desk.Log);
    }

    [Fact]
    public void The_next_frame_brings_the_lift_along_without_a_tick()
    {
        _desk.TapOnTheCanvas();

        _desk.World.NowMicros += 5 * Ms;
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);

        Assert.Equal("22 hover 500", _desk.Log[^1]);
    }

    [Fact]
    public void A_tap_that_gets_too_light_before_it_ends_lasts_as_long_too()
    {
        _desk.Input.Choose(new PenSettings(PenFeel.Custom, Custom: new PressureCurve(0.2f, 1, 1)));
        _desk.Pressure01 = 1;
        _desk.TouchTheCanvas();
        _desk.PassTo(6);
        _desk.Pressure01 = 0.1f;
        _desk.Send(PenPhase.Move, Canvas, stroke: 2);
        _desk.PassTo(8);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.PassTo(16);
        _desk.PassTo(22);

        Assert.Equal(["0 hover 500", "16 touch 500 1024", "22 hover 500"], _desk.Log);
    }

    [Fact]
    public void A_new_stroke_lifts_at_once()
    {
        _desk.TapOnTheCanvas();

        _desk.Send(PenPhase.Down, 0.51f, stroke: 3);

        Assert.Equal(["0 hover 500", "16 touch 500 512", "17 hover 500", "17 touch 509 512"], _desk.Log);
    }

    [Fact]
    public void A_new_surface_lifts_at_once()
    {
        _desk.TapOnTheCanvas();

        _desk.SayHello(width: 50);
        Assert.Equal("17 hover 500", _desk.Log[^1]);
        _desk.PassTo(60);

        Assert.Equal(1, _desk.Touches);
    }

    [Fact]
    public void A_touch_that_did_not_wait_lifts_as_ever()
    {
        _desk.TapOnThePanel(thenMs: 100);

        _desk.Send(PenPhase.Down, Canvas, stroke: 2);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);

        Assert.Equal(["0 touch 500 512", "0 hover 500"], _desk.Log);
    }

    [Fact]
    public void Times_that_make_no_sense_never_hold_the_pen_down()
    {
        _desk.TouchTheCanvas();
        // Its time lies before the touch's.
        _desk.PassTo(4);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2, ageMs: 20);
        _desk.PassTo(16);

        Assert.Equal(["0 hover 500", "16 touch 500 512", "16 hover 500"], _desk.Log);
    }

    [Fact]
    public void A_lift_that_fails_is_tried_again()
    {
        _desk.TapOnTheCanvas();
        _desk.Pen.Broken = state => state.Contact == PenContact.Hover;
        _desk.World.NowMicros += 4 * Ms;
        Assert.Throws<InvalidOperationException>(_desk.Input.Tick);

        _desk.Pen.Broken = null;
        _desk.Input.Tick();

        Assert.Equal("21 hover 500", _desk.Log[^1]);
    }
}
