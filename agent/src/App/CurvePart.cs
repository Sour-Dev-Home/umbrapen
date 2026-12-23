namespace Umbrapen.App;

/// <summary>What of the pressure curve is being dragged.</summary>
internal enum CurvePart
{
    /// <summary>A point on the line.</summary>
    Point,

    /// <summary>How lightly the pen draws at all.</summary>
    Start,

    /// <summary>How hard a press gives full pressure.</summary>
    End,
}
