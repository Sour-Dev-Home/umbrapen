using System.Windows.Media;

namespace Umbrapen.App.Tests;

/// <summary>WCAG 2's contrast of two colours (https://www.w3.org/TR/WCAG22/#dfn-contrast-ratio).</summary>
internal static class Contrast
{
    public static double Ratio(Color text, Color behind)
    {
        var (one, other) = (Luminance(Over(behind, text)), Luminance(behind));
        return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
    }

    /// <summary>The colour that shows when the second lies on the first, which is solid.</summary>
    public static Color Over(Color below, Color above)
    {
        return Color.FromRgb(Mix(below.R, above.R), Mix(below.G, above.G), Mix(below.B, above.B));

        byte Mix(byte from, byte to) => (byte)Math.Round(from + ((to - from) * above.A / 255.0));
    }

    public static double Luminance(Color colour)
    {
        return (0.2126 * Linear(colour.R)) + (0.7152 * Linear(colour.G)) + (0.0722 * Linear(colour.B));

        static double Linear(byte part)
        {
            var value = part / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
