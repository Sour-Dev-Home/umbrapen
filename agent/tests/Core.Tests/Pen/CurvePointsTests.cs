using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>The points that the user puts on the pressure curve.</summary>
public class CurvePointsTests
{
    private const int Seed = 20261222;

    // Rounding only: a hundredth of one of the 1024 steps Windows takes.
    private const float Rounding = 0.00001f;

    private static readonly CurvePoint[] SShape = [new(0.25f, 0.1f), new(0.5f, 0.5f), new(0.75f, 0.9f)];

    [Fact]
    public void The_curve_goes_through_its_points_and_its_ends()
    {
        var random = new Random(Seed);
        for (var i = 0; i < 2_000; i++)
        {
            var curve = AnyCurve(random);
            Assert.True(curve.IsValid, $"{curve}");
            Assert.Equal(0, curve.Apply(0));
            Assert.Equal(0, curve.Apply(curve.Start));
            Assert.Equal(1, curve.Apply(curve.End));
            Assert.Equal(1, curve.Apply(1));
            foreach (var point in curve.Points!.AsSpan())
            {
                var pressure = curve.Start + (point.Along * (curve.End - curve.Start));
                // The pressure itself is rounded, and near a steep start that shows.
                Assert.InRange(
                    point.Up, curve.Apply(pressure - Rounding) - Rounding, curve.Apply(pressure + Rounding) + Rounding);
            }
        }
    }

    [Fact]
    public void Harder_never_gives_less_and_nothing_overshoots()
    {
        var random = new Random(Seed);
        for (var i = 0; i < 1_000; i++)
        {
            var curve = AnyCurve(random);
            var last = 0f;
            for (var step = 0; step <= 1024; step++)
            {
                var output = curve.Apply(step / 1024f);
                // False for a fall, a value over 1 and NaN.
                Assert.True(output >= last && output <= 1, $"{curve} at {step}: {output} after {last}");
                last = output;
            }
        }
    }

    [Fact]
    public void Between_two_points_the_curve_stays_between_their_heights()
    {
        var curve = PressureCurve.Normal.WithPoints([new(0.3f, 0.2f), new(0.4f, 0.8f), new(0.9f, 0.81f)]);

        for (var step = 0; step <= 1000; step++)
        {
            var pressure = step / 1000f;
            var (low, high) = pressure < 0.3f ? (0, 0.2f) : pressure < 0.4f ? (0.2f, 0.8f)
                : pressure < 0.9f ? (0.8f, 0.81f) : (0.81f, 1);
            Assert.InRange(curve.Apply(pressure), low, high);
        }
    }

    [Fact]
    public void The_curve_has_no_corner_at_a_point()
    {
        var curve = PressureCurve.Normal.WithPoints(SShape);
        const float Step = 0.001f;

        foreach (var point in SShape)
        {
            var before = (curve.Apply(point.Along) - curve.Apply(point.Along - Step)) / Step;
            var after = (curve.Apply(point.Along + Step) - curve.Apply(point.Along)) / Step;
            Assert.Equal(before, after, 0.05f);
            Assert.True(after > 0.1f);
        }

        // The soft start and firm finish that one bend couldn't give.
        Assert.True(curve.Apply(0.25f) < 0.25f && curve.Apply(0.75f) > 0.75f);
    }

    [Theory]
    [InlineData(0.55f)]
    [InlineData(1)]
    [InlineData(1.8f)]
    [InlineData(PressureCurve.MinPower)]
    [InlineData(PressureCurve.MaxPower)]
    public void Points_added_to_a_curve_without_any_leave_the_line_where_it_is(float power)
    {
        var before = new PressureCurve(0.1f, 0.9f, power);
        var after = before;
        foreach (var along in (float[])[0.5f, 0.25f, 0.75f, 0.35f, 0.65f, 0.9f])
            Assert.True(after.TryAddPoint(along, out after, out _));

        Assert.Equal(PressureCurve.MaxPoints, after.Points?.Count);
        for (var step = 0; step <= 1000; step++)
            Assert.Equal(before.Apply(step / 1000f), after.Apply(step / 1000f), Rounding);
    }

    [Theory]
    [InlineData(0.55f)]
    [InlineData(1)]
    [InlineData(1.8f)]
    [InlineData(PressureCurve.MinPower)]
    [InlineData(2.5f)]
    [InlineData(PressureCurve.MaxPower)]
    public void A_first_point_put_anywhere_leaves_the_line_where_it_is(float power)
    {
        var before = new PressureCurve(0.1f, 0.9f, power);
        for (var at = 0; at <= 100; at++)
        {
            // Near the start of a firm line there is no room under it, so the point goes further along.
            Assert.True(before.TryAddPoint(at / 100f, out var after, out _));
            Assert.True(after.IsValid);
            for (var step = 0; step <= 200; step++)
                Assert.Equal(before.Apply(step / 200f), after.Apply(step / 200f), Rounding);
        }
    }

    [Fact]
    public void A_point_added_anywhere_on_any_line_hardly_moves_it()
    {
        var random = new Random(Seed);
        var most = 0f;
        for (var i = 0; i < 2_000; i++)
        {
            // Points as people set them, a tenth of the picture apart or more.
            var curve = PressureCurve.Normal.WithPoints(
                [new(0.15f + (0.2f * random.NextSingle()), 0.1f + (0.3f * random.NextSingle())),
                 new(0.6f + (0.2f * random.NextSingle()), 0.5f + (0.4f * random.NextSingle()))]);
            Assert.True(curve.TryAddPoint(random.NextSingle(), out var added, out _));
            for (var step = 0; step <= 200; step++)
                most = Math.Max(most, Math.Abs(curve.Apply(step / 200f) - added.Apply(step / 200f)));
        }

        // About 4 of the picture's 144 units.
        Assert.InRange(most, 0, 0.03f);
    }

    [Fact]
    public void A_point_is_added_between_its_neighbours_and_says_which_one_it_is()
    {
        var curve = PressureCurve.Normal.WithPoints(SShape);

        Assert.True(curve.TryAddPoint(0.6f, out var added, out var index));

        Assert.Equal((2, 4), (index, added.Points?.Count));
        Assert.Equal(new CurvePoint(0.6f, curve.Apply(0.6f)), added.Points![2]);
        Assert.Equal(SShape[2], added.Points[3]);
    }

    [Theory]
    [InlineData(0, 0.04f, 0)]
    [InlineData(1, 0.96f, 3)]
    [InlineData(0.26f, 0.29f, 1)]
    public void A_point_added_too_near_another_keeps_its_distance(float along, float given, int at)
    {
        Assert.True(PressureCurve.Normal.WithPoints(SShape).TryAddPoint(along, out var added, out var index));

        Assert.Equal(at, index);
        Assert.Equal(given, added.Points![index].Along, Rounding);
        Assert.True(added.IsValid);
    }

    [Fact]
    public void No_point_is_added_to_six_or_where_there_is_no_room()
    {
        var full = PressureCurve.Normal.WithPoints(
            [new(0.1f, 0.1f), new(0.2f, 0.2f), new(0.3f, 0.3f), new(0.4f, 0.4f), new(0.5f, 0.5f), new(0.6f, 0.6f)]);
        Assert.False(full.TryAddPoint(0.8f, out var same, out _));
        Assert.Equal(full, same);

        var narrow = PressureCurve.Normal.WithPoints([new(0.4f, 0.4f), new(0.47f, 0.6f)]);
        Assert.False(narrow.TryAddPoint(0.43f, out _, out _));
        var flat = PressureCurve.Normal.WithPoints([new(0.4f, 0.4f), new(0.8f, 0.4015f)]);
        Assert.False(flat.TryAddPoint(0.6f, out _, out _));
    }

    [Fact]
    public void A_moved_point_stops_at_its_neighbours_whatever_is_asked()
    {
        var curve = PressureCurve.Normal.WithPoints(SShape);

        Assert.Equal(new CurvePoint(0.6f, 0.7f), curve.MovePoint(1, 0.6f, 0.7f).Points![1]);
        var high = curve.MovePoint(1, 5, 5);
        var low = curve.MovePoint(1, -5, -5);

        Assert.Equal(0.71f, high.Points![1].Along, Rounding);
        Assert.Equal(0.899f, high.Points[1].Up, Rounding);
        Assert.Equal(0.29f, low.Points![1].Along, Rounding);
        Assert.Equal(0.101f, low.Points[1].Up, Rounding);
        Assert.Equal((SShape[0], SShape[2]), (high.Points[0], high.Points[2]));
        Assert.True(high.IsValid && low.IsValid);
    }

    [Fact]
    public void However_points_are_added_moved_and_removed_the_curve_stays_valid()
    {
        var random = new Random(Seed);
        var curve = PressureCurve.Soft;
        var most = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var count = curve.Points?.Count ?? 0;
            most = Math.Max(most, count);
            switch (random.Next(8))
            {
                case 0:
                    _ = curve.TryAddPoint(random.NextSingle(), out curve, out _);
                    break;
                case 1 when count > 0 && random.Next(3) == 0:
                    curve = curve.RemovePoint(random.Next(count));
                    Assert.Equal(count - 1, curve.Points?.Count ?? 0);
                    break;
                case 2:
                    curve = curve with { Start = random.NextSingle() * PressureCurve.MaxStart };
                    break;
                default:
                    // Most of these are stopped by a neighbour, so points crowd together.
                    if (count > 0)
                    {
                        curve = curve.MovePoint(
                            random.Next(count), (random.NextSingle() * 3) - 1, (random.NextSingle() * 3) - 1);
                    }

                    break;
            }

            Assert.True(curve.IsValid, $"{curve}");
        }

        Assert.Equal(PressureCurve.MaxPoints, most);
    }

    [Fact]
    public void Without_its_last_point_the_line_is_the_one_it_began_as()
    {
        Assert.True(PressureCurve.Firm.TryAddPoint(0.5f, out var curve, out var index));
        curve = curve.MovePoint(index, 0.4f, 0.8f);
        Assert.NotEqual(PressureCurve.Firm, curve);

        Assert.Equal(PressureCurve.Firm, curve.RemovePoint(index));
    }

    [Fact]
    public void Moving_an_end_takes_the_points_along()
    {
        var curve = PressureCurve.Normal.WithPoints(SShape);

        var narrow = curve with { Start = 0.2f, End = 0.6f };

        Assert.True(narrow.IsValid);
        Assert.Equal(0.1f, narrow.Apply(0.3f), 0.0001f);
        Assert.Equal(0.5f, narrow.Apply(0.4f), 0.0001f);
        Assert.Equal(0.9f, narrow.Apply(0.5f), 0.0001f);
    }

    [Theory]
    [InlineData(0.5f, 0.5f, 0.4f, 0.6f)] // Sideways in the wrong order.
    [InlineData(0.4f, 0.6f, 0.5f, 0.5f)] // Harder would give less.
    [InlineData(0.4f, 0.4f, 0.43f, 0.6f)] // Too near sideways.
    [InlineData(0.4f, 0.4f, 0.6f, 0.4f)] // Level.
    [InlineData(0.03f, 0.4f, 0.6f, 0.6f)]
    [InlineData(0.4f, 0.4f, 0.97f, 0.6f)]
    [InlineData(0.4f, 0, 0.6f, 0.6f)]
    [InlineData(0.4f, 0.4f, 0.6f, 1)]
    [InlineData(-0.4f, 0.4f, 0.6f, 0.6f)]
    [InlineData(0.4f, 0.4f, 1.6f, 1.6f)]
    [InlineData(float.NaN, 0.4f, 0.6f, 0.6f)]
    [InlineData(0.4f, float.NaN, 0.6f, 0.6f)]
    [InlineData(0.4f, 0.4f, 0.6f, float.NaN)]
    [InlineData(0.4f, 0.4f, float.PositiveInfinity, 0.6f)]
    public void Points_that_are_no_curve_are_not_valid(float along1, float up1, float along2, float up2) =>
        Assert.False(PressureCurve.Normal.WithPoints([new(along1, up1), new(along2, up2)]).IsValid);

    [Fact]
    public void More_than_six_points_are_not_valid()
    {
        CurvePoint[] points = [.. Enumerable.Range(1, 7).Select(i => new CurvePoint(i / 8f, i / 8f))];

        Assert.False(PressureCurve.Normal.WithPoints(points).IsValid);
        Assert.True(PressureCurve.Normal.WithPoints(points.AsSpan(1)).IsValid);
    }

    [Fact]
    public void Curves_and_settings_with_the_same_points_are_equal_and_others_are_not()
    {
        var one = PressureCurve.Normal.WithPoints(SShape);
        var same = PressureCurve.Normal.WithPoints([.. SShape]);
        var other = same.MovePoint(1, 0.5f, 0.51f);

        Assert.Equal(one, same);
        Assert.True(one == same);
        Assert.Equal(one.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(one, other);
        Assert.NotEqual(one, one.RemovePoint(2));
        Assert.NotEqual(one, PressureCurve.Normal);
        Assert.Equal(PenSettings.Default with { Custom = one }, PenSettings.Default with { Custom = same });
        Assert.NotEqual(PenSettings.Default with { Custom = one }, PenSettings.Default with { Custom = other });
    }

    [Fact]
    public void No_points_are_the_same_as_none() =>
        Assert.Equal(PressureCurve.Soft, PressureCurve.Soft.WithPoints([]));

    [Fact]
    public void Points_do_not_change_when_the_array_they_came_from_does()
    {
        CurvePoint[] points = [new(0.5f, 0.7f)];
        var curve = PressureCurve.Normal.WithPoints(points);

        points[0] = new(0.5f, 0.1f);

        Assert.Equal(0.7f, curve.Apply(0.5f), Rounding);
        Assert.Equal(0.7f, curve.Points![0].Up);
    }

    // Up to six points anywhere they may be, on any bend and between any ends.
    private static PressureCurve AnyCurve(Random random)
    {
        var curve = new PressureCurve(
            random.NextSingle() * PressureCurve.MaxStart,
            PressureCurve.MinEnd + (random.NextSingle() * (1 - PressureCurve.MinEnd)),
            PressureCurve.MinPower + (random.NextSingle() * (PressureCurve.MaxPower - PressureCurve.MinPower)));
        Assert.True(curve.TryAddPoint(random.NextSingle(), out curve, out _));
        for (var i = 0; i < 20; i++)
        {
            _ = curve.TryAddPoint(random.NextSingle(), out curve, out _);
            curve = curve.MovePoint(random.Next(curve.Points!.Count), random.NextSingle(), random.NextSingle());
        }

        return curve;
    }
}
