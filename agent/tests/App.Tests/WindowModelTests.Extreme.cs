using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Umbrapen.Core;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>Extreme names, numbers, times and room: what people could see that looks broken.</summary>
public sealed partial class WindowModelTests
{
    // MinWidth and MinHeight of the window, less Windows' own frame and title bar.
    private const int SmallWidth = 344;
    private const int SmallHeight = 480;
    private const int PagePadding = 20; // PageEdge in Tokens.xaml.

    // As pairing lets them through: at most 64 bytes of UTF-8, already cleaned.
    private static readonly string[] HostileNames =
    [
        "a",
        new string('W', 64),
        new string('W', 64),
        string.Concat(Enumerable.Repeat("\U0001F58A", 16)),
        "\u05D0\u05D9\u05D9\u05E4\u05D3 \u05E9\u05DC\u05D9",
        "\u05D0\u05D9\u05D9\u05E4\u05D3 \u05E9\u05DC\u05D9",
        "iPad \u05E9\u05DC \u05D3\u05E0\u05D4 2!",
        "a\u0301\u0301\u0301\u0301",
        "Paused",
        "(no name)",
        "Connected",
    ];

    /// <summary>Each with a window of its own. Part of the one test that has the WPF application.</summary>
    private static void ShowsExtremes()
    {
        Action<WindowModelTests>[] cases =
        [
            t => t.HostileNamesAndAFullHomePageFit(),
            t => t.ThePairingPagesFitWithTheLongestName(),
#if DEBUG
            t => t.TheMirrorQuestionKeepsWhatItSaysInView("Studio", "mirror-question-normal"),
            t => t.TheMirrorQuestionKeepsWhatItSaysInView(new string('W', 64), "extreme-mirror-question"),
#endif
        ];
        foreach (var one in cases)
        {
            using var fresh = new WindowModelTests();
            one(fresh);
        }
    }

#if DEBUG
    private void AsksAbout(string name)
    {
        _server.EnableMirroring<ScreenPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);
        // An older one with the same name, so that only "(2)" tells which of them asks.
        Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat((byte)6, 16)], new byte[32], name));
        byte[] keyId = [.. Enumerable.Repeat((byte)7, 16)];
        Assert.True(((IDeviceKeys)_store).TryAdd(keyId, new byte[32], name));
        var client = new TestClient(keyId, new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        _window.SetPauseShortcut(works: true);
        _window.KeepsOutOfCaptures = () => true;
        _window.AskToMirror();
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
    }

    private void TheMirrorQuestionKeepsWhatItSaysInView(string name, string picture)
    {
        AsksAbout(name);

        var page = Small(picture);

        AssertOnThePage(page, "Show my screen", "Cancel");
        HasTheNameApart(page, "Show your screen on this iPad?", $"{name} (2)");
        Assert.Equal(
            [$"Cancel, and don't show {name} (2) my screen", $"Show my screen on {name} (2)"],
            page.All<Button>().Select(b => new ButtonAutomationPeer(b).GetName()));
        var texts = page.All<TextBlock>().Where(t => t.Text.Length > 0).ToList();
        var title = texts.FindIndex(t => t.Text == $"{name} (2)");
        var (shownName, controls, shows) = (texts[title], texts[title + 1], texts[title + 2]);
        Assert.Equal(ScreenPictures.WhatItShows, shows.Text);
        Assert.Equal("Whoever holds it can control this PC, click and type.", controls.Text);
        // Whole, or the number would be cut off.
        Assert.Equal(
            (TextWrapping.Wrap, TextTrimming.None, double.PositiveInfinity),
            (shownName.TextWrapping, shownName.TextTrimming, shownName.MaxHeight));
        var scroller = page.All<ScrollViewer>().Single(viewer => shows.IsDescendantOf(viewer));
        Assert.Equal(0, scroller.VerticalOffset);
        // What the iPad sees and what the pen can do there, without scrolling.
        Assert.InRange(page.BottomOf(shows), 1, page.BottomOf(scroller));
        Assert.InRange(page.BottomOf(controls), 1, page.BottomOf(scroller));
    }
#endif

    private void HostileNamesAndAFullHomePageFit()
    {
        for (var i = 0; i < 30; i++)
        {
            var name = i < HostileNames.Length ? HostileNames[i] : $"iPad {i}";
            byte[] keyId = [.. Enumerable.Repeat((byte)(i + 1), 16)];
            Assert.True(((IDeviceKeys)_store).TryAdd(keyId, new byte[32], name));
        }

        Refresh();
        // The mark keeps "(2)" after a name that is written from right to left, which would otherwise take it apart.
        Assert.Equal(HostileNames[4] + "\u200E (2)", _window.Devices[5].Name);
        Assert.Equal(HostileNames[1] + " (2)", _window.Devices[2].Name);
        AssertOnThePage(Small("extreme-home-names"), "Add iPad", "Connect iPad", "Pause");
        _window.OpenDevices();
        var page = Small("extreme-ipads-names");
        AssertOnThePage(page, "Add iPad", "Back");
        var names = page.All<TextBlock>().Where(t => _window.Devices.Any(d => d.Name == t.Text)).ToList();
        Assert.Equal(30, names.Count);
        // Whole, so that the number that tells two alike apart is never cut off.
        Assert.All(names, t => Assert.Equal(
            (TextWrapping.Wrap, TextTrimming.None), (t.TextWrapping, t.TextTrimming)));
        Assert.All(
            page.All<Button>().Where(b => b.Content is "Remove"),
            b => Assert.InRange(page.RectOf(b).Right, 1, SmallWidth));
        // Tall enough for all the odd ones, to be looked at.
        _ = new PageRenderer(_window, SmallWidth, 1300).Render("extreme-names-all");

        // All that the first page can have to say at once.
        _window.GoHome();
        ButtonsSettle();
        _window.ConnectDevice();
        _window.Report("The pen settings couldn't be read, so Umbrapen is using the standard ones, "
            + "with finger taps and the iPad's buttons off.");
        _window.Explain(ConnectionProblem.NotPrivate);
        _window.ConnectDevice();
        _window.Report(ProblemTexts.Of(ConnectionProblem.NotPrivate));
        _world.IsOpen = false;
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        Refresh();
        Assert.NotNull(_window.WaitingText);
        Assert.NotNull(_window.PenOffText);
        page = Small("extreme-home-everything");
        AssertOnThePage(page, "Stop waiting", "Add iPad", "Pause");
        var list = page.All<ScrollViewer>().First();
        Assert.True(list.ViewportHeight >= 60, $"The words have {list.ViewportHeight}");

        // Whoever is far down the words still sees what is new, the newest first.
        ScrollDown();
        _window.Report("Something new.");
        AssertNewsInView("Something new.");

        // Also in the list, and when it says the same as the last time.
        _window.OpenDevices();
        page = Small("extreme-ipads-everything");
        list = page.All<ScrollViewer>().First();
        var device = _window.Devices[0];
        _world.LastInputUs = _world.NowMicros;
        _window.Remove(device);
        ScrollDown();
        _window.Remove(device);
        AssertNewsInView("a was NOT removed");

        // One that only goes away leaves the reader where they are.
        ScrollDown();
        var at = list.VerticalOffset;
        _window.SetPaused(false);
        list.UpdateLayout();
        Assert.Null(_window.Notice);
        Assert.Equal(at, list.VerticalOffset);

        void ScrollDown()
        {
            var down = Math.Min(1000, list.ScrollableHeight);
            list.ScrollToVerticalOffset(down);
            list.UpdateLayout();
            Assert.Equal(down, list.VerticalOffset);
            Assert.True(down >= 40, $"Only {down} to scroll.");
        }

        void AssertNewsInView(string start)
        {
            list.UpdateLayout();
            var news = Assert.Single(
                page.All<TextBlock>(), t => t.Text.StartsWith(start, StringComparison.Ordinal));
            // Its first line. All notices together can be taller than the list.
            Assert.InRange(page.RectOf(news).Top, page.RectOf(list).Top, page.RectOf(list).Bottom - 40);
        }
    }

    [Fact]
    public void Names_stored_earlier_are_cleaned_and_numbered_when_shown_and_kept_as_they_are()
    {
        string[] stored = ["iPad", "iPad\u034F", "Jose\u0301", "Jos\u00E9", "\u202Eabc"];
        for (var i = 0; i < stored.Length; i++)
            Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat((byte)(i + 1), 16)], new byte[32], stored[i]));

        Refresh();

        Assert.Equal(["iPad", "iPad (2)", "Jos\u00E9", "Jos\u00E9 (2)", "abc"], _window.Devices.Select(d => d.Name));
        Assert.Equal(stored, _store.Devices.Select(d => d.Name));
    }

    private void ThePairingPagesFitWithTheLongestName()
    {
        // Nothing keeps the window out of captures here, so the code has its longer text.
        _window.AddDevice();
        Assert.NotNull(_window.SeenByOthersText);
        var code = Small("extreme-code");
        AssertOnThePage(code, "Cancel");
        // Still large enough to scan.
        Assert.InRange(code.RectOf(Assert.Single(code.All<Image>())).Height, 180, 248);

        _world.NowMicros += PairingCodeUs - World.Ms;
        Refresh();
        var last = Small("extreme-code-last-second");
        Assert.Contains("Works for another 1 second", last.All<TextBlock>().Select(t => t.Text));
        _window.GoHome();

        _window.AddDevice();
        var client = Scan();
        client.Send(_server, seq => new Message.DeviceName(seq, new string('W', 64)));
        client.Received.Clear();
        Refresh();
        _world.NowMicros += 500 * World.Ms;
        // A guard: this page fitted before too.
        var question = Small("extreme-question");
        AssertOnThePage(question, "Allow", "Deny");
        // The name and the whole warning: the pencil gives its room up before any word has to scroll.
        Assert.Equal(0, question.All<ScrollViewer>().First().ScrollableHeight);
        _window.Answer(allow: true);
        Refresh();
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        Assert.Equal(WindowPage.Paired, _window.Page);
        AssertOnThePage(Small("extreme-paired"), "Done");
    }

    // The first two rows are guards, which passed before too. The Saudi ones showed a crash.
    [Theory]
    [InlineData("en-US", 2026)]
    [InlineData("de-DE", 2026)]
    // Saudi Arabia's calendar ends in 2077, and a PC's clock can be set past that.
    [InlineData("ar-SA", 2090)]
    [InlineData("ar-SA", 1890)]
    public void The_day_of_pairing_is_shown_whatever_the_clock_said(string culture, int year)
    {
        var time = new FixedTime(new DateTimeOffset(year, 6, 15, 12, 0, 0, TimeSpan.Zero));
        using var store = DeviceStore.Open(Path.Combine(_folder, "old", "devices.dat"), time);
        Assert.True(((IDeviceKeys)store).TryAdd(new byte[16], new byte[32], "iPad"));
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var window = new WindowModel(_server, store, _world, _connection, Pen());

            Assert.Matches("^Paired .*[0-9]", Assert.Single(window.Devices).Detail);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static long PairingCodeUs => Session.Pairing.PairingCode.LifetimeUs;

    private PageRenderer Small(string name)
    {
        var page = new PageRenderer(_window, SmallWidth, SmallHeight);
        _ = page.Render(name);
        return page;
    }

    private static void AssertOnThePage(PageRenderer page, params string[] buttons)
    {
        foreach (var content in buttons)
        {
            var button = Assert.Single(page.All<Button>(), b => Equals(b.Content, content));
            var at = page.RectOf(button);
            Assert.True(
                at is { Height: > 20, Top: >= PagePadding } && at.Bottom <= SmallHeight - PagePadding
                    && at.Right <= SmallWidth - PagePadding,
                $"{content} is at {at}");
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
