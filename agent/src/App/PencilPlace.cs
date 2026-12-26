namespace Umbrapen.App;

/// <summary>Where the pencil and its shadow are, in a picture that is high enough. Two of them can be mixed.</summary>
/// <param name="Tip">How far down the pencil's tip is.</param>
/// <param name="Shadow">How far down the shadow's tip is.</param>
/// <param name="Reach">How much of the shadow has come in from the right: 0 is none, 1 all.</param>
internal readonly record struct PencilPlace(double Tip, double Shadow, double Reach)
{
    // Free below the tip and the shadow.
    private const double Below = 12;

    // The shadow stays where it is, and the pencil comes down to it.
    private const double ShadowAt = 138;

    // In a low picture the pencil comes this close to its shadow, but no closer.
    private const double LeastGap = 16;

    // Some of the pencil's straight part has to be seen above its cone, or it is no pencil.
    private const double LeastTip = 80;

    public static PencilPlace Of(PencilPose pose) => pose switch
    {
        PencilPose.Alone => new(204, ShadowAt, 0),
        PencilPose.AboveShadow => new(104, ShadowAt, 1),
        PencilPose.Touching => new(ShadowAt, ShadowAt, 1),
        PencilPose.Lifted => new(82, ShadowAt, 1),
        _ => default,
    };

    /// <summary>A part of the way from one place to another, 0 to 1.</summary>
    public static PencilPlace Between(PencilPlace from, PencilPlace to, double part)
    {
        return new(Mix(from.Tip, to.Tip), Mix(from.Shadow, to.Shadow), Mix(from.Reach, to.Reach));

        double Mix(double a, double b) => a + (part * (b - a));
    }

    /// <summary>The same place, higher where the words come close, or null when no pencil fits.</summary>
    public PencilPlace? In(double height)
    {
        var lowest = height - Below;
        var shadow = Math.Min(Shadow, lowest);
        var gap = Math.Min(Shadow - Tip, LeastGap);
        var tip = Math.Min(Tip, gap >= 0 ? shadow - gap : lowest);
        return tip < LeastTip ? null : this with { Tip = tip, Shadow = shadow };
    }
}
