namespace Umbrapen.Core.Protocol;

/// <summary>What the pen did at one moment, in the neutral units of spec-v0 §2. NaN means unknown.</summary>
/// <param name="TimeUs">The sender's monotonic clock, in microseconds.</param>
/// <param name="X">0..1 of the capture surface, from the left.</param>
/// <param name="Y">0..1 of the capture surface, from the top.</param>
/// <param name="Pressure01">0..1; 0 when not in contact.</param>
/// <param name="AltitudeRad">0 (flat) to π/2 (upright), or NaN.</param>
/// <param name="AzimuthRad">0 to 2π, clockwise from +x, or NaN.</param>
/// <param name="HoverZ01">0..1, 1 = farthest; NaN in contact or when unsupported.</param>
/// <param name="Phase">What the pen was doing.</param>
/// <param name="Traits">How the sample was obtained, and the buttons.</param>
/// <param name="UpdateIndex">Matches a later <see cref="Message.EstimateUpdate"/>; 0 = none.</param>
public readonly record struct PenSample(
    ulong TimeUs,
    float X,
    float Y,
    float Pressure01,
    float AltitudeRad,
    float AzimuthRad,
    float HoverZ01,
    PenPhase Phase,
    SampleTraits Traits,
    uint UpdateIndex);
