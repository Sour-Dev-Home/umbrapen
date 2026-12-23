namespace Umbrapen.Core.Pen;

/// <summary>
/// Turns the Pencil's pressure into the pen's: nothing up to <paramref name="Start"/>, everything from
/// <paramref name="End"/> on. Between them it is a power of the way, which goes through the user's
/// <see cref="Points"/> if there are any.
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

    public const int MaxPoints = 6;

    /// <summary>How far apart neighbours stay sideways, as a part of the way from start to end.</summary>
    public const float MinAlong = 0.04f;

    /// <summary>How far apart neighbours stay in height: about one of the 1024 steps Windows takes.</summary>
    public const float MinUp = 0.001f;

    public static PressureCurve Soft { get; } = new(0, 1, 0.55f);

    /// <summary>The pressure as it comes.</summary>
    public static PressureCurve Normal { get; } = new(0, 1, 1);

    public static PressureCurve Firm { get; } = new(0, 1, 1.8f);

    // Without a setter: the points were worked out for this power.
    public float Power { get; } = Power;

    /// <summary>The points the user put on the line, from left to right, or null when there are none.</summary>
    public CurvePoints? Points { get; private init; }

    /// <summary>Whether every number is in its range. False for NaN.</summary>
    public bool IsValid => Start is >= 0 and <= MaxStart && End is >= MinEnd and <= 1
        && Power is >= MinPower and <= MaxPower && Points?.AreValid() != false;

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
        return pressure01 >= End ? 1 : Between((pressure01 - Start) / (End - Start));
    }

    /// <summary>
    /// The same bend and ends with these points, from left to right, in place of any others. <see cref="IsValid"/> says
    /// whether they make a curve.
    /// </summary>
    public PressureCurve WithPoints(ReadOnlySpan<CurvePoint> points) =>
        this with { Points = points.IsEmpty ? null : new CurvePoints(points, Power) };

    /// <summary>
    /// Puts a point on the line, moved aside if it would be too near a neighbour. False, with the curve as it was, when
    /// there are <see cref="MaxPoints"/> or no room between the neighbours.
    /// </summary>
    public bool TryAddPoint(float along, out PressureCurve added, out int index)
    {
        (added, index) = (this, 0);
        ReadOnlySpan<CurvePoint> points = Points is null ? [] : Points.AsSpan();
        while (index < points.Length && points[index].Along <= along)
            index++;
        var before = index > 0 ? points[index - 1] : default;
        var after = index < points.Length ? points[index] : new CurvePoint(1, 1);
        if (points.Length >= MaxPoints || after.Along - before.Along < 2 * MinAlong || after.Up - before.Up < 2 * MinUp)
            return false;
        var place = Held(along, before.Along, after.Along, MinAlong);
        // Where the line is almost level with a neighbour, a point would lift or lower it. So it goes to the nearest
        // place on the line that has room.
        if (Between(place) < before.Up + MinUp)
            place = Reaching(before.Up + MinUp, place, after.Along - MinAlong);
        else if (Between(place) > after.Up - MinUp)
            place = Reaching(after.Up - MinUp, place, before.Along + MinAlong);
        var point = new CurvePoint(place, Held(Between(place), before.Up, after.Up, MinUp));
        added = WithPoints([.. points[..index], point, .. points[index..]]);
        return true;
    }

    /// <summary>Moves a point there, or as near as its neighbours allow. For finite numbers.</summary>
    public PressureCurve MovePoint(int index, float along, float up)
    {
        var points = Points!.AsSpan().ToArray();
        var before = index > 0 ? points[index - 1] : default;
        var after = index < points.Length - 1 ? points[index + 1] : new CurvePoint(1, 1);
        points[index] = new CurvePoint(
            Held(along, before.Along, after.Along, MinAlong), Held(up, before.Up, after.Up, MinUp));
        return WithPoints(points);
    }

    /// <summary>Takes a point away. Without its last one the curve is the bend it began as.</summary>
    public PressureCurve RemovePoint(int index)
    {
        var points = Points!.AsSpan();
        return WithPoints([.. points[..index], .. points[(index + 1)..]]);
    }

    // From one place on the line towards another, the first that is on the other side of this height, or the other place.
    private float Reaching(float up, float from, float to)
    {
        // Each step halves the way, so this is far finer than the picture.
        const int Steps = 20;
        var rises = to > from;
        for (var i = 0; i < Steps; i++)
        {
            var middle = (from + to) / 2;
            var isThere = rises ? Between(middle) >= up : Between(middle) <= up;
            (from, to) = isThere ? (from, middle) : (middle, to);
        }

        return to;
    }

    // Not Math.Clamp, which throws when rounding puts the two limits of a tight place the wrong way round.
    private static float Held(float value, float before, float after, float distance) =>
        MathF.Max(before + distance, MathF.Min(value, after - distance));

    private float Between(float along)
    {
        var bent = MathF.Pow(along, Power);
        return Points is null ? bent : Points.Apply(bent);
    }
}
