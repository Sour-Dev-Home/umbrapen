using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using QRCoder;

namespace Umbrapen.App;

/// <summary>Draws a text as a QR code, black on white in every theme, because some cameras can't read the reverse.</summary>
public sealed class QrImage : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text ? Draw(text) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    internal static DrawingImage Draw(string text)
    {
        using var code = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        // The rows include the white margin that readers need.
        var rows = code.ModuleMatrix;
        var dark = new StreamGeometry();
        using (var path = dark.Open())
        {
            for (var y = 0; y < rows.Count; y++)
            {
                for (var x = 0; x < rows.Count; x++)
                {
                    if (rows[y][x])
                        AddSquare(path, x, y);
                }
            }
        }

        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(
            Brushes.White, null, new RectangleGeometry(new Rect(0, 0, rows.Count, rows.Count))));
        drawing.Children.Add(new GeometryDrawing(Brushes.Black, null, dark));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static void AddSquare(StreamGeometryContext path, int x, int y)
    {
        path.BeginFigure(new Point(x, y), isFilled: true, isClosed: true);
        path.LineTo(new Point(x + 1, y), isStroked: false, isSmoothJoin: false);
        path.LineTo(new Point(x + 1, y + 1), isStroked: false, isSmoothJoin: false);
        path.LineTo(new Point(x, y + 1), isStroked: false, isSmoothJoin: false);
    }
}
