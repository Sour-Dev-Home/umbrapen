using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using static Umbrapen.Session.Tests.Sessions.HeldTouchDesk;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>The record of lost strokes and the delay figures say what became of a touch that waited.</summary>
public sealed class HeldTouchRecordTests : IDisposable
{
    private readonly HeldTouchDesk _desk = new();

    public void Dispose() => _desk.Dispose();

    [Fact]
    public void A_touch_dropped_by_an_interruption_counts_as_a_lost_stroke()
    {
        _desk.TouchTheCanvas();

        _desk.Input.Interrupt();
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        Assert.Equal(["AfterInterruption All"], _desk.Lost);

        _desk.Send(PenPhase.Down, Canvas, stroke: 3);
        _desk.Pass(50);
        _desk.Send(PenPhase.Up, Canvas, stroke: 3);
        _desk.Server.Pause();
        Assert.Equal(["AfterInterruption All", "fine 2"], _desk.Lost);
        Assert.Equal(1, _desk.Touches);
    }

    [Theory]
    [InlineData(PenPhase.Move)]
    [InlineData(PenPhase.Up)]
    public void A_later_frame_that_is_dropped_during_the_wait_is_no_lost_start(PenPhase late)
    {
        _desk.TouchTheCanvas();

        _desk.Send(late, Canvas, stroke: 2, ageMs: 251);
        _desk.PassTo(16);
        _desk.PassTo(40);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.Server.Pause();

        Assert.Contains("16 touch 500 512", _desk.Log);
        Assert.Equal(["fine 2"], _desk.Lost);
    }

    [Fact]
    public void A_touch_dropped_after_its_end_was_dropped_is_lost_too()
    {
        _desk.TouchTheCanvas();
        _desk.Send(PenPhase.Up, Canvas, stroke: 2, ageMs: 251);

        _desk.Input.Interrupt();
        _desk.Server.Pause();

        Assert.Equal(["AfterInterruption All", "fine 1"], _desk.Lost);
    }

    [Fact]
    public void A_touch_that_Windows_never_took_counts_as_a_lost_stroke()
    {
        _desk.TouchTheCanvas();
        _desk.Pen.Broken = state => state.Contact == PenContact.Contact;

        _desk.World.NowMicros += 16 * Ms;
        Assert.Throws<InvalidOperationException>(_desk.Input.Tick);
        _desk.Send(PenPhase.Up, 0.5f, stroke: 2);

        Assert.Equal(["WindowsRefused All"], _desk.Lost);
    }

    [Fact]
    public void The_figures_have_the_wait_in_them()
    {
        _desk.TapOnThePanel();
        var before = _desk.Delay.Summarise();

        _desk.Send(PenPhase.Down, Canvas, stroke: 2);
        Assert.Equal(before.Injected, _desk.Delay.Summarise().Injected);
        _desk.PassTo(6);
        _desk.Send(PenPhase.Move, 0.51f, stroke: 2);
        _desk.PassTo(16);

        var after = _desk.Delay.Summarise();
        Assert.Equal(before.Injected + 2, after.Injected);
        Assert.Equal(16 * Ms, after.Total.MaxUs);
        Assert.Equal(16 * Ms, after.Newest.MaxUs);
        Assert.Equal(before.Newest.Count + 2, after.Newest.Count);
        Assert.Equal((before.NotInjected, before.Repeats), (after.NotInjected, after.Repeats));
    }

    [Fact]
    public void They_have_the_wait_of_a_lift_in_them_too()
    {
        _desk.TapOnTheCanvas();
        var before = _desk.Delay.Summarise();

        _desk.PassTo(21);

        var after = _desk.Delay.Summarise();
        Assert.Equal((before.Injected + 1, before.NotInjected), (after.Injected, after.NotInjected));
        // The tap ended at 5, and the pen rose at 21.
        Assert.Equal(16 * Ms, after.Total.MaxUs);
    }

    [Fact]
    public void A_dropped_touch_is_counted_as_skipped()
    {
        _desk.TapOnThePanel();
        var before = _desk.Delay.Summarise();
        _desk.Send(PenPhase.Down, Canvas, stroke: 2);

        _desk.Input.Interrupt();

        var after = _desk.Delay.Summarise();
        Assert.Equal((before.Injected, before.NotInjected + 1), (after.Injected, after.NotInjected));
    }
}
