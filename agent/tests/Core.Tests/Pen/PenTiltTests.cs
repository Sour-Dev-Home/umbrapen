using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Tests.Pen;

public class PenTiltTests
{
    private const float Deg = MathF.PI / 180;

    // Expected values worked out from docs/raw-sources/w3c-pointer-events-tilt-conversion.md.
    [Theory]
    [InlineData(90, 0, 0, 0)]
    [InlineData(90, 123, 0, 0)]
    [InlineData(45, 0, 45, 0)]
    [InlineData(45, 90, 0, 45)]
    [InlineData(45, 180, -45, 0)]
    [InlineData(45, 270, 0, -45)]
    [InlineData(45, 360, 45, 0)]
    [InlineData(45, 45, 35, 35)]
    [InlineData(30, 0, 60, 0)]
    [InlineData(30, 225, -51, -51)]
    public void A_raised_pen_leans_the_way_it_points(float altitude, float azimuth, int tiltX, int tiltY) =>
        Assert.Equal((tiltX, tiltY), PenTilt.FromAngles(altitude * Deg, azimuth * Deg));

    [Theory]
    [InlineData(0, 90, 0)]
    [InlineData(45, 90, 90)]
    [InlineData(90, 0, 90)]
    [InlineData(135, -90, 90)]
    [InlineData(180, -90, 0)]
    [InlineData(225, -90, -90)]
    [InlineData(270, 0, -90)]
    [InlineData(315, 90, -90)]
    [InlineData(360, 90, 0)]
    public void A_flat_pen_is_fully_tilted_the_way_it_points(float azimuth, int tiltX, int tiltY) =>
        Assert.Equal((tiltX, tiltY), PenTilt.FromAngles(0, azimuth * Deg));

    [Theory]
    [InlineData(float.NaN, 1)]
    [InlineData(1, float.NaN)]
    [InlineData(0, float.NaN)]
    public void Unknown_angles_mean_upright(float altitude, float azimuth) =>
        Assert.Equal((0, 0), PenTilt.FromAngles(altitude, azimuth));
}
