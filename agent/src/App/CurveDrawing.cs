using System.Windows;
using System.Windows.Media;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>Draws pressure curves, with the numbers the pen uses. Force goes right and the pen's pressure goes up.</summary>
internal static class CurveDrawing
{
    // The size of the picture on a feel button, and how many pieces make a line look round.
    private const double Width = 48;
    private const double Height = 32;
    private const int Pieces = 24;

    public static PointCollection Soft { get; } = Points(PressureCurve.Soft);

    public static PointCollection Normal { get; } = Points(PressureCurve.Normal);

    public static PointCollection Firm { get; } = Points(PressureCurve.Firm);

    /// <summary>The line for a feel button, or for a picture of another size.</summary>
    public static PointCollection Points(PressureCurve curve, double width = Width, double height = Height)
    {
        // A straight line has no joints, which would show as bumps.
        var pieces = curve.Power == 1 ? 1 : Pieces;
        var points = new PointCollection(pieces + 3);
        if (curve.Start > 0)
            points.Add(new Point(0, height));
        for (var i = 0; i <= pieces; i++)
        {
            // Closer together at the start, where a soft curve rises most.
            var along = (float)(i * i) / (pieces * pieces);
            points.Add(At(i == pieces ? curve.End : curve.Start + (along * (curve.End - curve.Start))));
        }

        if (curve.End < 1)
            points.Add(At(1));
        points.Freeze();
        return points;

        Point At(float force) => new(force * width, (1 - curve.Apply(force)) * height);
    }
}
