using Umbrapen.Core.Pen;
using Umbrapen.PenTest;

namespace Umbrapen.Injection.Tests;

/// <summary><c>PenTest panel</c> stops in time and never leaves the pen down, over the agent's own sink.</summary>
public sealed class PanelRunTests : IPanelScreen, IDisposable
{
    private static readonly PenState Down = new(50, 60, 512, 0, 0, PenContact.Contact, PenButtons.None);

    private readonly List<PenFrame> _taken = [];
    private readonly SyntheticPointerSink _sink;
    private readonly CancellationTokenSource _stop = new();
    private Action<int> _afterFrame = _ => { };
    private bool _refuses;

    public PanelRunTests() => _sink = new SyntheticPointerSink(new PenRegion(0, 0, 500, 500), () => new FakeDevice(this));

    public bool InFront { get; private set; } = true;

    public (int X, int Y) Cursor { get; private set; } = (400, 400);

    private int _coveredFromX = int.MaxValue;

    public bool WouldBeHit(int x, int y) => x < _coveredFromX;

    void IPanelScreen.Pause(int milliseconds)
    {
    }

    public void Dispose()
    {
        _sink.Dispose();
        _stop.Dispose();
    }

    [Fact]
    public void A_full_run_draws_every_step_and_leaves_the_pen_away()
    {
        // As Windows does it: the mouse pointer goes where the pen is.
        _afterFrame = _ => Cursor = (_taken[^1].X, _taken[^1].Y);

        Assert.Null(Play());

        Assert.Equal(2, _taken.Count(f => f.Flags.HasFlag(PointerFlags.Down)));
        AssertAway();
    }

    [Fact]
    public void Nothing_is_marked_before_Enter()
    {
        List<string> order = [];
        using var input = new Keyboard(() =>
        {
            order.Add("Enter");
            return "";
        });
        using var output = new StringWriter();

        var problem = PanelStart.AfterEnter(
            input,
            output,
            () =>
            {
                order.Add("mark");
                return null;
            },
            _stop.Token);

        Assert.Null(problem);
        Assert.Equal(["Enter", "mark"], order);
        Assert.Contains("press Enter here", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void It_ends_without_marking_at_the_end_of_input_or_Ctrl_C(bool stopped)
    {
        using var input = new Keyboard(() => stopped ? "" : null);
        using var output = new StringWriter();
        if (stopped)
            _stop.Cancel();
        var marked = false;

        var problem = PanelStart.AfterEnter(
            input,
            output,
            () =>
            {
                marked = true;
                return null;
            },
            _stop.Token);

        Assert.NotNull(problem);
        Assert.False(marked);
    }

    [Fact]
    public void A_pointer_that_stays_behind_is_no_moved_mouse() => Assert.Null(Play());

    [Fact]
    public void A_pointer_that_goes_back_to_where_the_mouse_was_is_no_moved_mouse()
    {
        var mouse = Cursor;
        _afterFrame = _ => Cursor = _taken[^1].Flags.HasFlag(PointerFlags.InRange)
            ? (_taken[^1].X, _taken[^1].Y)
            : mouse;

        Assert.Null(Play());
    }

    [Fact]
    public void It_stops_when_the_window_is_no_longer_in_front() =>
        AssertStops(() => InFront = false, "in front");

    [Fact]
    public void It_stops_when_the_mouse_is_moved() => AssertStops(() => Cursor = (300, 20), "mouse");

    [Fact]
    public void It_stops_at_ctrl_c() => AssertStops(_stop.Cancel, "Stopped");

    [Fact]
    public void It_stops_when_Windows_refuses() => AssertStops(() => _refuses = true, "refused");

    [Fact]
    public void It_never_puts_the_pen_where_another_window_would_be_hit()
    {
        _coveredFromX = 70;

        Assert.Contains("covered", Play(), StringComparison.Ordinal);

        Assert.NotEmpty(_taken);
        Assert.All(_taken, f => Assert.True(f.X < 70));
        AssertAway();
    }

    [Fact]
    public void The_pen_is_lifted_after_an_error_too()
    {
        _afterFrame = count =>
        {
            if (count == 3)
                throw new InvalidOperationException("made up");
        };

        Assert.Throws<InvalidOperationException>(() => Play());

        AssertAway();
    }

    // Two strokes: one down at x = 50 to 90, and one more.
    private string? Play()
    {
        PanelStep[] stroke =
        [
            new(8, Down),
            new(8, Down with { X = 60 }),
            new(8, Down with { X = 70 }),
            new(8, Down with { X = 90 }),
            new(8, default),
        ];
        var round = new PanelRound(1, 60, PanelWay.AtOnce, 1, stroke, stroke, []);
        return PanelRun.Play([round], _sink, this, _stop.Token);
    }

    private void AssertStops(Action what, string said)
    {
        var at = 0;
        _afterFrame = count =>
        {
            if (count == 3)
            {
                at = count;
                what();
            }
        };

        var problem = Play();

        Assert.Contains(said, problem, StringComparison.Ordinal);
        // At most the lift and the leaving come after it.
        Assert.InRange(_taken.Count, 1, at + 2);
        AssertAway();
    }

    private void AssertAway()
    {
        var last = _taken[^1].Flags;
        Assert.False(last.HasFlag(PointerFlags.InContact) || last.HasFlag(PointerFlags.InRange), $"{last}");
    }

    private sealed class Keyboard(Func<string?> line) : TextReader
    {
        public override string? ReadLine() => line();
    }

    private sealed class FakeDevice(PanelRunTests test) : IPenDevice
    {
        public int Inject(in PenFrame frame)
        {
            if (test._refuses)
            {
                test._refuses = false;
                return 87;
            }

            test._taken.Add(frame);
            test._afterFrame(test._taken.Count);
            return 0;
        }

        public void Dispose()
        {
        }
    }
}
