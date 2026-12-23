namespace Umbrapen.Core.Pen;

/// <summary>
/// Turns the Pencil's pressure into the pen's: nothing up to <paramref name="Start"/>, everything from
/// <paramref name="End"/> on, and a power of the way between them.
/// </summary>
/// <param name="Start">The pressure 0..1 up to which the pen doesn't draw. 0 means that every touch draws.</param>
/// <param name="End">The pressure 0..1 that gives full pressure.</param>
/// <param name="Power">The bend: 1 is a straight line, less gives more pressure early, more gives it late.</param>
public readonly record struct PressureCurve(float Start, float End, float Power)
{
    // First guesses, not yet tried by anyone who draws. The two ends stay apart whatever the user picks, so neither
    // slider pushes the other.
    public const float MaxStart = 0.25f;
    public const float MinEnd = 0.35f;
    public const float MinPower = 0.25f;
    public const float MaxPower = 4;

    // Every bend goes through the corners, so a point there says nothing about it.
    private const float Inside = 0.01f;

    public static PressureCurve Soft { get; } = new(0, 1, 0.55f);

    /// <summary>The pressure as it comes.</summary>
    public static PressureCurve Normal { get; } = new(0, 1, 1);

    public static PressureCurve Firm { get; } = new(0, 1, 1.8f);

    /// <summary>Whether every number is in its range. False for NaN.</summary>
    public bool IsValid => Start is >= 0 and <= MaxStart && End is >= MinEnd and <= 1
        && Power is >= MinPower and <= MaxPower;

    /// <summary>Whether a touch with this pressure draws. Without a start every touch does, as it reports one.</summary>
    public bool Draws(float pressure01) => Start == 0 || pressure01 > Start;

    /// <summary>
    /// Pressure 0..1 in and out, for a valid curve. Harder never gives less, and 0 stays 0. Outside 0..1 counts as the
    /// nearest end.
    /// </summary>
    public float Apply(float pressure01)
    {
        // Written so that NaN gives nothing. Between the ends the division can't be by zero.
        if (!(pressure01 > Start))
            return 0;
        return pressure01 >= End ? 1 : MathF.Pow((pressure01 - Start) / (End - Start), Power);
    }

    /// <summary>
    /// The same ends with the bend that gives this much at this pressure, as nearly as the ranges allow. Points on or
    /// beyond the edge count as just inside it, where the bend still has a say.
    /// </summary>
    public PressureCurve Through(float pressure01, float output01)
    {
        var along = Math.Clamp((pressure01 - Start) / (End - Start), Inside, 1 - Inside);
        var up = Math.Clamp(output01, Inside, 1 - Inside);
        return this with { Power = Math.Clamp(MathF.Log(up) / MathF.Log(along), MinPower, MaxPower) };
    }
}
