namespace Umbrapen.Core.Pen;

/// <summary>
/// What the user chose about the pen on the PC. A class, so that one reference hands all of it to another thread at
/// once.
/// </summary>
/// <param name="Feel">How hard to press.</param>
/// <param name="Area">The part of the screen the iPad covers.</param>
/// <param name="TapsUndo">Whether finger taps undo and redo (ADR 0013). Off unless the user switched it on.</param>
public sealed record PenSettings(PenFeel Feel, DrawingArea Area, bool TapsUndo = false)
{
    public static PenSettings Default { get; } = new(PenFeel.Normal, DrawingArea.Whole);
}
