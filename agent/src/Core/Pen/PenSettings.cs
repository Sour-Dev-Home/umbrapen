namespace Umbrapen.Core.Pen;

/// <summary>
/// What the user chose about the pen on the PC. A class, so that one reference hands all of it to another thread at
/// once.
/// </summary>
/// <param name="Feel">How hard to press.</param>
/// <param name="Area">The part of the screen the iPad covers.</param>
/// <param name="TapsUndo">Whether finger taps undo and redo (ADR 0013). On until the user switches it off.</param>
/// <param name="ToolsFromIPad">Whether the iPad's buttons act (ADR 0014). On until the user switches it off.</param>
public sealed record PenSettings(PenFeel Feel, DrawingArea Area, bool TapsUndo = false, bool ToolsFromIPad = false)
{
    /// <summary>What a new user starts with, and what Reset goes back to.</summary>
    public static PenSettings Default { get; } =
        new(PenFeel.Normal, DrawingArea.Whole, TapsUndo: true, ToolsFromIPad: true);

    /// <summary>For when the saved choice can't be read: nothing that sends keys is on, as it may have been off.</summary>
    public static PenSettings Unknown { get; } = Default with { TapsUndo = false, ToolsFromIPad = false };
}
