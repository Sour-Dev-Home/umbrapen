using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>The pen's monitor gets other edges while Umbrapen runs (ADR 0014, "The view").</summary>
public sealed class FollowMonitorTests : IDisposable
{
    private const long Now = 50_000_000;

    private static readonly PenRegion Before = new(0, 0, 1920, 1080);

    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private uint _seq = 100;

    public FollowMonitorTests()
    {
        _follower = new StrokeFollower(_pen, Before);
        _follower.SetSurface(1, 1024, 768);
    }

    public void Dispose()
    {
        _pen.FailsToLeave = false;
        _pen.Dispose();
    }

    [Theory]
    [InlineData(0, 0, 1280, 720)]
    [InlineData(0, 0, 3840, 2160)]
    [InlineData(2560, 360, 1920, 1080)] // Another monitor came to the left, and begins higher.
    [InlineData(0, 0, 1080, 1920)] // Rotated.
    public void A_change_in_mid_stroke_lifts_at_the_old_place_and_the_next_Down_lands_right(
        int left, int top, int width, int height)
    {
        var after = new PenRegion(left, top, width, height);
        var old = _follower.View!;
        Frame(1, PenPhase.Down, 0.5f, 0.5f);
        Assert.Equal((960, 540, PenContact.Contact), (_pen.Last.X, _pen.Last.Y, _pen.Last.Contact));

        _follower.Follow(after);

        // Nothing but the lift, which has no place of its own.
        Assert.Equal(["touch 960 512", "away"], _pen.Log);
        Assert.Equal([after], _pen.Followed);
        Assert.Equal(after, _follower.Monitor);
        Assert.Equal(new PenView(2, after, PenView.Start(after, (1024, 768))), _follower.View);

        // What was on its way, and then the rest of the stroke on the new view.
        Frame(1, PenPhase.Move, 0.6f, 0.5f, old.Number);
        Frame(1, PenPhase.Move, 0.6f, 0.5f);
        Assert.Equal(2, _pen.Log.Count);

        Frame(2, PenPhase.Down, 0.5f, 0.5f);
        Assert.Equal(PenContact.Contact, _pen.Last.Contact);
        Assert.InRange(_pen.Last.X, left + (width / 2) - 1, left + (width / 2) + 1);
        Assert.InRange(_pen.Last.Y, top + (height / 2) - 1, top + (height / 2) + 1);
    }

    [Fact]
    public void A_view_that_was_moved_goes_back_to_the_start()
    {
        _follower.ShowView(new Message.WantedView(2, 0, 0.5f, 0.5f, 0.3f), Now);
        var after = new PenRegion(0, 0, 2560, 1440);

        _follower.Follow(after);

        Assert.Equal(new PenView(3, after, PenView.Start(after, (1024, 768))), _follower.View);
        // Later wishes and another surface count from the new monitor too.
        _follower.ShowView(new Message.WantedView(3, 0, 0, 0, 1), Now);
        Assert.Equal(new PenView(4, after, after), _follower.View);
        _follower.SetSurface(4, 768, 1024);
        Assert.Equal(after, _follower.View!.Monitor);
    }

    [Fact]
    public void A_lift_that_fails_changes_nothing_and_the_next_try_goes_on()
    {
        var after = new PenRegion(0, 0, 1280, 720);
        Frame(1, PenPhase.Down, 0.5f, 0.5f);
        var old = _follower.View;
        _pen.FailsToLeave = true;

        Assert.Throws<InvalidOperationException>(() => _follower.Follow(after));

        Assert.Equal(Before, _follower.Monitor);
        Assert.Same(old, _follower.View);
        Assert.Empty(_pen.Followed);
        _pen.FailsToLeave = false;
        _follower.Follow(after);
        Assert.Equal(after, _follower.Monitor);
        Assert.Equal([after], _pen.Followed);
        Assert.Equal("away", _pen.Log[^1]);
    }

    [Fact]
    public void The_same_edges_change_nothing_and_a_stroke_goes_on()
    {
        Frame(1, PenPhase.Down, 0.5f, 0.5f);
        var view = _follower.View;

        _follower.Follow(new PenRegion(0, 0, 1920, 1080));

        Assert.Same(view, _follower.View);
        Assert.Empty(_pen.Followed);
        Frame(1, PenPhase.Move, 0.5f, 0.5f);
        Assert.Equal(PenContact.Contact, _pen.Last.Contact);
    }

    [Fact]
    public void Without_a_session_the_next_one_begins_on_the_new_monitor()
    {
        _follower.End();
        var after = new PenRegion(1920, 0, 1280, 720);

        _follower.Follow(after);

        Assert.Null(_follower.View);
        _follower.SetSurface(1, 1280, 720);
        Assert.Equal(new PenView(2, after, after), _follower.View);
    }

    [Fact]
    public void After_the_pen_was_let_go_nothing_follows()
    {
        _follower.LetGo();

        _follower.Follow(new PenRegion(0, 0, 1280, 720));

        Assert.Equal(Before, _follower.Monitor);
        Assert.Empty(_pen.Followed);
    }

    private void Frame(ushort stroke, PenPhase phase, float x, float y, byte? view = null)
    {
        var sample = new PenSample(0, x, y, 0.5f, float.NaN, float.NaN, float.NaN, phase, SampleTraits.None, 0);
        _follower.Apply(
            new Message.PenFrame(
                _seq++, stroke, 0, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, view ?? _follower.View!.Number),
            Now);
    }
}
