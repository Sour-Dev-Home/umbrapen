namespace Umbrapen.Core.Pen;

/// <summary>How hard the Pencil has to be pressed.</summary>
public enum PenFeel
{
    /// <summary>A light touch already gives much pressure.</summary>
    Soft,

    /// <summary>The pressure as the Pencil sends it.</summary>
    Normal,

    /// <summary>It takes more force to reach the same pressure.</summary>
    Firm,

    /// <summary>The curve the user made (<see cref="PenSettings.Custom"/>).</summary>
    Custom,
}
