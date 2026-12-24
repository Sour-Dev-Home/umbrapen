using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.App.Tests;

/// <summary>When the outline looks, and that nothing goes on after its end. Without a window.</summary>
public sealed class OutlineLoopTests
{
    private static readonly PenRegion Monitor = new(0, 0, 1000, 800);

    private readonly Clock _clock = new();
    private readonly OutlineLoop _loop;
    private PenView _view = new(1, Monitor, Monitor, ViewFingers.Two);
    private int _turns;
    private bool _asksFrames;
    private Action _onTurn = () => { };

    public OutlineLoopTests() => _loop = new OutlineLoop(
        new OutlineRule(200_000), () => _view, _clock, () => true,
        (_, _) =>
        {
            _turns++;
            _onTurn();
        },
        asks => _asksFrames = asks);

    [Fact]
    public void Frames_are_asked_for_only_while_it_moves()
    {
        _loop.Tick();
        MoveTo(100);
        Assert.False(_asksFrames);
        MoveTo(300);
        Assert.True(_asksFrames);

        _clock.NowMicros += 900_000;
        _loop.Frame(TimeSpan.FromMilliseconds(1));
        Assert.False(_asksFrames);
    }

    [Fact]
    public void One_frame_is_one_look_and_the_timer_looks_only_without_frames()
    {
        Move();
        _turns = 0;

        _loop.Frame(TimeSpan.FromMilliseconds(1));
        _loop.Frame(TimeSpan.FromMilliseconds(1));
        _loop.Tick();
        Assert.Equal(1, _turns);
        _loop.Tick();
        Assert.Equal(2, _turns);
    }

    [Fact]
    public void A_frame_inside_a_turn_begins_no_second_look()
    {
        Move();
        _turns = 0;
        _onTurn = () => _loop.Frame(TimeSpan.FromMilliseconds(2));

        _loop.Frame(TimeSpan.FromMilliseconds(1));

        Assert.Equal(1, _turns);
    }

    [Fact]
    public void After_the_stop_it_asks_for_no_frame_and_never_looks()
    {
        Move();
        _turns = 0;

        _loop.Stop();

        Assert.False(_asksFrames);
        _loop.Frame(TimeSpan.FromMilliseconds(1));
        _loop.Tick();
        _loop.Tick();
        Assert.Equal(0, _turns);
    }

    [Fact]
    public void A_look_that_throws_asks_for_no_more_frames()
    {
        Move();
        _onTurn = () => throw new InvalidOperationException("No window.");

        Assert.Throws<InvalidOperationException>(() => _loop.Frame(TimeSpan.FromMilliseconds(1)));

        Assert.False(_asksFrames);
    }

    // The outline is on its way.
    private void Move()
    {
        _loop.Tick();
        MoveTo(100);
        MoveTo(300);
        Assert.True(_asksFrames);
    }

    private void MoveTo(int left)
    {
        _view = _view with { Shown = new PenRegion(left, 80, 500, 400) };
        _clock.NowMicros += 33_000;
        _loop.Tick();
    }

    private sealed class Clock : IClock
    {
        public long NowMicros { get; set; }
    }
}
