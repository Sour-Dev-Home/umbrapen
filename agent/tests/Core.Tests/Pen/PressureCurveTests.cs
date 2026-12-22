using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Tests.Pen;

public class PressureCurveTests
{
    private const int Seed = 20261222;

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Normal)]
    [InlineData(PenFeel.Firm)]
    public void The_ends_stay_and_harder_is_never_less(PenFeel feel)
    {
        var random = new Random(Seed);

        Assert.Equal(0, PressureCurve.Apply(feel, 0));
        Assert.Equal(1, PressureCurve.Apply(feel, 1));
        for (var i = 0; i < 10_000; i++)
        {
            float a = random.NextSingle(), b = random.NextSingle();
            var (low, high) = a < b ? (a, b) : (b, a);
            Assert.InRange(PressureCurve.Apply(feel, low), 0, PressureCurve.Apply(feel, high));
            Assert.InRange(PressureCurve.Apply(feel, high), 0, 1);
        }
    }

    [Fact]
    public void Normal_changes_nothing()
    {
        var random = new Random(Seed);

        for (var i = 0; i < 10_000; i++)
        {
            var pressure = random.NextSingle();
            Assert.Equal(pressure, PressureCurve.Apply(PenFeel.Normal, pressure));
        }
    }

    [Theory]
    [InlineData(PenFeel.Soft, 0.6830f)] // 0.5 to the power 0.55.
    [InlineData(PenFeel.Firm, 0.2872f)] // 0.5 to the power 1.8.
    public void Soft_gives_more_and_firm_gives_less(PenFeel feel, float atHalf) =>
        Assert.Equal(atHalf, PressureCurve.Apply(feel, 0.5f), 0.0001f);

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Firm)]
    public void Pressure_outside_the_range_stays_inside(PenFeel feel)
    {
        Assert.Equal(0, PressureCurve.Apply(feel, -0.5f));
        Assert.Equal(1, PressureCurve.Apply(feel, 1.5f));
    }
}
