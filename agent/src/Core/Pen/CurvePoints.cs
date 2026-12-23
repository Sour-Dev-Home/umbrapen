using System.Globalization;

namespace Umbrapen.Core.Pen;

/// <summary>
/// The points on a pressure curve and the smooth line through them. It never changes, so that the pen's thread can read
/// it while the user makes another. Equal when the points are equal, unlike an array.
/// </summary>
/// <remarks>
/// The line is a monotone cubic (Fritsch and Butland 1984, see CREDITS.md): it rises between points that rise, and
/// never goes beyond either. It isn't drawn over the pressure but over the curve's power of it. Points that lie on that
/// curve then make a straight line here, so they leave it exactly as it was, also where it starts too steeply for a
/// cubic to follow.
/// </remarks>
public sealed class CurvePoints : IEquatable<CurvePoints>
{
    private readonly CurvePoint[] _points;
    private readonly Piece[] _pieces;

    internal CurvePoints(ReadOnlySpan<CurvePoint> points, float power)
    {
        _points = points.ToArray();
        _pieces = Join(_points, power);
    }

    public int Count => _points.Length;

    public CurvePoint this[int index] => _points[index];

    public ReadOnlySpan<CurvePoint> AsSpan() => _points;

    public bool Equals(CurvePoints? other) => other is not null && _points.AsSpan().SequenceEqual(other._points);

    public override bool Equals(object? obj) => Equals(obj as CurvePoints);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var point in _points)
            hash.Add(point);
        return hash.ToHashCode();
    }

    public override string ToString() =>
        string.Join(' ', _points.Select(p => string.Create(CultureInfo.InvariantCulture, $"({p.Along}, {p.Up})")));

    /// <summary>What the points make of the power's output. For points that <see cref="AreValid"/> says are.</summary>
    internal float Apply(float bent)
    {
        // At most seven pieces, and nothing is allocated: this runs for every sample.
        var i = _pieces.Length - 1;
        while (i > 0 && bent < _pieces[i].From)
            i--;
        ref readonly var piece = ref _pieces[i];
        var x = bent - piece.From;
        // Held between its ends, because rounding could put it just beyond.
        return (float)Math.Clamp(
            piece.Low + (x * (piece.Slope + (x * (piece.Square + (x * piece.Cube))))), piece.Low, piece.High);
    }

    /// <summary>Whether there are few enough, in order and far enough apart. False for NaN and infinity.</summary>
    internal bool AreValid()
    {
        // Sums of the distances are off by a few millionths.
        const float Slack = 0.00001f;
        if (Count is 0 or > PressureCurve.MaxPoints)
            return false;
        var last = default(CurvePoint);
        for (var i = 0; i <= Count; i++)
        {
            var next = i < Count ? _points[i] : new CurvePoint(1, 1);
            // Written so that NaN is refused.
            if (!(next.Along - last.Along >= PressureCurve.MinAlong - Slack
                && next.Up - last.Up >= PressureCurve.MinUp - Slack))
            {
                return false;
            }

            last = next;
        }

        return true;
    }

    private static Piece[] Join(CurvePoint[] points, float power)
    {
        CurvePoint[] knots = [default, .. points, new(1, 1)];
        var from = Array.ConvertAll(knots, k => (double)MathF.Pow(k.Along, power));
        var widths = new double[knots.Length - 1];
        var rises = new double[widths.Length];
        for (var i = 0; i < widths.Length; i++)
        {
            widths[i] = from[i + 1] - from[i];
            rises[i] = ((double)knots[i + 1].Up - knots[i].Up) / widths[i];
        }

        var slopes = Slopes(rises);
        var pieces = new Piece[widths.Length];
        for (var i = 0; i < pieces.Length; i++)
        {
            pieces[i] = new Piece(
                from[i], knots[i].Up, knots[i + 1].Up, slopes[i],
                ((3 * rises[i]) - (2 * slopes[i]) - slopes[i + 1]) / widths[i],
                (slopes[i] + slopes[i + 1] - (2 * rises[i])) / (widths[i] * widths[i]));
        }

        return pieces;
    }

    // How steep the line is at each knot: the harmonic mean of how much it rises before and after. That is under twice
    // either, and Fritsch and Carlson show that a cubic never falls while its slopes are at most three times its rise.
    // Of the means tried, this one moved the rest of the line least when a point is added.
    private static double[] Slopes(double[] rises)
    {
        // There is a point, so there are two pieces or more.
        var slopes = new double[rises.Length + 1];
        for (var i = 1; i < rises.Length; i++)
            slopes[i] = 2 * rises[i - 1] * rises[i] / (rises[i - 1] + rises[i]);
        slopes[0] = (2 * rises[0]) - slopes[1];
        slopes[^1] = (2 * rises[^1]) - slopes[^2];
        return slopes;
    }

    // One cubic, from one knot to the next.
    private readonly record struct Piece(double From, double Low, double High, double Slope, double Square, double Cube);
}
