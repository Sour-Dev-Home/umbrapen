using System.Windows;
using System.Windows.Media;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>The little pictures on the feel buttons, drawn with the curves the pen uses.</summary>
internal static class CurveDrawing
{
    // The size of the picture, and how many pieces make its line look round.
    private const double Width = 48;
    private const double Height = 32;
    private const int Pieces = 24;

    public static PointCollection Soft { get; } = Draw(PenFeel.Soft);

    public static PointCollection Normal { get; } = Draw(PenFeel.Normal);

    public static PointCollection Firm { get; } = Draw(PenFeel.Firm);

    // Force goes right and the pen's pressure goes up.
    private static PointCollection Draw(PenFeel feel)
    {
        // A straight line has no joints, which would show as bumps.
        var pieces = feel == PenFeel.Normal ? 1 : Pieces;
        var points = new PointCollection(pieces + 1);
        for (var i = 0; i <= pieces; i++)
        {
            var force = (float)i / pieces;
            points.Add(new Point(force * Width, (1 - PressureCurve.Apply(feel, force)) * Height));
        }

        points.Freeze();
        return points;
    }
}
