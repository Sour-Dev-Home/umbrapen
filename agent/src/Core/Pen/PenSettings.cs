using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// What the user chose about the pen on the PC. A class, so that one reference hands all of it to another thread at
/// once.
/// </summary>
/// <param name="Feel">How hard to press.</param>
/// <param name="TapsUndo">Whether finger taps undo and redo (ADR 0013). On until the user switches it off.</param>
/// <param name="ToolsFromIPad">Whether the iPad's buttons act (ADR 0014). On until the user switches it off.</param>
/// <param name="Custom">The curve the user made, also while another feel is chosen. Null when there is none.</param>
/// <param name="ViewFromIPad">Whether two fingers move the view (ADR 0014). On until the user switches it off.</param>
/// <param name="ViewByOneFinger">Whether one finger moves it too. On until the user switches it off.</param>
public sealed record PenSettings(
    PenFeel Feel, bool TapsUndo = false, bool ToolsFromIPad = false, PressureCurve? Custom = null,
    bool ViewFromIPad = false, bool ViewByOneFinger = false)
{
    /// <summary>What a new user starts with, and what Reset goes back to.</summary>
    public static PenSettings Default { get; } = new(
        PenFeel.Normal, TapsUndo: true, ToolsFromIPad: true, ViewFromIPad: true, ViewByOneFinger: true);

    /// <summary>For when the saved choice can't be read: nothing that the iPad can do besides drawing is on, as it may
    /// have been off.</summary>
    public static PenSettings Unknown { get; } = new(PenFeel.Normal);

    /// <summary>The curve of the chosen feel.</summary>
    public PressureCurve Curve => Feel switch
    {
        PenFeel.Soft => PressureCurve.Soft,
        PenFeel.Firm => PressureCurve.Firm,
        PenFeel.Custom => Custom ?? PressureCurve.Normal,
        _ => PressureCurve.Normal,
    };

    /// <summary>Which fingers may move the view.</summary>
    public ViewFingers Fingers =>
        (ViewByOneFinger ? ViewFingers.One : ViewFingers.None) | (ViewFromIPad ? ViewFingers.Two : ViewFingers.None);
}
