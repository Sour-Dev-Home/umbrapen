using Umbrapen.Core.Pen;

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
    [InlineData(false)]
    [InlineData(true)]
    public void When_the_first_contact_is_refused_the_device_is_replaced(bool hoversFirst)
    {
        if (hoversFirst)
            _sink.Apply(Contact with { Contact = PenContact.Hover });
        _refusals = 1;

        _sink.Apply(Contact);
        _sink.Apply(Contact);

        Assert.Equal(2, _devices.Count);
        Assert.True(_devices[0].Disposed);
        Assert.True(Assert.Single(_devices[1].Accepted).Flags.HasFlag(PointerFlags.Down));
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

        Assert.Equal(2, Assert.Single(_devices).Accepted.Count);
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

    [Fact]
    public void The_tip_touches_without_hovering_first()
    {
        _sink.Apply(Contact);

        Assert.Equal(Touching | PointerFlags.Down, Assert.Single(Assert.Single(_devices).Accepted).Flags);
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

    private FakeDevice Open()
    {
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
