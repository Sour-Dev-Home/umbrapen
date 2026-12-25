#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>What an agreement to show a monitor covers (ADR 0016). The monitor lies to the right of another.</summary>
public sealed class MirrorScopeTests
{
    private static readonly PenRegion Monitor = new(2560, 100, 1920, 1080);
    private static readonly MonitorPlace Place = new("one", Monitor, 0);
    private static readonly MirrorScope Agreed = new(Place, new PenRegion(3040, 370, 960, 540));

    [Fact]
    public void It_is_the_whole_of_a_monitor_that_is_the_pens() =>
        Assert.Equal(new MirrorScope(Place, Monitor), MirrorScope.Of(Place, Monitor));

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_rotated_monitor_cannot_be_shown(int rotationDeg) =>
        Assert.Null(MirrorScope.Of(Place with { RotationDeg = rotationDeg }, Monitor));

    [Theory]
    [InlineData(0, 100, 1920, 1080)]
    [InlineData(2560, 0, 1920, 1080)]
    [InlineData(2560, 100, 2560, 1080)]
    [InlineData(2560, 100, 1920, 1200)]
    public void A_monitor_that_is_not_the_one_the_pen_draws_on_cannot_be_shown(int left, int top, int width, int height) =>
        Assert.Null(MirrorScope.Of(Place with { Edges = new PenRegion(left, top, width, height) }, Monitor));

    [Theory]
    [InlineData(true, 3040, 370, 960, 540)] // The same.
    [InlineData(false, 3040, 370, 1, 1)] // Smaller ones inside: the picture would still show the agreed one.
    [InlineData(false, 3999, 909, 1, 1)]
    [InlineData(false, 3040, 370, 959, 540)]
    [InlineData(false, 3039, 370, 960, 540)] // One pixel over each edge.
    [InlineData(false, 3040, 369, 960, 540)]
    [InlineData(false, 3040, 370, 961, 540)]
    [InlineData(false, 3040, 370, 960, 541)]
    [InlineData(false, 4000, 370, 1, 1)]
    [InlineData(false, 3040, 370, int.MaxValue, 540)]
    public void It_covers_only_the_very_same_area(bool expected, int left, int top, int width, int height) =>
        Assert.Equal(expected, Agreed.Covers(Agreed with { Area = new PenRegion(left, top, width, height) }));

    [Fact]
    public void Its_place_in_a_picture_of_the_monitor_counts_from_that_monitors_own_corner()
    {
        Assert.Equal(new PenRegion(480, 270, 960, 540), Agreed.Cut);
        Assert.Equal(new PenRegion(0, 0, 1920, 1080), (Agreed with { Area = Monitor }).Cut);
    }

    [Fact]
    public void It_covers_no_other_monitor_and_nothing_unknown()
    {
        Assert.False(Agreed.Covers(Agreed with { Monitor = Place with { Device = "two" } }));
        Assert.False(Agreed.Covers(Agreed with { Monitor = Place with { RotationDeg = 180 } }));
        Assert.False(Agreed.Covers(Agreed with { Monitor = Place with { Edges = new PenRegion(0, 0, 1920, 1080) } }));
        Assert.False(Agreed.Covers(null));
    }

    [Fact]
    public void The_header_of_its_pictures_gives_the_part_of_the_monitor() =>
        Assert.Equal(new PictureHeader(3, 960, 540, 0.25f, 0.25f, 0.75f, 0.75f), Agreed.Header(3, Agreed.Area, 960, 540));

    [Fact]
    public void A_picture_shows_the_view_and_never_one_that_leaves_the_area()
    {
        var area = Agreed.Area;
        var inside = new PenRegion(area.Left + 1, area.Top + 1, area.Width - 1, area.Height - 1);

        Assert.Equal(((byte)5, inside), Agreed.Shown(new PenView(5, Place.Edges, inside, ViewFingers.Two)));
        Assert.Equal(((byte)0, area), Agreed.Shown(null));
        foreach (var (x, y) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            var outside = new PenRegion(area.Left + x, area.Top + y, area.Width, area.Height);
            Assert.Equal(((byte)0, area), Agreed.Shown(new PenView(5, Place.Edges, outside, ViewFingers.Two)));
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2560, 100)] // Right of the first monitor and lower.
    [InlineData(-3840, -100)]
    public void Its_own_header_fits_and_a_pixel_more_on_any_side_does_not(int left, int top)
    {
        // Every size of a wide monitor whose fractions 32 bits can't hold exactly.
        for (var pixels = 1; pixels < 3839; pixels++)
        {
            var monitor = new PenRegion(left, top, 3840, 2160);
            var area = new PenRegion(left + pixels, top + 1, 3839 - pixels, 1079);
            var agreed = new MirrorScope(Place with { Edges = monitor }, area);
            Assert.True(agreed.Holds(agreed.Header(0, area, 64, 48)));

            foreach (var over in new[]
            {
                new PenRegion(area.Left - 1, area.Top, area.Width + 1, area.Height),
                new PenRegion(area.Left, area.Top - 1, area.Width, area.Height + 1),
                new PenRegion(area.Left, area.Top, area.Width + 1, area.Height),
                new PenRegion(area.Left, area.Top, area.Width, area.Height + 1),
            })
            {
                Assert.False(agreed.Holds(agreed.Header(0, over, 64, 48)));
            }
        }
    }

    [Fact]
    public void A_header_with_a_number_that_is_none_does_not_fit()
    {
        var header = Agreed.Header(0, Agreed.Area, 64, 48);

        Assert.False(Agreed.Holds(header with { Left = float.NaN }));
        Assert.False(Agreed.Holds(header with { Top = float.NaN }));
        Assert.False(Agreed.Holds(header with { Right = float.NaN }));
        Assert.False(Agreed.Holds(header with { Bottom = float.NaN }));
    }
}
#endif
