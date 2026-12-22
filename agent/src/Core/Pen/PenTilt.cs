namespace Umbrapen.Core.Pen;

/// <summary>Converts the pen's angles to the tilt Windows uses.</summary>
public static class PenTilt
{
    // An f32 angle is never exactly 90 or 180 degrees, so its sine or cosine is never exactly 0 there.
    private const double AlmostZero = 1e-6;

    /// <summary>
    /// The conversion of W3C Pointer Events (raw-sources/w3c-pointer-events-tilt-conversion.md). An unknown (NaN)
    /// angle gives an upright pen.
    /// </summary>
    /// <param name="altitudeRad">0 (flat) to π/2 (upright).</param>
    /// <param name="azimuthRad">0 to 2π, clockwise from +x.</param>
    public static (int XDeg, int YDeg) FromAngles(float altitudeRad, float azimuthRad)
    {
        if (float.IsNaN(altitudeRad) || float.IsNaN(azimuthRad))
            return (0, 0);

        var (toUser, toRight) = Math.SinCos(azimuthRad);
        if (altitudeRad == 0)
            return (Flat(toRight), Flat(toUser));
        var rise = Math.Tan(altitudeRad);
        return (Degrees(Math.Atan(toRight / rise)), Degrees(Math.Atan(toUser / rise)));
    }

    private static int Flat(double direction) =>
        Math.Abs(direction) < AlmostZero ? 0 : Math.Sign(direction) * PenState.MaxTiltDeg;

    // Halves go up, as in JavaScript's Math.round, which the W3C text asks for.
    private static int Degrees(double radians) => (int)Math.Floor(double.RadiansToDegrees(radians) + 0.5);
}
