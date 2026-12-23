using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Tests.Pen;

public class PressureCurveTests
{
    private const int Seed = 20261222;

    // How far a drawn point may be off: under a tenth of one of the 1024 steps Windows takes.
    private const float Near = 0.0001f;

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Normal)]
    [InlineData(PenFeel.Firm)]
    public void The_ends_stay_and_harder_is_never_less(PenFeel feel)
    {
        var random = new Random(Seed);
        var curve = Of(feel);

        Assert.True(curve.IsValid);
        Assert.Equal(0, curve.Apply(0));
        Assert.Equal(1, curve.Apply(1));
        for (var i = 0; i < 10_000; i++)
        {
            float a = random.NextSingle(), b = random.NextSingle();
            var (low, high) = a < b ? (a, b) : (b, a);
            Assert.InRange(curve.Apply(low), 0, curve.Apply(high));
            Assert.InRange(curve.Apply(high), 0, 1);
        }
    }

    [Fact]
    public void The_three_feels_give_exactly_what_they_gave_before_the_curve_could_be_changed()
    {
        var random = new Random(Seed);

        for (var i = 0; i < 10_000; i++)
        {
            var pressure = random.NextSingle();
            Assert.Equal(MathF.Pow(pressure, 0.55f), Of(PenFeel.Soft).Apply(pressure));
            Assert.Equal(pressure, Of(PenFeel.Normal).Apply(pressure));
            Assert.Equal(MathF.Pow(pressure, 1.8f), Of(PenFeel.Firm).Apply(pressure));
        }
    }

    [Theory]
    [InlineData(PenFeel.Soft, 0.6830f)] // 0.5 to the power 0.55.
    [InlineData(PenFeel.Firm, 0.2872f)] // 0.5 to the power 1.8.
    public void Soft_gives_more_and_firm_gives_less(PenFeel feel, float atHalf) =>
        Assert.Equal(atHalf, Of(feel).Apply(0.5f), 0.0001f);

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Firm)]
    public void Pressure_outside_the_range_stays_inside(PenFeel feel)
    {
        Assert.Equal(0, Of(feel).Apply(-0.5f));
        Assert.Equal(1, Of(feel).Apply(1.5f));
    }

    [Fact]
    public void Any_curve_a_user_can_make_is_bounded_finite_and_never_falls()
    {
        var random = new Random(Seed);
        for (var i = 0; i < 2_000; i++)
        {
            var curve = AnyCurve(random, i);
            Assert.True(curve.IsValid, $"{curve}");
            Assert.Equal(0, curve.Apply(0));
            Assert.Equal(0, curve.Apply(curve.Start));
            Assert.Equal(1, curve.Apply(curve.End));
            Assert.Equal(1, curve.Apply(1));
            var last = 0f;
            for (var step = 0; step <= 1024; step++)
            {
                var output = curve.Apply(step / 1024f);
                Assert.True(output >= last && output <= 1, $"{curve} at {step}: {output} after {last}");
                last = output;
            }

            // The neighbours of the two ends, where rounding could go wrong.
            Assert.InRange(curve.Apply(MathF.BitIncrement(curve.Start)), 0, Near + curve.Apply(curve.Start + Near));
            Assert.InRange(curve.Apply(MathF.BitDecrement(curve.End)), 1 - (10 * Near), 1);
        }
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.NegativeInfinity)]
    public void What_is_no_pressure_gives_none(float pressure)
    {
        Assert.Equal(0, new PressureCurve(0.1f, 0.9f, 0.5f).Apply(pressure));
        Assert.Equal(0, PressureCurve.Normal.Apply(pressure));
    }

    [Fact]
    public void The_ends_say_where_drawing_begins_and_where_pressure_is_full()
    {
        var curve = new PressureCurve(0.2f, 0.6f, 1);

        Assert.Equal(0, curve.Apply(0.1f));
        Assert.Equal(0.5f, curve.Apply(0.4f), Near);
        Assert.Equal(1, curve.Apply(0.7f));
        Assert.False(curve.Draws(0.1f));
        Assert.False(curve.Draws(0.2f));
        Assert.True(curve.Draws(0.201f));
    }

    [Fact]
    public void Without_a_start_every_touch_draws_even_one_without_pressure() =>
        Assert.True(PressureCurve.Normal.Draws(0));

    [Theory]
    [InlineData(-0.01f, 1, 1)]
    [InlineData(0.26f, 1, 1)]
    [InlineData(0, 0.34f, 1)]
    [InlineData(0, 1.01f, 1)]
    [InlineData(0, 1, 0.24f)]
    [InlineData(0, 1, 4.1f)]
    [InlineData(0, 1, 0)]
    [InlineData(float.NaN, 1, 1)]
    [InlineData(0, float.NaN, 1)]
    [InlineData(0, 1, float.NaN)]
    [InlineData(0, 1, float.PositiveInfinity)]
    public void Numbers_out_of_range_are_not_valid(float start, float end, float power) =>
        Assert.False(new PressureCurve(start, end, power).IsValid);

    [Fact]
    public void A_curve_goes_through_the_point_it_is_pulled_to_or_stays_valid_beside_it()
    {
        var random = new Random(Seed);
        var hits = 0;
        for (var i = 0; i < 10_000; i++)
        {
            var curve = AnyCurve(random, i);
            float x = (random.NextSingle() * 1.4f) - 0.2f, y = (random.NextSingle() * 1.4f) - 0.2f;

            var pulled = curve.Through(x, y);

            Assert.True(pulled.IsValid, $"{pulled}");
            Assert.Equal((curve.Start, curve.End), (pulled.Start, pulled.End));
            if (pulled.Power is <= PressureCurve.MinPower or >= PressureCurve.MaxPower
                || x < curve.Start + 0.05f || x > curve.End - 0.05f || y is < 0.01f or > 0.99f)
            {
                continue;
            }

            hits++;
            Assert.Equal(y, pulled.Apply(x), 0.001f);
        }

        Assert.InRange(hits, 1_000, 10_000);
    }

    [Fact]
    public void The_middle_can_be_pulled_to_a_feel_of_ours() =>
        Assert.Equal(1.8f, PressureCurve.Normal.Through(0.5f, MathF.Pow(0.5f, 1.8f)).Power, Near);

    [Fact]
    public void The_settings_give_the_curve_of_the_chosen_feel()
    {
        var own = new PressureCurve(0.1f, 0.8f, 2);
        var settings = PenSettings.Default with { Custom = own };

        Assert.Equal(PressureCurve.Normal, settings.Curve);
        Assert.Equal(own, (settings with { Feel = PenFeel.Custom }).Curve);
        Assert.Equal(PressureCurve.Normal, new PenSettings(PenFeel.Custom, DrawingArea.Whole).Curve);
    }

    private static PressureCurve Of(PenFeel feel) => new PenSettings(feel, DrawingArea.Whole).Curve;

    // The first eight are the corners of what is allowed.
    private static PressureCurve AnyCurve(Random random, int i) => i < 8
        ? new PressureCurve(
            (i & 1) == 0 ? 0 : PressureCurve.MaxStart, (i & 2) == 0 ? PressureCurve.MinEnd : 1,
            (i & 4) == 0 ? PressureCurve.MinPower : PressureCurve.MaxPower)
        : new PressureCurve(
            random.NextSingle() * PressureCurve.MaxStart,
            PressureCurve.MinEnd + (random.NextSingle() * (1 - PressureCurve.MinEnd)),
            PressureCurve.MinPower + (random.NextSingle() * (PressureCurve.MaxPower - PressureCurve.MinPower)));
}
