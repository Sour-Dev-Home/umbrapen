namespace Umbrapen.Core.Protocol;

/// <summary>
/// The <c>flags</c> of a sample (spec-v0 §2): how it was obtained, and the pen's buttons. Unknown bits are kept.
/// </summary>
[Flags]
public enum SampleTraits
{
    None = 0,
    Predicted = 1 << 0,
    Coalesced = 1 << 1,
    PressureEstimated = 1 << 2,
    AnglesEstimated = 1 << 3,
    Eraser = 1 << 4,
    Barrel = 1 << 5,
}
