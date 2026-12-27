using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Umbrapen.App.Tests;

/// <summary>The look of every page: its themes, its contrast, and small windows with large text.</summary>
public sealed partial class WindowModelTests
{
    private const string FluentContrast =
        "pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.HC.xaml";

    // As Windows' "Night sky" and "Desert" set them, near enough: a dark and a light contrast theme.
    private static readonly Dictionary<string, (ResourceKey Key, string Colour)[]> ContrastThemes = new()
    {
        ["night"] =
        [
            (SystemColors.WindowColorKey, "#000000"), (SystemColors.WindowTextColorKey, "#FFFFFF"),
            (SystemColors.HighlightColorKey, "#D6B4FD"), (SystemColors.HighlightTextColorKey, "#2B2B2B"),
            (SystemColors.ControlColorKey, "#000000"), (SystemColors.ControlTextColorKey, "#FFEE32"),
            (SystemColors.GrayTextColorKey, "#A6A6A6"),
        ],
        ["desert"] =
        [
            (SystemColors.WindowColorKey, "#FFFAEF"), (SystemColors.WindowTextColorKey, "#3D3D3D"),
            (SystemColors.HighlightColorKey, "#903909"), (SystemColors.HighlightTextColorKey, "#FFF5E3"),
            (SystemColors.ControlColorKey, "#FFFAEF"), (SystemColors.ControlTextColorKey, "#202020"),
            (SystemColors.GrayTextColorKey, "#676767"),
        ],
    };

    // Each text colour with what it lies on, by the names in Tokens.xaml, and what lies between the two, or null.
    private static readonly (string Text, string Behind, string? Between)[] Pairs =
    [
        ("OnFieldBrush", "FieldBrush", null), ("OnFieldBrush", "FieldPausedBrush", null),
        ("OnFieldMainBrush", "FieldMainBrush", null), ("OnFieldMainLitBrush", "FieldMainLitBrush", null),
        ("OnFieldButtonBrush", "FieldBrush", "FieldButtonBrush"),
        ("OnFieldButtonBrush", "FieldPausedBrush", "FieldButtonBrush"),
        ("OnFieldButtonLitBrush", "FieldBrush", "FieldButtonLitBrush"),
        ("OnFieldButtonLitBrush", "FieldPausedBrush", "FieldButtonLitBrush"),
        ("InkBrush", "PaperBrush", null), ("QuietBrush", "PaperBrush", null), ("LinkBrush", "PaperBrush", null),
        ("OnAccentBrush", "AccentBrush", null), ("OnAccentLitBrush", "AccentLitBrush", null),
        ("OnPaperButtonBrush", "PaperBrush", "PaperButtonBrush"), ("OnPaperLitBrush", "PaperBrush", "PaperLitBrush"),
        ("ListBoxItemSelectedForegroundThemeBrush", "ListBoxItemSelectedBackgroundThemeBrush", null),
    ];

    // Lines and shapes that say something, which need 3:1.
    private static readonly (string Shape, string Behind)[] Shapes =
    [
        ("AccentBrush", "PaperBrush"), ("AccentBrush", "CurveCardBrush"), ("InkBrush", "CurveCardBrush"),
        ("ScrollBarThumbFill", "PaperBrush"),
    ];

    /// <summary>Takes the application into a theme: light, dark, or one of <see cref="ContrastThemes"/>.</summary>
    private static void Dress(string theme)
    {
        var resources = Application.Current.Resources;
        foreach (var (key, _) in ContrastThemes["night"])
            resources.Remove(key);
        var added = resources.MergedDictionaries.FirstOrDefault(
            d => d.MergedDictionaries.Any(inner => inner.Source?.ToString() == FluentContrast));
        if (added is not null)
            resources.MergedDictionaries.Remove(added);
#pragma warning disable WPF0001 // Setting the theme in code is experimental; the app itself only follows Windows.
        Application.Current.ThemeMode = theme == "dark" ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
        if (ContrastThemes.TryGetValue(theme, out var colours))
        {
            // As WPF does it in a contrast theme: its own dictionary for that, and Windows' colours.
            foreach (var (key, colour) in colours)
                resources[key] = ColorConverter.ConvertFromString(colour);
            // Where WPF puts its own, before ours, but inside another: WPF takes it out again when it sees it itself.
            var contrast = new ResourceDictionary();
            contrast.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(FluentContrast) });
            resources.MergedDictionaries.Insert(1, contrast);
        }

        Look.Refresh();
        Assert.True(
            Look.IsContrast == ContrastThemes.ContainsKey(theme),
            $"{theme}: {string.Join(", ", resources.MergedDictionaries.Select(d => d.Source?.ToString() ?? "-"))}");
    }

    /// <summary>
    /// Draws a page in every look and in little room, and checks what holds for all pages. Gives its texts in light.
    /// </summary>
    private static IReadOnlyList<string> DrawEverywhere(
        string name, Func<int, int, PageRenderer> page, bool hasHeadline = true)
    {
        IReadOnlyList<string> texts = [];
        foreach (var theme in new[] { "dark", "night", "desert", "light" })
        {
            Dress(theme);
            var renderer = page(384, 561);
            texts = renderer.Render($"{name}-{theme}");
            Assert.Equal(theme is "dark" or "night", renderer.IsDark);
            // One page at a time, with its one headline.
            Assert.Equal(hasHeadline ? 1 : 0, renderer.All<Headline>().Count());
            Fine(renderer, $"{name}, {theme}");
            renderer.LetGo();
        }

        // The smallest window. Then one on a monitor of 1920 x 1080 at 225 % scaling, whose taskbar leaves 432. And both
        // with Windows' text size at 225 %.
        foreach (var (size, width, height, textScale) in new[]
        {
            ("small", SmallWidth, SmallHeight, 1), ("low", 384, 393, 1), ("small-large-text", SmallWidth, SmallHeight, 2.25),
            ("low-large-text", 384, 393, 2.25),
        })
        {
            Look.ReadTextScale = () => textScale;
            Look.Refresh();
            var renderer = page(width, height);
            _ = renderer.Render($"{name}-{size}");
            Fine(renderer, $"{name}, {size}", mainOnly: textScale > 1);
            renderer.LetGo();
        }

        Look.ReadTextScale = () => 1;
        Look.Refresh();
        return texts;

        static void Fine(PageRenderer renderer, string where, bool mainOnly = false)
        {
            Assert.True(renderer.Unreadable() is [], $"{where}: {string.Join("; ", renderer.Unreadable())}");
            var misplaced = renderer.Misplaced(mainOnly);
            Assert.True(misplaced is [], $"{where}: {string.Join("; ", misplaced)}");
        }
    }

    /// <summary>Every text colour on what is behind it, also under the mouse, where no picture shows it.</summary>
    private static void TheTokensAreReadable()
    {
        foreach (var theme in new[] { "light", "dark", "night", "desert" })
        {
            Dress(theme);
            foreach (var (text, behind, between) in Pairs)
            {
                var ground = between is null ? Colour(behind) : Contrast.Over(Colour(behind), Colour(between));
                var ratio = Contrast.Ratio(Colour(text), ground);
                Assert.True(ratio >= 4.5, $"{theme}: {text} {Colour(text)} on {behind} {ground} has {ratio:F2}");
            }

            foreach (var (shape, behind) in Shapes)
                Assert.True(Contrast.Ratio(Colour(shape), Colour(behind)) >= 3, $"{theme}: {shape} on {behind}");
        }

        // The control: the measure itself, with the two ends of it.
        Assert.Equal(21, Contrast.Ratio(Colors.White, Colors.Black), 0.01);
        Assert.Equal(1, Contrast.Ratio(Colors.Gray, Colors.Gray), 0.01);
    }

    /// <summary>In a contrast theme nothing has a colour of ours, and there is no pencil.</summary>
    private static void AContrastThemeKeepsWindowsColours()
    {
        var resources = Application.Current.Resources;
        var ours = ((ResourceDictionary)resources["LightLook"]).Keys.Cast<string>().ToList();
        var fluent = new ResourceDictionary { Source = new Uri(FluentContrast) };
        Assert.True(ours.Count > 30);
        foreach (var (theme, colours) in ContrastThemes)
        {
            Dress(theme);
            Assert.True(Look.IsContrast);
            var windows = colours.Select(c => (Color)ColorConverter.ConvertFromString(c.Colour)).ToHashSet();
            var look = (ResourceDictionary)resources["ContrastLook"];
            foreach (var name in ours)
            {
                // What isn't replaced is the Fluent theme's own, from its dictionary for contrast themes.
                if (!look.Contains(name))
                    Assert.True(fluent.Contains(name), $"{name} would be missing");
                else if (name.StartsWith("Pencil", StringComparison.Ordinal) || name.StartsWith("Paused", StringComparison.Ordinal))
                    Assert.Equal(0, Colour(name).A);
                else
                    Assert.True(windows.Contains(Colour(name)), $"{theme}: {name} is {Colour(name)}");
            }
        }

        Dress("light");
        Assert.False(Look.IsContrast);
    }

    /// <summary>A page that is open when Windows changes its theme gets the new colours by itself.</summary>
    private static void AnOpenPageFollowsTheTheme()
    {
        Dress("light");
        var page = new Border();
        // In a window of the application, as WPF tells only those of a change. It is never shown.
        var window = new Window { Content = page };
        Look.Follow(window);
        page.SetResourceReference(Border.BackgroundProperty, "PaperBrush");
        var light = Colour("PaperBrush");
        Assert.Equal(light, ((SolidColorBrush)page.Background).Color);

#pragma warning disable WPF0001 // As above. Nothing here calls Look.
        Application.Current.ThemeMode = System.Windows.ThemeMode.Dark;
#pragma warning restore WPF0001

        Assert.NotEqual(light, Colour("PaperBrush"));
        Assert.Equal(Colour("PaperBrush"), ((SolidColorBrush)page.Background).Color);
        window.Close();
        Dress("light");
    }

    private static void TheTextGrowsWithWindowsTextSize()
    {
        var resources = Application.Current.Resources;
        foreach (var (asked, text, headline) in new[] { (1, 16, 36), (1.5, 24, 43.2), (2.25, 36, 43.2), (9, 36, 43.2) })
        {
            Look.ReadTextScale = () => asked;
            Look.Refresh();
            Assert.Equal(text, (double)resources["TextSize"], 0.01);
            Assert.Equal(headline, (double)resources["HeadlineSize"], 0.01);
        }

        Look.ReadTextScale = () => 1;
        Look.Refresh();
    }

    /// <summary>The headline's font is in the program, and is the one that is drawn.</summary>
    private static void TheHeadlinesHaveTheirFont()
    {
        var face = new Typeface(
            (FontFamily)Application.Current.Resources["HeadlineFont"], FontStyles.Normal, FontWeights.Bold,
            FontStretches.Normal);

        Assert.True(face.TryGetGlyphTypeface(out var glyphs));
        Assert.Contains("Gabarito", glyphs.FamilyNames.Values);
        Assert.False(face.IsBoldSimulated);
    }

    /// <summary>Which part gives way when there is little room, and which takes it when there is much.</summary>
    private static void ThePartsShareTheRoom()
    {
        var panel = new FitPanel();
        var (top, words, buttons, rows) = (Part(0), Part(200), Part(60), Part(150));
        FitPanel.SetFills(top, true);
        FitPanel.SetTurn(rows, 1);
        FitPanel.SetLeast(rows, 50);
        FitPanel.SetTurn(words, 2);
        FitPanel.SetLeast(words, 90);

        Assert.Equal([90, 200, 60, 150], HeightsAt(500));
        Assert.Equal([0, 200, 60, 90], HeightsAt(350));
        Assert.Equal([0, 150, 60, 50], HeightsAt(260));
        Assert.Equal([0, 90, 60, 50], HeightsAt(100));

        // Inside a scroll viewer: into the room it names, and no less than the parts need.
        panel.Room = 260;
        panel.Measure(new Size(100, double.PositiveInfinity));
        Assert.Equal(260, panel.DesiredSize.Height);
        panel.Room = 100;
        panel.Measure(new Size(100, double.PositiveInfinity));
        Assert.Equal(200, panel.DesiredSize.Height);

        FrameworkElement Part(double height)
        {
            // The theme gives an empty scroll viewer a height.
            FrameworkElement part = height == 0
                ? new Border() : new ScrollViewer { Content = new Border { Height = height } };
            panel.Children.Add(part);
            return part;
        }

        double[] HeightsAt(double room)
        {
            panel.Measure(new Size(100, room));
            panel.Arrange(new Rect(0, 0, 100, room));
            return [.. new[] { top, words, buttons, rows }.Select(p => p.ActualHeight)];
        }
    }

    private static void APageLetGoIsNotJudged()
    {
        var page = new PageRenderer(new TextBlock { Text = "Words" });
        Assert.Equal("Words", Assert.Single(page.All<TextBlock>()).Text);
        page.LetGo();
        Assert.Throws<ObjectDisposedException>(() => page.Render("let-go"));
        Assert.Throws<ObjectDisposedException>(page.All<TextBlock>);
        Assert.Throws<ObjectDisposedException>(page.Unreadable);
        Assert.Throws<ObjectDisposedException>(() => page.Misplaced());
    }

    private void TheLook()
    {
        Look.ReadTextScale = () => 1;
        APageLetGoIsNotJudged();
        TheTokensAreReadable();
        AContrastThemeKeepsWindowsColours();
        AnOpenPageFollowsTheTheme();
        TheTextGrowsWithWindowsTextSize();
        TheHeadlinesHaveTheirFont();
        ThePartsShareTheRoom();
        TheWindowFitsALowMonitor(_window);
    }

    private static void TheWindowFitsALowMonitor(WindowModel model)
    {
        var window = new MainWindow(model);
        // 1920 x 1080 at 225 %, less a taskbar of 48.
        window.FitInto(new Size(1920 / 2.25, 432));
        Assert.Equal((360, 432, 400, 432), (window.MinWidth, window.MinHeight, window.Width, window.Height));
        window.FitInto(new Size(1920, 1032));
        Assert.Equal(400, window.Width);
        window.IsQuitting = true;
        window.Close();
    }

    private static Color Colour(string brush) => ((SolidColorBrush)Application.Current.Resources[brush]).Color;
}
