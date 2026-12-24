#if DEBUG
namespace Umbrapen.Core.Pen;

/// <summary>How much of a lost stroke is missing (<see cref="StrokeLoss"/>).</summary>
public enum LostPart
{
    /// <summary>Nothing of it was drawn.</summary>
    All,

    /// <summary>A later part of it was drawn.</summary>
    Start,
}
#endif
