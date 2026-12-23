using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Tests.Pen;

public class DrawingAreaTests
{
    private static readonly PenRegion Monitor = new(100, 200, 1600, 900);
    private static readonly DrawingArea Middle = new(0.25, 0.25, 0.5, 0.5);

    [Fact]
    public void The_whole_screen_is_the_monitor() => Assert.Equal(Monitor, DrawingArea.Whole.Within(Monitor));

    [Fact]
    public void A_part_of_the_monitor_is_counted_from_its_corner() =>
        Assert.Equal(new PenRegion(500, 425, 800, 450), Middle.Within(Monitor));

    [Fact]
    public void The_same_fractions_follow_a_new_resolution() =>
        Assert.Equal(new PenRegion(960, 540, 1920, 1080), Middle.Within(new PenRegion(0, 0, 3840, 2160)));

    [Fact]
    public void Any_area_stays_valid_and_on_the_monitor()
    {
        var random = new Random(20261222);
        for (var i = 0; i < 10_000; i++)
        {
            var (width, height) = (0.25 + (random.NextDouble() * 0.75), 0.25 + (random.NextDouble() * 0.75));
            var area = new DrawingArea(
                    random.NextDouble() * (1 - width), random.NextDouble() * (1 - height), width, height)
                .CornerPulled(random.Next(2) == 0, random.Next(2) == 0, Pull(random), Pull(random))
                .Moved(Pull(random), Pull(random));
            var monitor = new PenRegion(random.Next(-4000, 4000), 0, random.Next(1, 8000), random.Next(1, 8000));

            var region = area.Within(monitor);

            Assert.True(area.IsValid, area.ToString());
            Assert.InRange(region.Left, monitor.Left, monitor.Left + monitor.Width - region.Width);
            Assert.InRange(region.Top, monitor.Top, monitor.Top + monitor.Height - region.Height);
        }
    }

    // Anywhere from a screen's width back to a screen's width on.
    private static double Pull(Random random) => (random.NextDouble() * 2) - 1;

    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(0.5, 0.25, 0.5)]
    [InlineData(0.25, 0.375, 0.25)]
    [InlineData(0.01, 0.375, 0.25)]
    public void A_preset_lies_in_the_middle(double size, double from, double side) =>
        Assert.Equal(new DrawingArea(from, from, side, side), DrawingArea.Centred(size));

    [Theory]
    [InlineData(1024, 768, 0.125, 0, 0.75, 1)] // An iPad, narrower than a 16:9 monitor.
    [InlineData(768, 1024, 0.289062, 0, 0.421875, 1)] // The same one upright.
    [InlineData(1000, 400, 0, 0.144444, 1, 0.711111)] // Wider than the monitor.
    [InlineData(1280, 720, 0, 0, 1, 1)] // The monitor's own shape.
    [InlineData(1000, 1, 0, 0.375, 1, 0.25)] // Longer than an area can be: the least height.
    [InlineData(1, 1000, 0.375, 0, 0.25, 1)]
    [InlineData(float.MaxValue, float.Epsilon, 0, 0.375, 1, 0.25)]
    [InlineData(float.Epsilon, float.MaxValue, 0.375, 0, 0.25, 1)]
    public void Filling_a_surface_takes_the_largest_part_in_the_middle_with_its_shape(
        float surfaceWidth, float surfaceHeight, double left, double top, double width, double height)
    {
        var area = DrawingArea.Filling(surfaceWidth, surfaceHeight, 1920, 1080);

        Assert.Equal(new DrawingArea(left, top, width, height), area);
        Assert.True(area.IsValid, area.ToString());
    }

    [Fact]
    public void A_filling_area_leaves_at_most_a_pixel_of_the_surface_unused()
    {
        var random = new Random(20261223);
        var checkedShapes = 0;
        for (var i = 0; i < 10_000; i++)
        {
            var monitor = new PenRegion(
                random.Next(-4000, 4000), 0, random.Next(640, 8000), random.Next(480, 8000));
            var (surfaceWidth, surfaceHeight) = (random.Next(200, 3000), random.Next(200, 3000));
            var shape = (double)surfaceWidth / surfaceHeight;

            var area = DrawingArea.Filling(surfaceWidth, surfaceHeight, monitor.Width, monitor.Height);

            Assert.True(area.IsValid, area.ToString());
            // At the least size the shape may be given up.
            if (area.Width <= DrawingArea.MinSize || area.Height <= DrawingArea.MinSize)
                continue;
            checkedShapes++;
            var region = area.Within(monitor);
            var strip = Math.Min(
                Math.Abs(region.Width - (region.Height * shape)), Math.Abs(region.Height - (region.Width / shape)));
            // Each of two edges is rounded to a pixel, and the fractions to six decimals.
            Assert.True(strip <= 1.01, $"{surfaceWidth}x{surfaceHeight} on {monitor}: {region}");
            Assert.True(area.Width == 1 || area.Height == 1, area.ToString());
        }

        Assert.InRange(checkedShapes, 5_000, 10_000);
    }

    [Theory]
    [InlineData(0.1, 0, 0.35, 0.25)]
    [InlineData(-9, -9, 0, 0)]
    [InlineData(9, 9, 0.5, 0.5)]
    public void Moving_stops_at_the_edges(double right, double down, double left, double top) =>
        Assert.Equal(new DrawingArea(left, top, 0.5, 0.5), Middle.Moved(right, down));

    [Theory]
    [InlineData(true, true, -9, -9, 0, 0.166667, 0.8, 0.533333)] // The top left corner, pulled out.
    [InlineData(true, true, 9, 9, 0.425, 0.45, 0.375, 0.25)] // Pushed in as far as it goes.
    [InlineData(false, false, 9, 9, 0.2, 0.3, 0.8, 0.533333)]
    [InlineData(false, false, -9, -9, 0.2, 0.3, 0.375, 0.25)]
    [InlineData(true, false, -9, 9, 0, 0.3, 0.8, 0.533333)]
    [InlineData(false, true, 9, -9, 0.2, 0.166667, 0.8, 0.533333)]
    [InlineData(false, false, 0.15, 0.1, 0.2, 0.3, 0.75, 0.5)] // Along the diagonal.
    [InlineData(false, false, 0.13, 0, 0.2, 0.3, 0.69, 0.46)] // Sideways only: the height follows.
    public void A_pulled_corner_keeps_the_proportions_the_opposite_corner_and_the_limits(
        bool isLeft, bool isTop, double right, double down, double left, double top, double width, double height)
    {
        // Half as wide again as high, in fractions.
        var frame = new DrawingArea(0.2, 0.3, 0.6, 0.4);

        Assert.Equal(new DrawingArea(left, top, width, height), frame.CornerPulled(isLeft, isTop, right, down));
    }

    [Fact]
    public void An_area_against_the_far_edge_reaches_the_last_pixel() => Assert.Equal(
        new PenRegion(960, 540, 960, 541),
        new DrawingArea(0.5, 0.5, 0.5, 0.5).Within(new PenRegion(0, 0, 1920, 1081)));

    [Theory]
    [InlineData(0, 0, 0.249, 0.5)]
    [InlineData(0, 0, 0.5, 0.249)]
    [InlineData(-0.01, 0, 0.5, 0.5)]
    [InlineData(0, -0.01, 0.5, 0.5)]
    [InlineData(0.6, 0, 0.5, 0.5)]
    [InlineData(0, 0.6, 0.5, 0.5)]
    [InlineData(0, 0, 1.1, 1)]
    [InlineData(double.NaN, 0, 0.5, 0.5)]
    [InlineData(0, 0, double.PositiveInfinity, 0.5)]
    public void A_small_or_outside_area_is_not_valid(double left, double top, double width, double height) =>
        Assert.False(new DrawingArea(left, top, width, height).IsValid);

    [Theory]
    [InlineData(1080, 810)]
    [InlineData(810, 1080)]
    public void A_circle_stays_a_circle_in_a_part_of_the_screen(float width, float height)
    {
        // Twice as wide as high on the monitor, which is not the surface's shape either.
        var region = new DrawingArea(0.1, 0.5, 0.6, 0.5).Within(Monitor);
        Assert.Equal(new PenRegion(260, 650, 960, 450), region);
        var mapper = new AreaMapper(region, width, height);
        const float points = 40;

        var centre = mapper.Map(0.5f, 0.5f);
        var right = mapper.Map(0.5f + (points / width), 0.5f);
        var down = mapper.Map(0.5f, 0.5f + (points / height));

        Assert.InRange(Math.Abs(right.X - centre.X - (down.Y - centre.Y)), 0, 1);
        Assert.Equal((region.Left, region.Top), mapper.Map(0, 0));
        Assert.Equal((region.Left + region.Width - 1, region.Top + region.Height - 1), mapper.Map(1, 1));
    }
}
