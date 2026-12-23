#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Platform.Capture;

namespace Umbrapen.App.Tests.Capture;

/// <summary>Which of a graphics card's monitors is the agreed one. No test asks for the real ones.</summary>
public sealed class OutputPlaceTests
{
    // A main monitor with another one to its left and higher: the corner of both together is at -2560, -100.
    private static readonly MonitorPlace Main = new(@"\\.\DISPLAY1", new PenRegion(2560, 100, 1920, 1080), 0);
    private static readonly OutputPlace Output = new(@"\\.\DISPLAY1", 0, 0, 1920, 1080, IsAttached: true, Rotation: 1);

    [Fact]
    public void Windows_counts_from_the_main_monitor_and_the_agreement_from_the_corner_of_all() =>
        Assert.True(Output.Is(Main, cornerLeft: -2560, cornerTop: -100));

    [Theory]
    [InlineData(0, -100)]
    [InlineData(-2560, 0)]
    [InlineData(2560, 100)]
    public void Another_corner_makes_it_another_place(int cornerLeft, int cornerTop) =>
        Assert.False(Output.Is(Main, cornerLeft, cornerTop));

    [Theory]
    [InlineData("name")]
    [InlineData("case")]
    [InlineData("left")]
    [InlineData("top")]
    [InlineData("right")]
    [InlineData("bottom")]
    [InlineData("empty")]
    [InlineData("not attached")]
    [InlineData("rotation unknown")]
    [InlineData("rotated by 90")]
    [InlineData("rotated by 180")]
    [InlineData("rotated by 270")]
    public void Any_other_output_is_refused(string change)
    {
        var other = change switch
        {
            "name" => Output with { Device = @"\\.\DISPLAY10" },
            "case" => Output with { Device = @"\\.\display1" },
            "left" => Output with { Left = 1 },
            "top" => Output with { Top = -1 },
            "right" => Output with { Right = 1919 },
            "bottom" => Output with { Bottom = 1200 },
            "empty" => Output with { Right = 0, Bottom = 0 },
            "not attached" => Output with { IsAttached = false },
            "rotation unknown" => Output with { Rotation = 0 },
            "rotated by 90" => Output with { Rotation = 2 },
            "rotated by 180" => Output with { Rotation = 3 },
            _ => Output with { Rotation = 4 },
        };

        Assert.False(other.Is(Main, -2560, -100));
    }

    [Fact]
    public void A_rotated_monitor_is_refused_even_when_its_output_says_otherwise() =>
        Assert.False(Output.Is(Main with { RotationDeg = 180 }, -2560, -100));
}
#endif
