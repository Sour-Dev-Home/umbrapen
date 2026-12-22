namespace Umbrapen.Core.Pen;

/// <summary>What the pen should do now, in Windows units (raw-sources/windows-synthetic-pointer-api.md).</summary>
/// <param name="X">Virtual-screen pixels.</param>
/// <param name="Y">Virtual-screen pixels.</param>
/// <param name="Pressure">0..<see cref="MaxPressure"/>; used only in contact.</param>
/// <param name="TiltXDeg">-90..90, + = to the right.</param>
/// <param name="TiltYDeg">-90..90, + = toward the user.</param>
/// <param name="Contact">Whether the pen touches, hovers or is away.</param>
/// <param name="Buttons">The buttons held down.</param>
public readonly record struct PenState(
    int X,
    int Y,
    uint Pressure,
    int TiltXDeg,
    int TiltYDeg,
    PenContact Contact,
    PenButtons Buttons)
{
    public const uint MaxPressure = 1024;
    public const int MaxTiltDeg = 90;
}
