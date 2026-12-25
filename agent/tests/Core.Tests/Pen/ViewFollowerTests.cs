using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>The view that fingers move, and the numbers that keep the pen on it (ADR 0014, ADR 0016).</summary>
public sealed class ViewFollowerTests : IDisposable
{
    private const long Now = 50_000_000;

    private static readonly PenRegion Screen = new(0, 0, 1000, 1000);

    private static readonly PenSettings Still = PenSettings.Default with { ViewFromIPad = false, ViewByOneFinger = false };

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
    public void The_first_view_is_the_start_and_there_is_none_without_a_session()
    {
        Assert.Equal(View(1, Screen), _follower.View);

        _follower.End();

        Assert.Null(_follower.View);
        Assert.Null(new StrokeFollower(_pen, Screen).View);
        // Half as wide as high: no strip of the iPad stays empty.
        _follower.SetSurface(1, 50, 100);
        Assert.Equal(View(2, new PenRegion(250, 0, 500, 1000)), _follower.View);
    }

    [Fact]
    public void The_pen_draws_in_the_view_that_was_asked_for()
    {
        Want(0.5f, 0.25f, 0.5f);

        Assert.Equal(View(2, new PenRegion(500, 250, 500, 500)), _follower.View);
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
    public void A_new_surface_keeps_a_moved_views_place_and_scale_and_gives_it_another_number()
    {
        Want(0.5f, 0.5f, 0.5f);
        Frame(1, PenPhase.Down, 0.5f);

        // Five pixels for one of the iPad's units, as before.
        _follower.SetSurface(2, 60, 100);

        Assert.Equal(View(3, new PenRegion(600, 500, 300, 500)), _follower.View);
        Assert.Equal("hover 750", _pen.Log[^1]);
        // Sent before the page knew.
        Frame(1, PenPhase.Move, 0.9f, 2);
        Assert.Equal("hover 750", _pen.Log[^1]);
        _follower.SetSurface(3, 60, 100);
        Assert.Equal(3, _follower.View!.Number);
    }

    [Fact]
    public void An_iPad_that_is_turned_at_the_start_gets_the_start_for_its_new_shape()
    {
        _follower.SetSurface(2, 100, 50);
        Assert.Equal(View(2, new PenRegion(0, 250, 1000, 500)), _follower.View);

        _follower.SetSurface(3, 50, 100);
        Assert.Equal(View(3, new PenRegion(250, 0, 500, 1000)), _follower.View);
    }

    [Fact]
    public void An_iPad_that_is_turned_with_the_whole_monitor_in_view_draws_where_its_new_shape_says()
    {
        _follower.SetSurface(2, 100, 50);
        Want(0, 0, 1);
        Assert.Equal(Screen, _follower.View!.Shown);
        var before = _follower.View.Number;

        _follower.SetSurface(3, 50, 100);
        Frame(1, PenPhase.Down, 0.2f);

        Assert.Equal((Screen, (byte)(before + 1)), (_follower.View.Shown, _follower.View.Number));
        Assert.Equal((200, 500), (_pen.Last.X, _pen.Last.Y));
    }

    [Theory]
    [InlineData(PenPhase.Down)]
    [InlineData(PenPhase.Hover)]
    public void The_view_moves_to_every_edge_of_the_monitor_also_at_the_starts_size(PenPhase phase)
    {
        _follower.SetSurface(2, 50, 100);

        Want(0, 0, 0.5f);
        Frame(1, phase, 0);
        Assert.Equal((0, 500), (_pen.Last.X, _pen.Last.Y));
        Frame(1, phase, 1);
        Assert.Equal(499, _pen.Last.X);
        Frame(1, PenPhase.Up, 0);

        Want(1, 0, 0.5f);
        Frame(2, phase, 0);
        Assert.Equal(500, _pen.Last.X);
        Frame(2, phase, 1);
        Assert.Equal((999, 500), (_pen.Last.X, _pen.Last.Y));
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
    public void Switches_that_leave_one_way_to_move_keep_the_view_and_its_number_and_the_iPad_is_told()
    {
        Want(0.5f, 0.5f, 0.5f);
        var view = _follower.View!;
        Assert.Equal(ViewFingers.One | ViewFingers.Two, view.Fingers);
        Frame(1, PenPhase.Down, 0.5f);
        Frame(1, PenPhase.Up, 0.5f);
        var moves = _pen.Log.Count;

        _follower.Choose(PenSettings.Default with { ViewFromIPad = false });
        _follower.Tick(Now);
        Assert.Equal(view with { Fingers = ViewFingers.One }, _follower.View);

        _follower.Choose(PenSettings.Default with { ViewByOneFinger = false });
        _follower.Tick(Now);
        Assert.Equal(view with { Fingers = ViewFingers.Two }, _follower.View);

        Want(0, 0, 0.5f);
        Assert.Equal(new PenRegion(0, 0, 500, 500), _follower.View!.Shown);
        Assert.Equal(moves, _pen.Log.Count);
    }

    [Fact]
    public void Moving_switched_off_during_a_stroke_waits_for_its_end()
    {
        Want(0.5f, 0.5f, 0.5f);
        Frame(1, PenPhase.Down, 0.5f);
        var before = _follower.View;
        _follower.Choose(Still);

        _follower.Tick(Now);
        Frame(1, PenPhase.Move, 0.6f);
        Assert.Same(before, _follower.View);

        Frame(1, PenPhase.Up, 0.6f);
        _follower.Tick(Now);
        Assert.Equal((Screen, ViewFingers.None), (_follower.View!.Shown, _follower.View.Fingers));
    }

    [Fact]
    public void The_stroke_that_brings_another_view_is_not_drawn_with_the_old_ones_places()
    {
        Want(0.5f, 0.5f, 0.5f);
        _follower.Choose(Still);

        // No tick in between: the page still believed the old view when it sent this.
        Frame(1, PenPhase.Down, 0.2f);
        Assert.Empty(_pen.Log);
        // The Pencil is on the glass all the same, so a finger's tap must not press anything.
        Assert.True(_follower.IsStrokeOpen(Now));

        Frame(1, PenPhase.Move, 0.2f);
        Assert.Equal(["touch 200 512"], _pen.Log);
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
    public void With_both_switches_off_on_the_PC_the_view_is_the_start_and_stays_so()
    {
        _follower.SetSurface(2, 50, 100);
        Want(0.5f, 0.5f, 0.25f);

        _follower.Choose(Still);
        _follower.Tick(Now);
        var start = new PenRegion(250, 0, 500, 1000);
        Assert.Equal((start, ViewFingers.None), (_follower.View!.Shown, _follower.View.Fingers));
        Want(0.5f, 0.5f, 0.25f);

        Assert.Equal(start, _follower.View!.Shown);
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

    private static PenView View(byte number, PenRegion shown) =>
        new(number, Screen, shown, ViewFingers.One | ViewFingers.Two);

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
