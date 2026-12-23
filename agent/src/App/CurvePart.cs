namespace Umbrapen.App;

/// <summary>What of the pressure curve is being dragged.</summary>
internal enum CurvePart
{
    /// <summary>The line itself.</summary>
    Bend,

    /// <summary>How lightly the pen draws at all.</summary>
    Start,

    /// <summary>How hard a press gives full pressure.</summary>
    End,
}
