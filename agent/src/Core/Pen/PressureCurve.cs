namespace Umbrapen.Core.Pen;

/// <summary>Turns the Pencil's pressure into the pen's, by the feel the user chose.</summary>
public static class PressureCurve
{
    // First guesses, not yet tried by anyone who draws: the pressure to this power.
    private const float SoftPower = 0.55f;
    private const float FirmPower = 1.8f;

    /// <summary>
    /// Pressure 0..1 in and out. Harder never gives less, 0 stays 0 and 1 stays 1. Outside 0..1 counts as the
    /// nearest end.
    /// </summary>
    public static float Apply(PenFeel feel, float pressure01)
    {
        var pressure = Math.Clamp(pressure01, 0, 1);
        return feel switch
        {
            PenFeel.Soft => MathF.Pow(pressure, SoftPower),
            PenFeel.Firm => MathF.Pow(pressure, FirmPower),
            _ => pressure,
        };
    }
}
