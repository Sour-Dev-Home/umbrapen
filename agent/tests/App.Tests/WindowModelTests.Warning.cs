using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>
/// A yes waits until the end of the question's warning was in view. Part of the one test that has the WPF application.
/// </summary>
public sealed partial class WindowModelTests
{
    private const string ScrollDown = "Scroll down to read the warning first.";
    private const string ScrollUp = "Scroll up to read the warning first.";

    // Names whose letters stand higher or lower than Latin ones: Tibetan, Urdu, Thai, Burmese, and marks upon marks.
    private static readonly string[] TallNames =
    [
        "\u0F56\u0F66\u0F92\u0FB2\u0F74\u0F56\u0F66\u0F0B\u0F67\u0FB1\u0F74\u0F42\u0F66\u0F0B\u0F56\u0F66\u0F92\u0FB2",
        "\u0645\u06CC\u0631\u0627 \u0622\u0626\u06CC \u067E\u06CC\u0688 \u06C1\u06D2 \u062C\u0646\u0627\u0628",
        "\u0E1B\u0E35\u0E48\u0E19\u0E35\u0E49\u0E17\u0E35\u0E48\u0E1B\u0E39\u0E48\u0E0D\u0E39\u0E49\u0E1B\u0E35\u0E48",
        "\u1000\u103C\u1031\u102C\u1004\u103A\u1019\u103C\u103D\u103E\u1030\u1038\u1000\u1039\u1000\u102F",
        "A\u030A\u0301 E\u0302\u0301 O\u0302\u0309 \u1EA8 \u1EC2 \u1ED4 iPad",
        // Cut, with a tall first line.
        "\u0F56\u0F66\u0F92\u0FB2\u0F74 WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW",
    ];

    private static readonly (double TextScale, int Height)[] Rooms =
        [(1, 670), (1, 500), (1.5, 670), (1.5, 500), (LargestText, 670), (LargestText, 500)];

    private static IEnumerable<(string Name, Action<WindowModelTests> Check)> NamesAndRooms()
    {
        foreach (var name in TallNames)
            yield return ($"tall {name}", t => t.TallLettersAreNotCut(name));
        foreach (var (textScale, height) in Rooms)
        {
            yield return ($"warning, {textScale}, {height}", t => t.AYesWaitsForTheWarning(false, textScale, height));
            yield return ($"pairing, {textScale}, {height}", t => t.AYesWaitsForTheWarning(true, textScale, height));
        }
    }

    // Most tests have no page on a screen that could say what is in view, so this says it for them.
    private bool _looksForThePage = true;

    private void OnlyThePageLooks() => _looksForThePage = false;

    private void LookForThePage()
    {
        if (_looksForThePage)
            _window.WarningLooked(WarningPlace.InView);
    }

    /// <summary>In the room of a monitor of 1080 lines at 150 % scaling, and in less.</summary>
    private void AYesWaitsForTheWarning(bool isPairing, double textScale, int height) => WithText(textScale, () =>
    {
        OnlyThePageLooks();
        // First, or the window has no page for it.
        Ask(isPairing);
        var page = new PageRenderer(_window, SmallWidth, height);
        using var root = page.InHiddenWindow();
        var name = $"warning-{(isPairing ? "pairing" : "mirror")}-{height}-{textScale * 100:F0}";
        _ = page.Render(name);
        Wait(page, name);
        var (yes, warning, words) = Parts(page, isPairing);

        // Named here, so that the test doesn't believe what the page says about itself.
        var fits = textScale == 1 || (textScale == 1.5 && height == 670) || (isPairing && (textScale == 1.5 || height == 670));
        Assert.True(
            fits == yes.IsEnabled && fits == page.BottomOf(warning) <= page.BottomOf(words) + 0.5,
            $"{yes.IsEnabled}, {page.BottomOf(warning)} of {page.BottomOf(words)}");
        Assert.Equal(fits ? [] : [ScrollDown], Hints(page));
        if (fits)
            return;

        // A click that comes past the button counts as little.
        SayYes(isPairing);
        Assert.Equal(isPairing ? WindowPage.Question : WindowPage.MirrorQuestion, _window.Page);

        // Only the upper part of its last line.
        words.ScrollToVerticalOffset(page.BottomOf(warning) - page.BottomOf(words) - 8);
        _ = page.Render(name);
        Assert.InRange(page.BottomOf(warning) - page.BottomOf(words), 4, 12);
        Assert.False(yes.IsEnabled);
        Assert.Equal([ScrollDown], Hints(page));

        words.ScrollToVerticalOffset(words.VerticalOffset + 9);
        _ = page.Render($"{name}-read");
        Assert.True(yes.IsEnabled);
        Assert.Empty(Hints(page));
        words.ScrollToTop();
        _ = page.Render(name);
        Assert.True(yes.IsEnabled);
    });

    /// <summary>Also in the lowest window with the largest text, however somebody scrolls.</summary>
    private void NobodyIsStuckAtTheWarning(bool isPairing) => WithLargestText(() =>
    {
        OnlyThePageLooks();
        // First, or the window has no page for it.
        Ask(isPairing);
        _window.GoHome();
        var page = new PageRenderer(_window, 384, 393);
        using var root = page.InHiddenWindow();
        var ways = new (string Name, Action<Button, ScrollViewer> Step)[]
        {
            // The focus is on the button that says no.
            ("Page Down", (no, _) => Press(root, no, Key.PageDown)),
            ("arrow", (_, words) => Press(root, words, Key.Down)),
            ("wheel", (_, words) => words.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
            })),
            ("screen reader", (_, words) => ((IScrollProvider)new ScrollViewerAutomationPeer(words)).Scroll(
                ScrollAmount.NoAmount, ScrollAmount.SmallIncrement)),
        };
        foreach (var (way, step) in ways)
        {
            // The PC answers a new iPad only so often. A connected one would be lost meanwhile.
            if (isPairing)
                _world.NowMicros += 60_000 * World.Ms;
            Ask(isPairing);
            _ = page.Render("warning-ways");
            Wait(page, "warning-ways");
            var (yes, _, words) = Parts(page, isPairing);
            Assert.False(yes.IsEnabled, $"{way}: open from the start");
            // Tab gets there, and a finger can drag it.
            Assert.Equal(
                (true, true, PanningMode.VerticalOnly), (words.Focusable, words.IsTabStop, words.PanningMode));
            for (var i = 0; i < 100 && !yes.IsEnabled; i++)
            {
                step(page.All<Button>().Single(b => b.Content is "Cancel" or "Deny"), words);
                _ = page.Render("warning-ways");
            }

            Assert.True(yes.IsEnabled, $"{way}: stuck at {words.VerticalOffset} of {words.ScrollableHeight}, {_window.Page}");
            Assert.Empty(Hints(page));
            _window.GoHome();
        }
    });

    /// <summary>The hint is drawn in a low window, light and dark, and can be read there. A screen reader hears it.</summary>
    private void TheHintCanBeReadAndHeard(bool isPairing) => WithText(1.5, () =>
    {
        OnlyThePageLooks();
        Ask(isPairing);
        try
        {
            foreach (var theme in (string[])["dark", "light"])
            {
                Dress(theme);
                var page = new PageRenderer(_window, 384, 393);
                using var root = page.InHiddenWindow();
                _ = page.Render("warning-low");
                Wait(page, $"warning-low-{(isPairing ? "pairing" : "mirror")}-{theme}");
                Assert.Equal([ScrollDown], Hints(page));
                Assert.Empty(page.Unreadable());
                Assert.Empty(page.Misplaced());
                var hint = Assert.Single(page.All<NewsText>(), t => t.Text == ScrollDown);
                Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hint));
                page.LetGo();
            }
        }
        finally
        {
            Dress("light");
        }
    });

    /// <summary>Whoever jumped over it is sent back, and Page Up stops there.</summary>
    private void WhoeverPassedTheWarningIsSentBack() => WithLargestText(() =>
    {
        OnlyThePageLooks();
        Ask(isPairing: false);
        var page = new PageRenderer(_window, 384, 393);
        using var root = page.InHiddenWindow();
        _ = page.Render("warning-passed");
        Wait(page, "warning-passed");
        var (yes, warning, words) = Parts(page, isPairing: false);

        words.ScrollToVerticalOffset(words.ScrollableHeight);
        _ = page.Render("warning-passed");
        Assert.True(page.BottomOf(warning) < page.RectOf(words).Top);
        Assert.False(yes.IsEnabled);
        Assert.Equal([ScrollUp], Hints(page));
        for (var i = 0; i < 20 && !yes.IsEnabled; i++)
        {
            Press(root, page.Named("Cancel"), Key.PageUp);
            _ = page.Render("warning-passed");
        }

        Assert.True(yes.IsEnabled);
    });

    /// <summary>What was read before counts for that question alone. More room or smaller words can end the wait.</summary>
    private void TheNextQuestionStartsAgain() => WithLargestText(() =>
    {
        OnlyThePageLooks();
        Ask(isPairing: false);
        var page = new PageRenderer(_window, SmallWidth, 500);
        using var root = page.InHiddenWindow();
        _ = page.Render("warning-next");
        var (yes, warning, words) = Parts(page, isPairing: false);
        // Not at once: the window may still grow for it.
        Assert.Empty(Hints(page));
        Wait(page, "warning-next");
        words.ScrollToVerticalOffset(words.ScrollableHeight / 2);
        _ = page.Render("warning-next");
        for (var i = 0; i < 100 && !yes.IsEnabled; i++)
        {
            Press(root, words, Hints(page) is [ScrollUp] ? Key.Up : Key.Down);
            _ = page.Render("warning-next");
        }

        Assert.True(yes.IsEnabled, $"at {words.VerticalOffset} of {words.ScrollableHeight}, {_window.ScrollHint}");

        // No picture in between: the words were still scrolled when it was asked.
        _window.GoHome();
        _window.AskToMirror();
        _ = page.Render("warning-next");
        Assert.Equal(0, words.VerticalOffset);
        Wait(page, "warning-next");
        Assert.False(yes.IsEnabled);
        Assert.Equal([ScrollDown], Hints(page));

        ((Border)root.RootVisual).Height = 1100;
        _ = page.Render("warning-next");
        Assert.True(yes.IsEnabled, "a taller window");
        ((Border)root.RootVisual).Height = 500;
        _ = page.Render("warning-next");
        Assert.True(yes.IsEnabled);
        _window.GoHome();

        _window.AskToMirror();
        _ = page.Render("warning-next");
        Wait(page, "warning-next");
        Assert.False(yes.IsEnabled);
        // On the page itself: only a real window hears of a change in the application. Small, as the headline stays large.
        ((Border)root.RootVisual).Resources["TextSize"] = 12.0;
        _ = page.Render("warning-next");
        Assert.True(yes.IsEnabled, FormattableString.Invariant(
            $"smaller text: {_window.Page}, {_window.ScrollHint}, {words.VerticalOffset}, {page.BottomOf(warning)} of {page.BottomOf(words)}"));
    });

    /// <summary>In view from the start, it still takes the two seconds, and a warning that nobody drew isn't read.</summary>
    private void TheTwoSecondsStay()
    {
        OnlyThePageLooks();
        Ask(isPairing: false);
        for (var i = 0; i < 25; i++)
            Later();
        Assert.False(_window.MayShowMonitor);
        _window.GoHome();

        var page = new PageRenderer(_window);
        using var root = page.InHiddenWindow();
        _window.AskToMirror();
        _ = page.Render("warning-time");
        var yes = page.Named("Show my screen");
        for (var i = 0; i < 19; i++)
            Later();
        Assert.False(yes.IsEnabled);
        Assert.Empty(Hints(page));
        Later();
        Assert.True(yes.IsEnabled);
    }

    /// <summary>What tells two iPads apart is never cut off, and isn't part of the name, which could imitate it.</summary>
    private void TheNumberStandsBesideTheName(string name)
    {
        AsksAbout(name);
        var page = Small($"warning-number-{name.Length}");
        HasTheNameApart(page, "Show your screen on this iPad?", name, "(2)");
        var line = page.All<TextBlock>().Single(t => t.Text == name);
        var number = page.All<TextBlock>().Single(t => t.Text == "(2)");
        Assert.True(page.RectOf(number).Left >= page.RectOf(line).Right);
        Assert.InRange(page.RectOf(number).Right, 1, SmallWidth - PagePadding);
        Assert.InRange(page.BottomOf(number), page.RectOf(line).Top, page.BottomOf(line) + 1);
        Assert.Equal("(2)", new TextBlockAutomationPeer(number).GetName());
        Assert.NotEqual(line.FontWeight, number.FontWeight);
        _window.GoHome();
    }

    private void ANameCannotImitateTheNumber()
    {
        AsksAbout("Studio (2)", isAlone: true);
        HasTheNameApart(Small("warning-imitated"), "Show your screen on this iPad?", "Studio (2)");
    }

    private void TallLettersAreNotCut(string name) => WithLargestText(() =>
    {
        _window.AddDevice();
        Scan().Send(_server, seq => new Message.DeviceName(seq, name));
        Refresh();
        var page = Small($"warning-tall-{(int)name[0]:X}-{name.Length}");
        // Without too many marks on one letter, as every name.
        var line = page.All<TextBlock>().Single(t => t.Text == _window.DeviceName);
        var drawn = Glyphs(line).ToList();
        Assert.NotEmpty(drawn);
        // The first line, whole: WPF may cut at the edges of the text, and nothing of ours reaches into it.
        var clip = LayoutInformation.GetLayoutClip(line)?.Bounds ?? new Rect(-100, -100, 1000, 1000);
        var ours = page.All<TextBlock>().Where(t => t != line).Select(page.RectOf).ToList();
        var at = page.RectOf(line).TopLeft;
        var first = drawn.Min(d => d.GlyphRun.BaselineOrigin.Y);
        Assert.All(
            drawn.Where(d => d.GlyphRun.BaselineOrigin.Y < first + 1 && !d.Bounds.IsEmpty).Select(d => d.Bounds),
            ink =>
            {
                Assert.True(clip.Contains(ink), $"{ink} in {clip}");
                // Half a pixel into the empty edge of the line above is none.
                Assert.DoesNotContain(
                    ours, other => other.IntersectsWith(Rect.Inflate(Rect.Offset(ink, at.X, at.Y), 0, -1)));
            });
    });

    private static IEnumerable<GlyphRunDrawing> Glyphs(TextBlock text)
    {
        return VisualTreeHelper.GetDrawing(text) is { } drawing ? In(drawing) : [];

        static IEnumerable<GlyphRunDrawing> In(Drawing drawing) => drawing switch
        {
            GlyphRunDrawing glyphs => [glyphs],
            DrawingGroup group => group.Children.SelectMany(In),
            _ => [],
        };
    }

    private static string Drawn(TextBlock text) =>
        string.Concat(Glyphs(text).SelectMany(d => d.GlyphRun.Characters ?? []));

    private void Ask(bool isPairing)
    {
        if (isPairing)
        {
            _window.AddDevice();
            Scan().Send(_server, seq => new Message.DeviceName(seq, "Studio"));
            Refresh();
            Assert.Equal(WindowPage.Question, _window.Page);
        }
        else if (_window.OffersMirroring)
        {
            Later();
            _window.AskToMirror();
            Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        }
        else
        {
            AsksAbout("Studio");
        }
    }

    private void SayYes(bool isPairing)
    {
        if (isPairing)
            _window.Answer(allow: true);
        else
            _window.AnswerMirroring(show: true);
        Assert.False(_window.IsMirroring);
    }

    // The two seconds, and the hint.
    private void Wait(PageRenderer page, string picture)
    {
        for (var i = 0; i < 20; i++)
            Later();
        _ = page.Render(picture);
    }

    private void Later()
    {
        _world.NowMicros += 100 * World.Ms;
        var now = (ulong)_world.NowMicros;
        foreach (var client in _clients)
            client.Send(_server, seq => new Message.Pong(seq, now, now, now));
        _server.Tick();
        _window.Refresh();
    }

    private static (Button Yes, TextBlock Warning, ScrollViewer Words) Parts(PageRenderer page, bool isPairing)
    {
        var warning = page.All<TextBlock>().Single(t => t.Text.StartsWith(
            isPairing ? "Only choose Allow" : "Whoever holds it sees", StringComparison.Ordinal));
        return ((Button)page.Named(isPairing ? "Allow" : "Show my screen"), warning,
            page.All<ScrollViewer>().First(warning.IsDescendantOf));
    }

    private static List<string> Hints(PageRenderer page) =>
        [.. page.All<TextBlock>().Select(t => t.Text).Where(t => t is ScrollDown or ScrollUp)];

    private static void Press(HwndSource root, UIElement on, Key key)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, root, 0, key) { RoutedEvent = UIElement.PreviewKeyDownEvent };
        on.RaiseEvent(press);
        if (press.Handled)
            return;
        on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, root, 0, key) { RoutedEvent = UIElement.KeyDownEvent });
    }
}
