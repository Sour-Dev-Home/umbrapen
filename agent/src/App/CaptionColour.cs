using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>
/// Gives Windows' own title bar the colour of the page below it, from Windows 11 on
/// (docs/raw-sources/windows-caption-colour-and-contrast.md). An older Windows refuses and keeps its own colours. The
/// title bar stays Windows' own, with its buttons and snapping, and in a contrast theme with its colours too.
/// </summary>
internal static partial class CaptionColour
{
    // dwmapi.h
    private const uint Caption = 35; // DWMWA_CAPTION_COLOR
    private const uint Text = 36; // DWMWA_TEXT_COLOR
    private const uint WindowsOwn = 0xFFFFFFFF; // DWMWA_COLOR_DEFAULT

    private static readonly DependencyProperty GroundProperty = Of("Ground");
    private static readonly DependencyProperty InkProperty = Of("Ink");

    /// <summary>From now on the title bar has the background and the text colour of this part.</summary>
    public static void Follow(Window window, Border ground)
    {
        window.SourceInitialized += (_, _) => Recolour(window);
        window.SetBinding(GroundProperty, new Binding { Source = ground, Path = new PropertyPath(Border.BackgroundProperty) });
        window.SetBinding(
            InkProperty, new Binding { Source = ground, Path = new PropertyPath(TextElement.ForegroundProperty) });
    }

    /// <summary>Null gives Windows its own colours back.</summary>
    /// <returns>Whether Windows took both.</returns>
    internal static bool TrySet(nint window, Color? caption, Color? text) =>
        TrySet(window, Caption, caption) & TrySet(window, Text, text);

    /// <summary>A COLORREF, 0x00BBGGRR (wingdi.h).</summary>
    internal static uint ValueOf(Color? colour) =>
        colour is { } c ? (uint)(c.R | (c.G << 8) | (c.B << 16)) : WindowsOwn;

    private static void Recolour(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != 0)
            _ = TrySet(handle, ColourOf(GroundProperty), ColourOf(InkProperty));

        Color? ColourOf(DependencyProperty brush) =>
            Look.IsContrast ? null : (window.GetValue(brush) as SolidColorBrush)?.Color;
    }

    private static bool TrySet(nint window, uint attribute, Color? colour)
    {
        var value = ValueOf(colour);
        return DwmSetWindowAttribute(window, attribute, in value, sizeof(uint)) >= 0;
    }

    private static DependencyProperty Of(string name) => DependencyProperty.RegisterAttached(
        name, typeof(Brush), typeof(CaptionColour), new PropertyMetadata(null, (window, _) => Recolour((Window)window)));

    [LibraryImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int DwmSetWindowAttribute(nint window, uint attribute, in uint value, uint size);
}
