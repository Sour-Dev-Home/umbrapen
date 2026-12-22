namespace Umbrapen.Core.Pen;

/// <summary>
/// What the user chose about the pen on the PC. A class, so that one reference hands all of it to another thread at
/// once.
/// </summary>
public sealed record PenSettings(PenFeel Feel, DrawingArea Area)
{
    public static PenSettings Default { get; } = new(PenFeel.Normal, DrawingArea.Whole);
}
