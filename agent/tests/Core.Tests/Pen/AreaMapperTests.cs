using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Tests.Pen;

public class AreaMapperTests
{
    private static readonly PenRegion Screen = new(0, 0, 1600, 900);

    [Theory]
    [InlineData(0f, 0f, 0, 0)]
    [InlineData(0.5f, 0.5f, 800, 450)]
    [InlineData(1f, 1f, 1599, 899)]
    public void The_same_proportions_use_the_whole_surface(float x, float y, int pixelX, int pixelY) =>
        Assert.Equal((pixelX, pixelY), new AreaMapper(Screen, 160, 90).Map(x, y));

    [Theory]
    [InlineData(0.125f, 0)] // 4:3 is higher than 16:9: an eighth of the height is unused at each end.
    [InlineData(0.5f, 450)]
    [InlineData(0.875f, 899)]
    [InlineData(0f, 0)]
    [InlineData(1f, 899)]
    public void A_higher_surface_leaves_strips_at_the_top_and_bottom(float y, int pixelY)
    {
        var mapper = new AreaMapper(Screen, 800, 600);

        Assert.Equal((800, pixelY), mapper.Map(0.5f, y));
        Assert.Equal(0, mapper.Map(0, y).X);
        Assert.Equal(1599, mapper.Map(1, y).X);
    }

    [Theory]
    [InlineData(0.25f, 0)] // Twice as wide as the region: a quarter of the width is unused at each end.
    [InlineData(0.5f, 800)]
    [InlineData(0.75f, 1599)]
    public void A_wider_surface_leaves_strips_at_the_sides(float x, int pixelX)
    {
        var mapper = new AreaMapper(Screen, 320, 90);

        Assert.Equal((pixelX, 450), mapper.Map(x, 0.5f));
    }

    [Theory]
    [InlineData(1080, 810)]
    [InlineData(810, 1080)]
    [InlineData(500, 100)]
    public void The_scale_is_the_same_in_both_directions(float width, float height)
    {
        var mapper = new AreaMapper(Screen, width, height);
        const float points = 20;

        var centre = mapper.Map(0.5f, 0.5f);
        var right = mapper.Map(0.5f + (points / width), 0.5f);
        var down = mapper.Map(0.5f, 0.5f + (points / height));

        Assert.InRange(Math.Abs(right.X - centre.X - (down.Y - centre.Y)), 0, 1);
        Assert.True(right.X > centre.X);
    }

    [Fact]
    public void The_region_can_be_anywhere()
    {
        var mapper = new AreaMapper(new PenRegion(-1600, 200, 1600, 900), 160, 90);

        Assert.Equal((-1600, 200), mapper.Map(0, 0));
        Assert.Equal((-1, 1099), mapper.Map(1, 1));
    }

    [Theory]
    [InlineData(float.Epsilon, float.MaxValue)]
    [InlineData(float.MaxValue, float.Epsilon)]
    public void An_absurd_surface_size_stays_in_the_region(float width, float height)
    {
        var mapper = new AreaMapper(Screen, width, height);

        foreach (var at in new[] { 0f, 0.3f, 0.5f, 1f })
        {
            var (x, y) = mapper.Map(at, at);
            Assert.InRange(x, 0, 1599);
            Assert.InRange(y, 0, 899);
        }
    }
}
