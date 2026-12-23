using System.Windows;
using System.Windows.Media;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>Draws pressure curves, with the numbers the pen uses. Force goes right and the pen's pressure goes up.</summary>
internal static class CurveDrawing
{
    // The size of the picture on a feel button, and how many pieces make a line look round. The user's points can bend
    // it anywhere, and more than once.
    private const double Width = 48;
    private const double Height = 32;
    private const int Pieces = 24;
    private const int PiecesWithPoints = 72;

    public static PointCollection Soft { get; } = Points(PressureCurve.Soft);

    public static PointCollection Normal { get; } = Points(PressureCurve.Normal);

    public static PointCollection Firm { get; } = Points(PressureCurve.Firm);

    /// <summary>The line for a feel button, or for a picture of another size.</summary>
    public static PointCollection Points(PressureCurve curve, double width = Width, double height = Height)
    {
        // A straight line has no joints, which would show as bumps.
        var pieces = curve.Points is not null ? PiecesWithPoints : curve.Power == 1 ? 1 : Pieces;
        var line = Line(curve, pieces).AsSpan();
        // Without a flat piece at an end, its corner is there twice.
        line = line[(curve.Start > 0 ? 0 : 1)..(curve.End < 1 ? line.Length : line.Length - 1)];
        var points = new PointCollection(line.Length);
        foreach (var point in line)
            points.Add(new Point(point.X * width, point.Y * height));
        points.Freeze();
        return points;
    }

    /// <summary>
    /// The line in a picture that is 1 wide and 1 high, with as many corners for one curve as for any other, so that one
    /// can turn into the other.
    /// </summary>
    public static Point[] Line(PressureCurve curve, int pieces = PiecesWithPoints)
    {
        var line = new Point[pieces + 3];
        line[0] = new Point(0, 1);
        for (var i = 0; i <= pieces; i++)
        {
            // Closer together at the start, where a soft curve rises most.
            var along = (float)(i * i) / (pieces * pieces);
            line[i + 1] = Place(curve, i == pieces ? curve.End : curve.Start + (along * (curve.End - curve.Start)));
        }

        line[^1] = Place(curve, 1);
        return line;
    }

    /// <summary>Where a press of this force is on the line, in the same picture.</summary>
    public static Point Place(PressureCurve curve, float force) => new(force, 1 - curve.Apply(force));
}
