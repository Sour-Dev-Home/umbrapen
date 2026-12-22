using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.Injection.Tests;

public class PenSequenceTests
{
    private const PointerFlags Hovers = PointerFlags.InRange | PointerFlags.Update;
    private const PointerFlags Touches = PointerFlags.InRange | PointerFlags.InContact | PointerFlags.Down;
    private const PointerFlags Draws = PointerFlags.InRange | PointerFlags.InContact | PointerFlags.Update;
    private const PointerFlags RisesToHover = PointerFlags.InRange | PointerFlags.Up;

    private static readonly PenState Hover = new(50, 60, 0, 0, 0, PenContact.Hover, PenButtons.None);
    private static readonly PenState Contact = Hover with { Contact = PenContact.Contact, Pressure = 512 };

    private readonly PenSequence _sequence = new(new PenRegion(10, 20, 100, 200));

    [Fact]
    public void A_stroke_follows_the_documented_order()
    {
        Assert.Equal(
            [Hovers, Hovers, Touches, Draws, RisesToHover, Hovers, PointerFlags.Update],
            Flags(Hover, Hover, Contact, Contact, Hover, Hover, default));
    }

    [Fact]
    public void A_pen_can_touch_without_hovering_first_and_leave_from_contact() =>
        Assert.Equal([Touches, PointerFlags.Up, Touches], Flags(Contact, default, Contact));

    [Fact]
    public void Leaving_twice_sends_nothing_more()
    {
        Next(Contact);
        Next(default);

        Assert.False(_sequence.TryNext(default, out _));
    }

    [Fact]
    public void A_pen_that_was_never_there_sends_nothing() => Assert.False(_sequence.TryNext(default, out _));

    [Theory]
    [InlineData(PenContact.Hover)]
    [InlineData(PenContact.OutOfRange)]
    public void The_pen_rises_where_it_last_was(PenContact after)
    {
        Next(Contact with { X = 70, Y = 80 });

        var up = Next(Hover with { X = 90, Y = 100, Contact = after });

        Assert.Equal((70, 80), (up.X, up.Y));
    }

    [Fact]
    public void Only_a_touching_pen_has_pressure()
    {
        Assert.Equal(0u, Next(Hover with { Pressure = 900 }).Pressure);
        Assert.Equal(900u, Next(Contact with { Pressure = 900 }).Pressure);
        Assert.Equal(0u, Next(Hover with { Pressure = 900 }).Pressure);
    }

    [Theory]
    [InlineData(int.MinValue, int.MinValue, 10, 20)]
    [InlineData(10, 20, 10, 20)]
    [InlineData(109, 219, 109, 219)]
    [InlineData(110, 220, 109, 219)]
    [InlineData(int.MaxValue, int.MaxValue, 109, 219)]
    public void The_pen_never_leaves_its_region(int x, int y, int expectedX, int expectedY)
    {
        var frame = Next(Contact with { X = x, Y = y });

        Assert.Equal((expectedX, expectedY), (frame.X, frame.Y));
    }

    [Fact]
    public void Pressure_and_tilt_are_limited_to_what_Windows_accepts()
    {
        var frame = Next(Contact with { Pressure = 5000, TiltXDeg = -200, TiltYDeg = 200 });

        Assert.Equal((1024u, -90, 90), (frame.Pressure, frame.TiltXDeg, frame.TiltYDeg));
    }

    [Fact]
    public void The_eraser_is_an_inverted_pen_until_it_touches()
    {
        var eraser = PenButtons.Eraser;

        Assert.Equal(PenFlags.Inverted, Next(Hover with { Buttons = eraser }).PenFlags);
        Assert.Equal(PenFlags.Eraser, Next(Contact with { Buttons = eraser }).PenFlags);
        Assert.Equal(
            PenFlags.Eraser | PenFlags.Barrel, Next(Contact with { Buttons = eraser | PenButtons.Barrel }).PenFlags);
    }

    [Fact]
    public void After_a_reset_the_next_contact_is_a_new_one()
    {
        Next(Contact);

        _sequence.Reset();

        Assert.False(_sequence.TryNext(default, out _));
        Assert.Equal(Touches, Next(Contact).Flags);
    }

    [Fact]
    public void Structures_have_the_sizes_of_64_bit_Windows()
    {
        // Added up from winuser.h; POINTER_TYPE_INFO holds an 8-byte tag and the 144-byte POINTER_TOUCH_INFO.
        Assert.Equal(96, Unsafe.SizeOf<NativeMethods.PointerInfo>());
        Assert.Equal(120, Unsafe.SizeOf<NativeMethods.PointerPenInfo>());
        Assert.Equal(152, Unsafe.SizeOf<NativeMethods.PointerTypeInfo>());
    }

    [Theory]
    [InlineData(nameof(NativeMethods.PointerPenInfo.PenFlags), 96)]
    [InlineData(nameof(NativeMethods.PointerPenInfo.PenMask), 100)]
    [InlineData(nameof(NativeMethods.PointerPenInfo.Pressure), 104)]
    [InlineData(nameof(NativeMethods.PointerPenInfo.Rotation), 108)]
    [InlineData(nameof(NativeMethods.PointerPenInfo.TiltX), 112)]
    [InlineData(nameof(NativeMethods.PointerPenInfo.TiltY), 116)]
    public void Pen_fields_are_where_64_bit_Windows_has_them(string field, int offset) =>
        Assert.Equal(offset, (int)Marshal.OffsetOf<NativeMethods.PointerPenInfo>(field));

    [Theory]
    [InlineData(nameof(NativeMethods.PointerInfo.Flags), 12)]
    [InlineData(nameof(NativeMethods.PointerInfo.PixelLocation), 32)]
    [InlineData(nameof(NativeMethods.PointerInfo.Time), 64)]
    [InlineData(nameof(NativeMethods.PointerInfo.PerformanceCount), 80)]
    public void Pointer_fields_are_where_64_bit_Windows_has_them(string field, int offset) =>
        Assert.Equal(offset, (int)Marshal.OffsetOf<NativeMethods.PointerInfo>(field));

    private PenFrame Next(PenState state)
    {
        Assert.True(_sequence.TryNext(state, out var frame));
        _sequence.Accept(frame);
        return frame;
    }

    private PointerFlags[] Flags(params PenState[] states) => [.. states.Select(s => Next(s).Flags)];
}
