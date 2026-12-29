#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>Which strokes count as lost, and for what reason (<c>--log-lost-strokes</c>).</summary>
public sealed class LostStrokeTests : IDisposable
{
    private const long Ms = 1_000;

    private readonly List<string> _told = [];
    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private long _now = 50_000 * Ms;
    private uint _seq = 100;

    public LostStrokeTests()
    {
        _follower = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000))
        {
            Watch = new StrokeWatch((loss, part) => _told.Add($"{loss} {part}"), count => _told.Add($"fine {count}")),
        };
        _follower.SetSurface(1, 100, 100);
    }

    public void Dispose() => _pen.Dispose();

    [Fact]
    public void Fine_strokes_are_only_counted_at_the_end_of_the_session()
    {
        Stroke(1);
        Stroke(2);
        Frame(3, PenPhase.Down, PenPhase.Move, PenPhase.Up);
        Assert.Empty(_told);

        _follower.End();
        _follower.End();

        Assert.Equal(["fine 3"], _told);
    }

    [Fact]
    public void A_stroke_on_an_older_view_is_lost()
    {
        var old = View;
        _follower.ShowView(new Message.WantedView(1, 0, 0, 0, 0.5f), _now);
        Assert.NotEqual(old, View);

        Send(1, old, PenPhase.Down);
        Send(1, old, PenPhase.Move);
        Assert.Empty(_told);
        Send(1, old, PenPhase.Up);
        // The end comes three times.
        Send(1, old, PenPhase.Up);
        Send(1, old, PenPhase.Leave);

        Assert.Equal(["OlderView All"], _told);
    }

    [Fact]
    public void A_stroke_that_is_drawn_later_on_misses_only_its_start()
    {
        Send(1, 99, PenPhase.Down);
        Frame(1, PenPhase.Move);
        Frame(1, PenPhase.Up);

        Assert.Equal(["OlderView Start"], _told);
    }

    [Fact]
    public void A_stroke_before_the_surface_is_known_is_lost()
    {
        _follower.End();

        Stroke(1);

        Assert.Equal(["NoSurface All"], _told);
    }

    [Fact]
    public void A_stroke_that_comes_too_fast_is_lost()
    {
        // The burst holds 250 samples.
        for (var i = 0; i < 25; i++)
            Frame(1, [.. Enumerable.Repeat(PenPhase.Hover, 10)]);

        Stroke(2);

        Assert.Equal(["TooFast All"], _told);
    }

    [Fact]
    public void Only_the_first_reason_counts()
    {
        Send(1, 99, PenPhase.Down);
        _follower.Interrupt();
        Frame(1, PenPhase.Move);
        _pen.Refuses = true;
        Frame(1, PenPhase.Down);
        Frame(1, PenPhase.Up);

        Assert.Equal(["OlderView All"], _told);
    }

    [Fact]
    public void A_stroke_that_an_interruption_kept_from_drawing_is_lost()
    {
        _follower.Interrupt();
        Frame(1, PenPhase.Move);
        Frame(1, PenPhase.Up);

        Stroke(2);

        Assert.Equal(["AfterInterruption All"], _told);
    }

    [Fact]
    public void A_stroke_whose_start_never_came_is_lost()
    {
        Frame(1, PenPhase.Move);
        Frame(1, PenPhase.Up);
        // Only the end of this one arrived.
        Frame(2, PenPhase.Up);
        Frame(2, PenPhase.Up);

        Assert.Equal(["StartNotReceived Start", "StartNotReceived All"], _told);
    }

    [Fact]
    public void A_stroke_that_Windows_refused_is_lost()
    {
        _pen.Refuses = true;
        Stroke(1);
        Frame(2, PenPhase.Down);
        _pen.Refuses = false;
        Frame(2, PenPhase.Move);
        Frame(2, PenPhase.Up);

        Assert.Equal(["WindowsRefused All", "WindowsRefused Start"], _told);
    }

    [Fact]
    public void A_stroke_that_was_cut_after_its_start_is_not_lost()
    {
        Frame(1, PenPhase.Down);
        _follower.Interrupt();
        Frame(1, PenPhase.Move);
        Send(1, 99, PenPhase.Move);
        Frame(1, PenPhase.Up);

        Assert.Empty(_told);
    }

    [Fact]
    public void A_stroke_too_light_to_draw_is_neither_lost_nor_counted()
    {
        BeginWithOwnFeel();
        Frame(1, 0f, PenPhase.Down, PenPhase.Move);
        Frame(1, PenPhase.Up);
        _follower.End();

        Assert.Equal(["fine 0"], _told);
    }

    [Fact]
    public void A_stroke_that_begins_lightly_and_is_refused_later_is_lost()
    {
        BeginWithOwnFeel();
        Frame(1, 0f, PenPhase.Down);
        _pen.Refuses = true;
        Frame(1, PenPhase.Move);
        Frame(1, PenPhase.Up);
        _pen.Refuses = false;
        Frame(2, 0f, PenPhase.Down);
        Frame(2, PenPhase.Move);
        Frame(2, PenPhase.Up);
        _follower.End();

        Assert.Equal(["WindowsRefused All", "fine 1"], _told);
    }

    [Fact]
    public void The_watchdogs_raise_is_no_loss()
    {
        Frame(1, PenPhase.Down);
        Pass(2_000);
        Frame(1, PenPhase.Move);
        Frame(1, PenPhase.Up);
        _follower.End();

        Assert.Equal(["fine 1"], _told);
    }

    [Fact]
    public void A_late_or_repeated_frame_of_a_finished_stroke_is_no_loss()
    {
        Stroke(1);
        Stroke(2);
        // As the server tells of frames that took too long.
        _follower.Watch!.Miss(Make(100, 1, View, 0.5f, PenPhase.Down), StrokeLoss.TooOld, _now);
        _follower.Watch.Miss(Make(102, 1, View, 0.5f, PenPhase.Up), StrokeLoss.TooOld, _now);
        Send(2, 99, PenPhase.Move);
        Send(2, 99, PenPhase.Up);
        Frame(2, PenPhase.Up);

        Assert.Empty(_told);
    }

    [Fact]
    public void A_start_that_was_overtaken_is_not_told_twice()
    {
        _seq = 111;
        Send(1, 99, PenPhase.Move);
        _seq = 110;
        // Taken all the same, because nothing newer was applied.
        Frame(1, PenPhase.Down);
        _seq = 112;
        Frame(1, PenPhase.Up);

        Assert.Equal(["OlderView Start"], _told);
    }

    [Fact]
    public void A_lost_stroke_without_an_end_is_told_once_after_a_second_of_silence()
    {
        Send(1, 99, PenPhase.Down);
        Pass(990);
        Assert.Empty(_told);

        Pass(20);
        Send(1, 99, PenPhase.Move);
        Pass(2_000);

        Assert.Equal(["OlderView All"], _told);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_lost_stroke_without_an_end_is_told_when_something_follows_it(bool isEnd)
    {
        Send(1, 99, PenPhase.Down);

        if (isEnd)
            _follower.End();
        else
            Frame(2, PenPhase.Down);

        Assert.Equal(isEnd ? ["OlderView All", "fine 0"] : ["OlderView All"], _told);
    }

    [Fact]
    public void A_new_session_may_use_the_numbers_of_the_one_before()
    {
        Stroke(1);
        _follower.End();
        _seq = 1;
        _follower.SetSurface(1, 100, 100);

        Send(1, 99, PenPhase.Down);
        Send(1, 99, PenPhase.Up);

        Assert.Equal(["fine 1", "OlderView All"], _told);
    }

    [Fact]
    public void A_session_without_a_fine_stroke_tells_a_count_of_zero()
    {
        Send(1, 99, PenPhase.Down, PenPhase.Up);

        _follower.End();
        _follower.End();

        Assert.Equal(["OlderView All", "fine 0"], _told);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_watch_that_throws_never_keeps_the_pen_down(bool atTheEnd)
    {
        _follower.Watch = new StrokeWatch(
            (_, _) => throw new InvalidOperationException("The watch broke"),
            _ => throw new InvalidOperationException("The watch broke"));
        // Lost and still on the glass: its start was missed, its rest is drawn.
        Send(1, 99, PenPhase.Down);
        Frame(1, PenPhase.Move);
        Assert.Equal(PenContact.Contact, _pen.Last.Contact);

        // One late tick, so that the watchdog and the watch both find the silence in it.
        _now += 2_000 * Ms;
        Assert.Throws<InvalidOperationException>(() =>
        {
            if (atTheEnd)
                _follower.End();
            else
                _follower.Tick(_now);
        });

        Assert.Equal(PenContact.OutOfRange, _pen.Last.Contact);
        if (!atTheEnd)
            return;
        Assert.Null(_follower.View);
        // The watch has forgotten the session too, so it has nothing left to tell.
        _follower.End();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_lift_that_throws_is_recorded_all_the_same_and_tried_again(bool atTheEnd)
    {
        Send(1, 99, PenPhase.Down);
        Frame(1, PenPhase.Move);
        _pen.Fails = true;

        _now += 2_000 * Ms;
        Assert.Throws<InvalidOperationException>(() =>
        {
            if (atTheEnd)
                _follower.End();
            else
                _follower.Tick(_now);
        });

        Assert.Equal("OlderView Start", _told[0]);
        _pen.Fails = false;
        _follower.Tick(_now);
        Assert.Equal(PenContact.OutOfRange, _pen.Last.Contact);
    }

    [Fact]
    public void Hovering_is_no_stroke()
    {
        Send(1, 99, PenPhase.Hover);
        Send(1, 99, PenPhase.Leave);
        Frame(1, PenPhase.Hover);
        Frame(1, PenPhase.Leave);
        _follower.End();

        Assert.Empty(_told);
    }

    [Fact]
    public void Watching_a_fine_stroke_allocates_nothing()
    {
        var watch = _follower.Watch!;
        var seq = 1_000u;
        ushort stroke = 0;

        Allocations.AssertNone(_ =>
        {
            Message.PenFrame[] frames = [.. Enumerable.Range(0, 300).Select(
                i => Make(seq++, (ushort)(stroke + (i / 3)), View, 0.5f, PenPhase.Down))];
            stroke += 100;
            return () =>
            {
                for (var i = 0; i < frames.Length; i++)
                {
                    var phase = (i % 3) switch { 0 => PenPhase.Down, 1 => PenPhase.Move, _ => PenPhase.Up };
                    watch.Follow(frames[i], phase, draws: true, StrokeLoss.None, _now);
                    watch.Tick(_now);
                }
            };
        });

        watch.End();
        Assert.Matches("^fine [2-6]00$", Assert.Single(_told));
    }

    // A session whose client says "too light to draw" with a pressure of 0.
    private void BeginWithOwnFeel()
    {
        _follower.End();
        _told.Clear();
        _follower.SetSurface(1, 100, 100, hasOwnFeel: true);
    }

    private byte View => _follower.View?.Number ?? 0;

    private void Stroke(ushort stroke)
    {
        Frame(stroke, PenPhase.Down);
        Frame(stroke, PenPhase.Move);
        Frame(stroke, PenPhase.Up);
    }

    private void Frame(ushort stroke, params PenPhase[] phases) => Frame(stroke, 0.5f, phases);

    private void Frame(ushort stroke, float pressure01, params PenPhase[] phases) =>
        _follower.Apply(Make(_seq++, stroke, View, pressure01, phases), _now);

    private void Send(ushort stroke, byte view, params PenPhase[] phases) =>
        _follower.Apply(Make(_seq++, stroke, view, 0.5f, phases), _now);

    private static Message.PenFrame Make(uint seq, ushort stroke, byte view, float pressure01, params PenPhase[] phases) =>
        new(
            seq, stroke, 0,
            phases.Select(phase => new PenSample(
                0, 0.5f, 0.5f, pressure01, float.NaN, float.NaN, float.NaN, phase, SampleTraits.None, 0)).ToArray(),
            ReadOnlyMemory<PenSample>.Empty, view);

    private void Pass(long ms)
    {
        for (var end = _now + (ms * Ms); _now < end;)
        {
            _now += 10 * Ms;
            _follower.Tick(_now);
        }
    }
}
#endif
