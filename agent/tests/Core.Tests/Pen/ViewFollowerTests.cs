using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>The view that two fingers move, and the numbers that keep the pen on it (ADR 0014, ADR 0016).</summary>
public sealed class ViewFollowerTests : IDisposable
{
    private const long Now = 50_000_000;

    private static readonly PenRegion Screen = new(0, 0, 1000, 1000);

    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private uint _seq = 100;

    public ViewFollowerTests()
    {
        _follower = new StrokeFollower(_pen, Screen);
        _follower.SetSurface(1, 100, 100);
    }

    public void Dispose() => _pen.Dispose();

    [Fact]
    public void The_first_view_is_the_whole_area_and_there_is_none_without_a_session()
    {
        Assert.Equal(new PenView(1, Screen, Screen, Screen), _follower.View);

        _follower.End();

        Assert.Null(_follower.View);
        Assert.Null(new StrokeFollower(_pen, Screen).View);
    }

    [Fact]
    public void The_pen_draws_in_the_view_that_was_asked_for()
    {
        Want(0.5f, 0.25f, 0.5f);

        Assert.Equal(new PenView(2, Screen, Screen, new PenRegion(500, 250, 500, 500)), _follower.View);
        Frame(1, PenPhase.Down, 0.5f);
        Assert.Equal((750, 500), (_pen.Last.X, _pen.Last.Y));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void A_frame_from_another_view_is_dropped(byte view)
    {
        Want(0.5f, 0.5f, 0.5f);

        Frame(1, PenPhase.Down, 0.5f, view);
        Frame(1, PenPhase.Hover, 0.5f, view);
        Assert.Empty(_pen.Log);

        // It counts for nothing: neither its sequence number nor its stroke.
        Frame(1, PenPhase.Down, 0.5f);
        Assert.Equal(["touch 750 512"], _pen.Log);
    }

    [Fact]
    public void Frames_from_another_view_never_leave_the_pen_down()
    {
        Frame(1, PenPhase.Down, 0.5f);

        for (var at = 0; at <= 100_000; at += 10_000)
        {
            Frame(1, PenPhase.Move, 0.6f, 9, Now + at);
            _follower.Tick(Now + at);
        }

        Assert.Equal(["touch 500 512", "hover 500"], _pen.Log);
        _follower.Tick(Now + 250_000);
        Assert.Equal("away", _pen.Log[^1]);
    }

    [Fact]
    public void A_dropped_touch_still_counts_for_taps_and_so_does_its_end()
    {
        Frame(1, PenPhase.Down, 0.5f, 9);
        Assert.True(_follower.IsStrokeOpen(Now));

        Frame(1, PenPhase.Up, 0.5f, 9);
        Assert.False(_follower.IsStrokeOpen(Now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_view_stays_while_the_pen_touches(bool isFollowed)
    {
        var before = _follower.View;
        Frame(1, PenPhase.Down, 0.5f, isFollowed ? null : (byte)9);

        Want(0.5f, 0.5f, 0.5f);
        Assert.Same(before, _follower.View);

        Frame(1, PenPhase.Up, 0.5f, isFollowed ? null : (byte)9);
        Want(0.5f, 0.5f, 0.5f);
        Assert.NotSame(before, _follower.View);
    }

    [Fact]
    public void The_same_view_again_keeps_its_number()
    {
        Want(0.5f, 0.5f, 0.5f);
        var view = _follower.View;

        Want(0.5f, 0.5f, 0.5f);
        Want(7, 7, 0.5f);

        Assert.Same(view, _follower.View);
    }

    [Fact]
    public void The_number_goes_from_255_to_1_and_on_in_the_next_session()
    {
        for (var i = 0; i < 254; i++)
            Want(0, 0, i % 2 == 0 ? 0.5f : 1);
        Assert.Equal(255, _follower.View!.Number);
        Want(0, 0, 0.7f);
        Assert.Equal(1, _follower.View!.Number);

        _follower.End();
        _follower.SetSurface(1, 100, 100);

        // A frame or a picture from before the end must not pass for one of this session.
        Assert.Equal((byte)2, _follower.View!.Number);
        Assert.Equal(Screen, _follower.View.Shown);
    }

    [Fact]
    public void A_new_surface_keeps_the_view_and_gives_it_another_number()
    {
        Want(0.5f, 0.5f, 0.5f);
        Frame(1, PenPhase.Down, 0.5f);

        _follower.SetSurface(2, 200, 100);

        Assert.Equal(new PenView(3, Screen, Screen, new PenRegion(500, 500, 500, 500)), _follower.View);
        Assert.Equal("hover 750", _pen.Log[^1]);
        // Sent before the page knew.
        Frame(1, PenPhase.Move, 0.9f, 2);
        Assert.Equal("hover 750", _pen.Log[^1]);
        _follower.SetSurface(3, 200, 100);
        Assert.Equal(3, _follower.View!.Number);
    }

    [Fact]
    public void An_interruption_keeps_the_view()
    {
        Want(0.5f, 0.5f, 0.5f);
        var view = _follower.View;

        _follower.Interrupt();
        _follower.Tick(Now);

        Assert.Same(view, _follower.View);
    }

    [Fact]
    public void Without_a_session_no_view_can_be_asked_for()
    {
        _follower.End();

        Want(0.5f, 0.5f, 0.5f);

        Assert.Null(_follower.View);
    }

    [Fact]
    public void Another_drawing_area_shows_whole_before_the_next_stroke()
    {
        Want(0.5f, 0.5f, 0.5f);
        var right = new DrawingArea(0.5, 0, 0.5, 1);
        _follower.Choose(PenSettings.Default with { Area = right });

        _follower.Tick(Now);

        var area = new PenRegion(500, 0, 500, 1000);
        Assert.Equal(new PenView(3, Screen, area, area), _follower.View);
    }

    [Fact]
    public void A_drawing_area_chosen_during_a_stroke_waits_for_its_end()
    {
        Frame(1, PenPhase.Down, 0.5f);
        var before = _follower.View;
        _follower.Choose(PenSettings.Default with { Area = DrawingArea.Centred(0.5) });

        _follower.Tick(Now);
        Frame(1, PenPhase.Move, 0.6f);
        Assert.Same(before, _follower.View);

        Frame(1, PenPhase.Up, 0.6f);
        _follower.Tick(Now);
        Assert.NotSame(before, _follower.View);
    }

    [Fact]
    public void The_stroke_that_brings_a_new_area_is_not_drawn_with_the_old_ones_places()
    {
        _follower.Choose(PenSettings.Default with { Area = DrawingArea.Centred(0.5) });

        // No tick in between: the page still believed the old view when it sent this.
        Frame(1, PenPhase.Down, 0.2f);
        Assert.Empty(_pen.Log);

        Frame(1, PenPhase.Move, 0.2f);
        Assert.Equal(["touch 350 512"], _pen.Log);
    }

    [Fact]
    public void Another_feel_keeps_the_view_and_its_number()
    {
        Want(0.5f, 0.5f, 0.5f);
        var view = _follower.View;

        _follower.Choose(PenSettings.Default with { Feel = PenFeel.Firm });
        _follower.Tick(Now);

        Assert.Same(view, _follower.View);
    }

    [Fact]
    public void Switched_off_on_the_PC_the_view_is_whole_and_stays_so()
    {
        Want(0.5f, 0.5f, 0.5f);

        _follower.Choose(PenSettings.Default with { ViewFromIPad = false });
        _follower.Tick(Now);
        Assert.Equal(Screen, _follower.View!.Shown);
        Want(0.5f, 0.5f, 0.5f);

        Assert.Equal(Screen, _follower.View!.Shown);
    }

    [Fact]
    public void A_raise_that_fails_is_owed_and_the_pen_never_draws_in_the_old_view()
    {
        Frame(1, PenPhase.Down, 0.5f);
        _pen.FailsToHover = true;
        Assert.Throws<InvalidOperationException>(() => _follower.SetSurface(2, 200, 100));
        Assert.Equal(2, _follower.View!.Number);
        _pen.FailsToHover = false;

        _follower.Tick(Now);

        Assert.Equal("hover 500", _pen.Log[^1]);
    }

    private void Want(float left, float top, float size) =>
        _follower.ShowView(new Message.WantedView(1, 0, left, top, size), Now);

    private void Frame(ushort stroke, PenPhase phase, float x, byte? view = null, long nowUs = Now)
    {
        var sample = new PenSample(
            0, x, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, SampleTraits.None, 0);
        _follower.Apply(
            new Message.PenFrame(
                _seq++, stroke, 0, new[] { sample }, ReadOnlyMemory<PenSample>.Empty,
                view ?? _follower.View?.Number ?? 0),
            nowUs);
    }
}
