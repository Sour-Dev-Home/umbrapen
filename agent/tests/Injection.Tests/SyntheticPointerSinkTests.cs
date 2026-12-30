using System.ComponentModel;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Injection.Tests;

public sealed class SyntheticPointerSinkTests : IDisposable
{
    private const int InvalidParameter = 87; // ERROR_INVALID_PARAMETER

    private static readonly PenState Contact = new(50, 60, 512, 0, 0, PenContact.Contact, PenButtons.None);

    private static readonly PenState Eraser = Contact with { Buttons = PenButtons.Eraser };

    private const PointerFlags Touching = PointerFlags.InRange | PointerFlags.InContact;

    private readonly List<FakeDevice> _devices = [];
    private readonly SyntheticPointerSink _sink;

    // How many of the coming inputs are refused, and how many are taken before that.
    private int _refusals;
    private int _acceptances;
    private bool _failsToOpen;

    public SyntheticPointerSinkTests() => _sink = new SyntheticPointerSink(new PenRegion(0, 0, 100, 100), Open);

    public void Dispose() => _sink.Dispose();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_refused_state_is_reported_to_the_caller(int refusals)
    {
        Assert.True(_sink.Apply(Contact));
        _refusals = refusals;

        Assert.False(_sink.Apply(Contact with { X = 90 }));
        Assert.True(_sink.Lift());
    }

    [Fact]
    public void A_refused_lift_is_reported_to_the_caller()
    {
        _sink.Apply(Contact);
        _refusals = 2;

        Assert.False(_sink.Lift());
    }

    [Fact]
    public void After_a_refused_move_the_pen_rises_where_it_was_last_accepted()
    {
        _sink.Apply(Contact);
        _refusals = 1;

        _sink.Apply(Contact with { X = 90 });

        var up = Assert.Single(_devices).Accepted[^1];
        Assert.Equal((PointerFlags.Up, 50, 0u), (up.Flags, up.X, up.Pressure));
        Assert.Equal((1, InvalidParameter), (_sink.Failures, _sink.LastError));
    }

    [Fact]
    public void When_the_pen_cannot_be_raised_its_device_is_removed()
    {
        _sink.Apply(Contact);
        _refusals = 2;

        _sink.Apply(Contact with { X = 90 });

        Assert.True(Assert.Single(_devices).Disposed);
    }

    [Theory]
    [InlineData(false, 0)] // Its own hover is refused.
    [InlineData(false, 1)] // The hover is taken, the contact refused.
    [InlineData(true, 0)]
    public void When_the_first_contact_is_refused_the_device_is_replaced(bool hoversFirst, int acceptedFirst)
    {
        if (hoversFirst)
            _sink.Apply(Contact with { Contact = PenContact.Hover });
        (_acceptances, _refusals) = (acceptedFirst, 1);

        _sink.Apply(Contact);
        _sink.Apply(Contact);

        Assert.Equal(2, _devices.Count);
        Assert.True(_devices[0].Disposed);
        // The new one is unknown to programs too.
        Assert.Equal(
            [PointerFlags.InRange | PointerFlags.Update, Touching | PointerFlags.Down],
            _devices[1].Accepted.Select(f => f.Flags));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void After_a_refusal_the_next_contact_starts_a_new_stroke(int refusals)
    {
        _sink.Apply(Contact);
        _refusals = refusals;
        _sink.Apply(Contact);

        _sink.Apply(Contact);

        Assert.True(_devices[^1].Accepted[^1].Flags.HasFlag(PointerFlags.Down));
    }

    [Fact]
    public void A_refused_lift_is_never_forgotten()
    {
        _sink.Apply(Contact);
        _refusals = 1;

        _sink.Lift();

        Assert.Equal(PointerFlags.Up, Assert.Single(_devices).Accepted[^1].Flags);
    }

    [Fact]
    public void Lifting_twice_raises_the_pen_once()
    {
        _sink.Apply(Contact);

        _sink.Lift();
        _sink.Lift();

        // The hover before the first touch, the touch and one lift.
        var accepted = Assert.Single(_devices).Accepted;
        Assert.Equal(3, accepted.Count);
        Assert.Equal(PointerFlags.Up, accepted[^1].Flags);
    }

    [Fact]
    public void Disposing_raises_the_pen_before_removing_it()
    {
        _sink.Apply(Contact);

        _sink.Dispose();
        _sink.Dispose();
        _sink.Lift();

        var device = Assert.Single(_devices);
        Assert.Equal(PointerFlags.Up, device.Accepted[^1].Flags);
        Assert.True(device.Disposed);
        Assert.Throws<ObjectDisposedException>(() => _sink.Apply(Contact));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_eraser_hovers_inverted_before_it_touches(bool isInRange)
    {
        // Also after a stroke of its own, whose end leaves the pen in range.
        if (isInRange)
        {
            _sink.Apply(Eraser);
            _sink.Apply(Eraser with { Contact = PenContact.Hover });
        }

        var device = Assert.Single(_devices);
        device.Accepted.Clear();

        Assert.True(_sink.Apply(Eraser));
        Assert.True(_sink.Apply(Eraser with { X = 70 }));

        Assert.Equal(
            [
                new PenFrame(PointerFlags.InRange | PointerFlags.Update, 50, 60, 0, 0, 0, PenFlags.Inverted),
                new PenFrame(Touching | PointerFlags.Down, 50, 60, 512, 0, 0, PenFlags.Eraser),
                new PenFrame(Touching | PointerFlags.Update, 70, 60, 512, 0, 0, PenFlags.Eraser),
            ],
            device.Accepted);
    }

    [Theory]
    [InlineData(PenButtons.Eraser, PenButtons.None)]
    [InlineData(PenButtons.None, PenButtons.Eraser)]
    public void The_other_tool_is_a_new_pen_that_hovers_before_it_touches(PenButtons first, PenButtons second)
    {
        _sink.Apply(Contact with { Buttons = first });
        _sink.Lift();

        Assert.True(_sink.Apply(Contact with { Buttons = second }));

        Assert.Equal(2, _devices.Count);
        Assert.True(_devices[0].Disposed);
        Assert.False(_devices[1].Disposed);
        Assert.Equal(
            [PointerFlags.InRange | PointerFlags.Update, Touching | PointerFlags.Down],
            _devices[1].Accepted.Select(f => f.Flags));
        Assert.All(_devices[1].Accepted, f => Assert.Equal(second == PenButtons.Eraser, f.PenFlags != PenFlags.None));
    }

    [Theory]
    [InlineData(PenButtons.Eraser)]
    [InlineData(PenButtons.None)]
    public void The_same_tool_stays_the_same_pen(PenButtons tool)
    {
        for (var i = 0; i < 3; i++)
        {
            _sink.Apply(Contact with { Buttons = tool });
            _sink.Lift();
        }

        Assert.False(Assert.Single(_devices).Disposed);
    }

    [Fact]
    public void A_tool_that_changes_while_touching_ends_the_contact_first()
    {
        _sink.Apply(Eraser);

        _sink.Apply(Contact);

        Assert.Equal(PointerFlags.Up, _devices[0].Accepted[^1].Flags);
        Assert.True(_devices[0].Disposed);
        Assert.Equal(Touching | PointerFlags.Down, _devices[1].Accepted[^1].Flags);
        Assert.True(_sink.Lift());
        Assert.Equal(PointerFlags.Up, _devices[1].Accepted[^1].Flags);
    }

    [Fact]
    public void A_refused_lift_before_the_other_tool_still_removes_the_old_pen()
    {
        _sink.Apply(Eraser);
        _refusals = 1;

        Assert.True(_sink.Apply(Contact));

        Assert.True(_devices[0].Disposed);
        Assert.Equal(Touching | PointerFlags.Down, _devices[1].Accepted[^1].Flags);
    }

    [Fact]
    public void When_the_other_tool_may_not_hover_it_never_touches_and_the_next_try_draws()
    {
        _sink.Apply(Eraser);
        _sink.Lift();
        _refusals = 1;

        Assert.False(_sink.Apply(Contact));

        Assert.Empty(_devices[1].Accepted);
        Assert.True(_devices[1].Disposed);
        Assert.True(_sink.Apply(Contact));
        Assert.Equal(PenFlags.None, _devices[2].Accepted[^1].PenFlags);
    }

    [Fact]
    public void When_Windows_gives_no_new_pen_the_old_one_is_gone_and_the_next_try_draws()
    {
        _sink.Apply(Eraser);
        _failsToOpen = true;

        Assert.Throws<Win32Exception>(() => _sink.Apply(Contact));

        Assert.True(Assert.Single(_devices).Disposed);
        _failsToOpen = false;
        Assert.True(_sink.Apply(Contact));
        Assert.Equal(
            [PointerFlags.InRange | PointerFlags.Update, Touching | PointerFlags.Down],
            _devices[1].Accepted.Select(f => f.Flags));
        Assert.All(_devices[1].Accepted, f => Assert.Equal(PenFlags.None, f.PenFlags));
    }

    [Theory]
    [InlineData(PenContact.OutOfRange)]
    [InlineData(PenContact.Hover)] // How a stroke of the iPad ends: in range, where it was.
    public void Every_stroke_hovers_where_it_begins_before_it_touches(PenContact between)
    {
        _sink.Apply(Contact);
        _sink.Apply(Contact with { Contact = between });
        var device = Assert.Single(_devices);
        device.Accepted.Clear();

        Assert.True(_sink.Apply(Contact with { X = 70 }));
        Assert.True(_sink.Apply(Contact with { X = 80 }));

        Assert.Equal(
            [
                (PointerFlags.InRange | PointerFlags.Update, 70),
                (Touching | PointerFlags.Down, 70),
                (Touching | PointerFlags.Update, 80),
            ],
            device.Accepted.Select(f => (f.Flags, f.X)));
    }

    [Fact]
    public void When_a_later_stroke_may_not_hover_it_never_touches_and_the_next_try_draws()
    {
        _sink.Apply(Contact);
        _sink.Lift();
        var first = Assert.Single(_devices);
        first.Accepted.Clear();
        _refusals = 1;

        Assert.False(_sink.Apply(Contact));

        Assert.Empty(first.Accepted);
        Assert.True(first.Disposed);
        Assert.True(_sink.Apply(Contact));
        Assert.Equal(Touching | PointerFlags.Down, _devices[1].Accepted[^1].Flags);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void An_eraser_that_Windows_refuses_never_touches_and_its_device_is_replaced(int acceptedFirst)
    {
        _acceptances = acceptedFirst;
        _refusals = 1;

        Assert.False(_sink.Apply(Eraser));

        var device = Assert.Single(_devices);
        Assert.True(device.Disposed);
        Assert.Equal(1, _sink.Failures);
        Assert.DoesNotContain(device.Accepted, f => f.Flags.HasFlag(PointerFlags.InContact));
        Assert.True(_sink.Apply(Eraser));
        Assert.Equal(2, _devices[1].Accepted.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_touch_that_waits_reaches_Windows_as_hover_then_hover_and_touch(bool isEraser)
    {
        var traits = isEraser ? SampleTraits.Eraser : SampleTraits.None;
        var clock = new HandClock();
        var follower = new StrokeFollower(_sink, new PenRegion(0, 0, 100, 100), clock);
        follower.SetSurface(1, 100, 100);
        uint seq = 1;
        void Send(ushort stroke, PenPhase phase, float x)
        {
            var sample = new PenSample(0, x, 0.5f, 0.5f, 1, 1, float.NaN, phase, traits, 0);
            follower.Apply(
                new Message.PenFrame(
                    seq++, stroke, 0, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, follower.View!.Number),
                clock.NowMicros);
        }

        Send(1, PenPhase.Down, 0.1f);
        Send(1, PenPhase.Up, 0.1f);
        clock.NowMicros += 400_000;
        follower.Tick(clock.NowMicros);
        var taken = _devices[^1].Accepted;
        var before = taken.Count;

        Send(2, PenPhase.Down, 0.8f);
        Assert.Single(taken.Skip(before));
        clock.NowMicros += 16_000;
        follower.Tick(clock.NowMicros);

        Assert.Equal(
            [PointerFlags.InRange, PointerFlags.InRange, Touching | PointerFlags.Down],
            taken.Skip(before).Select(f => f.Flags & (Touching | PointerFlags.Down)));
        Assert.All(taken.Skip(before), f => Assert.Equal(80, f.X));
        PenFlags[] tools = isEraser
            ? [PenFlags.Inverted, PenFlags.Inverted, PenFlags.Eraser]
            : [PenFlags.None, PenFlags.None, PenFlags.None];
        Assert.Equal(tools, taken.Skip(before).Select(f => f.PenFlags));
    }

    [Fact]
    public void Another_monitor_gets_a_new_device_and_the_limit_moves_with_it()
    {
        _sink.Apply(Contact);
        _sink.Lift();

        _sink.Follow(new PenRegion(200, 100, 300, 50));

        // The new one opens only when the pen is used.
        Assert.True(Assert.Single(_devices).Disposed);
        Assert.True(_sink.Apply(Contact with { X = 9_000, Y = 9_000 }));
        Assert.Equal(2, _devices.Count);
        Assert.Equal((499, 149), (_devices[1].Accepted[^1].X, _devices[1].Accepted[^1].Y));
        Assert.True(_sink.Apply(Contact with { X = 0, Y = 0 }));
        Assert.Equal((200, 100), (_devices[1].Accepted[^1].X, _devices[1].Accepted[^1].Y));
    }

    [Fact]
    public void A_sink_that_is_gone_follows_nothing_and_opens_nothing()
    {
        _sink.Dispose();

        _sink.Follow(new PenRegion(200, 100, 300, 50));

        Assert.True(_sink.Lift());
        Assert.Single(_devices);
    }

    private sealed class HandClock : IClock
    {
        public long NowMicros { get; set; } = 1_000_000;
    }

    private FakeDevice Open()
    {
        if (_failsToOpen)
            throw new Win32Exception(InvalidParameter);
        var device = new FakeDevice(this);
        _devices.Add(device);
        return device;
    }

    private sealed class FakeDevice(SyntheticPointerSinkTests test) : IPenDevice
    {
        public List<PenFrame> Accepted { get; } = [];

        public bool Disposed { get; private set; }

        public int Inject(in PenFrame frame)
        {
            Assert.False(Disposed);
            if (test._acceptances > 0)
            {
                test._acceptances--;
            }
            else if (test._refusals > 0)
            {
                test._refusals--;
                return InvalidParameter;
            }

            Accepted.Add(frame);
            return 0;
        }

        public void Dispose() => Disposed = true;
    }
}
