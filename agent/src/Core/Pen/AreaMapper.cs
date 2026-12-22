namespace Umbrapen.Core.Pen;

/// <summary>
/// Maps the client's surface to a part of the screen, with the same scale in both directions, so that a circle stays
/// a circle. All of the region can be reached; the strips of the surface that don't fit lie along two of its edges and
/// count as the region's edge.
/// </summary>
public sealed class AreaMapper
{
    private readonly PenRegion _region;

    // The part of the surface that is used, 0..1 in each direction. One of the two is always 1.
    private readonly double _usedWidth = 1;
    private readonly double _usedHeight = 1;

    /// <param name="region">The part of the screen to reach.</param>
    /// <param name="surfaceWidth">Above 0, in any unit.</param>
    /// <param name="surfaceHeight">Above 0, in the same unit.</param>
    public AreaMapper(PenRegion region, float surfaceWidth, float surfaceHeight)
    {
        _region = region;
        var surface = (double)surfaceWidth / surfaceHeight;
        var screen = (double)region.Width / region.Height;
        if (surface > screen)
            _usedWidth = screen / surface;
        else
            _usedHeight = surface / screen;
    }

    /// <summary>The pixel for a position of 0..1 on the surface.</summary>
    public (int X, int Y) Map(float x, float y) => _region.Limit(
        _region.Left + Along(x, _usedWidth, _region.Width), _region.Top + Along(y, _usedHeight, _region.Height));

    private static int Along(float position, double used, int pixels)
    {
        var inUsedPart = (position - ((1 - used) / 2)) / used;
        return (int)(Math.Clamp(inUsedPart, 0, 1) * pixels);
    }
}
