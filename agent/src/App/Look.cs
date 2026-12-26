using System.IO;
using System.Security;
using System.Windows;
using Microsoft.Win32;

namespace Umbrapen.App;

/// <summary>
/// Puts the window's own colours over the Fluent theme's, for the theme that WPF has chosen: light, dark, or a contrast
/// theme, which keeps Windows' colours. And the text sizes for Windows' "Text size". Used by the window's thread only.
/// </summary>
internal static class Look
{
    public const double MostTextScale = 2.25;

    // Where Windows keeps "Text size" (Settings, Accessibility), 100 to 225 [NEEDS VERIFICATION]: the documented way is
    // UISettings.TextScaleFactor, which needs another target framework.
    private const string TextSizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Accessibility";
    private const string TextSizeValue = "TextScaleFactor";

    // Any brush of the Fluent theme that Tokens.xaml doesn't replace: it is another one after a change of theme.
    private const string WatchedBrush = "SystemFillColorCautionBrush";

    // Windows' colours in a contrast theme. Each such theme has others, and the user can change every one.
    private static readonly ResourceKey[] WindowsColours =
    [
        SystemColors.WindowColorKey, SystemColors.WindowTextColorKey, SystemColors.HighlightColorKey,
        SystemColors.HighlightTextColorKey, SystemColors.ControlColorKey, SystemColors.ControlTextColorKey,
        SystemColors.GrayTextColorKey,
    ];

    private static readonly DependencyProperty WatchedProperty = Watched("Watched");
    private static readonly DependencyProperty[] WatchedColours =
        [.. WindowsColours.Select((_, at) => Watched($"WatchedColour{at}"))];

    private static ResourceDictionary? _added;
    private static (string Name, double TextScale, string Colours) _shown;

    /// <summary>How much larger the user wants text, 1 to <see cref="MostTextScale"/>. A test sets it.</summary>
    internal static Func<double> ReadTextScale { get; set; } = FromWindows;

    /// <summary>Whether a contrast theme is on.</summary>
    public static bool IsContrast => _shown.Name == "ContrastLook";

    /// <summary>From now on the application's look follows the theme, as long as this window or page lives.</summary>
    public static void Follow(FrameworkElement page)
    {
        Refresh();
        page.SetResourceReference(WatchedProperty, WatchedBrush);
        foreach (var (colour, key) in WatchedColours.Zip(WindowsColours))
            page.SetResourceReference(colour, key);
    }

    /// <summary>Catches up with the theme and the text size.</summary>
    public static void Refresh()
    {
        var resources = Application.Current.Resources;
        var theme = NameOf(resources) ?? "LightLook";
        var colours = theme == "ContrastLook"
            ? string.Join(' ', WindowsColours.Select(Application.Current.FindResource)) : "";
        var look = (Name: theme, TextScale: Math.Clamp(ReadTextScale(), 1, MostTextScale), Colours: colours);
        if (look == _shown && _added is not null && resources.MergedDictionaries.Contains(_added))
            return;
        var next = new ResourceDictionary();
        // Loaded anew each time: a brush in a dictionary keeps the first colour that it found for a key.
        var tokens = new ResourceDictionary { Source = new Uri("/Umbrapen;component/Tokens.xaml", UriKind.Relative) };
        next.MergedDictionaries.Add((ResourceDictionary)tokens[look.Name]);
        Scale("TextSizes", look.TextScale);
        Scale("HeadlineSizes", Math.Min(look.TextScale, (double)resources["HeadlineMostGrowth"]));
        var before = _added;
        (_added, _shown) = (next, look);
        // The new one first, so that no colour is missing in between.
        resources.MergedDictionaries.Add(next);
        if (before is not null)
            resources.MergedDictionaries.Remove(before);

        void Scale(string sizes, double by)
        {
            var from = (ResourceDictionary)resources[sizes];
            foreach (var name in from.Keys)
                next[name] = (double)from[name] * by;
        }
    }

    private static DependencyProperty Watched(string name) => DependencyProperty.RegisterAttached(
        name, typeof(object), typeof(Look), new PropertyMetadata(null, (_, _) => Refresh()));

    // The last one counts, as it does for WPF.
    private static string? NameOf(ResourceDictionary resources)
    {
        string? name = null;
        foreach (var dictionary in resources.MergedDictionaries)
        {
            var source = dictionary.Source?.ToString() ?? "";
            name = source.EndsWith("Fluent.HC.xaml", StringComparison.Ordinal) ? "ContrastLook"
                : source.EndsWith("Fluent.Dark.xaml", StringComparison.Ordinal) ? "DarkLook"
                : source.EndsWith("Fluent.Light.xaml", StringComparison.Ordinal) ? "LightLook"
                // The one that follows Windows holds the light or the dark one.
                : NameOf(dictionary) ?? name;
        }

        return name;
    }

    private static double FromWindows()
    {
        try
        {
            return Registry.GetValue(TextSizeKey, TextSizeValue, null) is int percent ? percent / 100.0 : 1;
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException)
        {
            return 1;
        }
    }
}
