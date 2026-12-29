using System.Runtime.InteropServices;
using System.Windows.Interop;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The window left out of pictures of the screen while a code or the question shows.</summary>
public sealed partial class WindowModelTests
{
    private const string OthersMaySee =
        "Others may see this code: stop sharing or recording your screen, and don't let anyone else scan it.";

    // Beside the code. The last one is said by a development build only.
    private const string HowToScan = "Open the Umbrapen app on your iPad, and scan this code inside the app.";
    private const string DoNotShare = "Don't let anyone else scan it, and stop sharing your screen first.";
#if DEBUG
    private const string ForTheTestPage = " For the test page, use the Camera app.";
#else
    private const string ForTheTestPage = "";
#endif

    [Fact]
    public void The_window_is_kept_out_before_the_code_is_in_it()
    {
        var asked = new List<(bool KeepOut, WindowPage Page, bool HasCode)>();
        _window.Captures.Apply = keepOut =>
        {
            asked.Add((keepOut, _window.Page, _window.CodeText is not null));
            return true;
        };

        _window.AddDevice();

        Assert.Equal([(true, WindowPage.Home, false)], asked);
        Assert.Null(_window.SeenByOthersText);
    }

    [Fact]
    public void The_window_is_let_back_in_only_after_the_question_was_drawn_away()
    {
        var asked = new List<bool>();
        _window.Captures.Apply = keepOut =>
        {
            asked.Add(keepOut);
            return true;
        };
        _ = Asked();
        Assert.Equal(WindowPage.Question, _window.Page);
        Assert.DoesNotContain(false, asked);

        _window.Answer(allow: false);
        _world.NowMicros += 5_000 * World.Ms;
        Refresh();
        Assert.DoesNotContain(false, asked);

        _window.Captures.Frame(isOnScreen: true);
        _window.Captures.Frame(isOnScreen: true);
        _world.NowMicros += 500 * World.Ms;
        Refresh();
        Assert.False(asked[^1]);
    }

    [Fact]
    public void A_refusal_still_lets_an_iPad_pair_and_is_said_in_the_window()
    {
        _window.Captures.Apply = _ => false;

        _window.AddDevice();

        Assert.Equal((WindowPage.Code, OthersMaySee), (_window.Page, _window.SeenByOthersText));
        Assert.NotNull(_window.CodeText);
        var client = Scan();
        client.Send(_server, seq => new Core.Protocol.Message.DeviceName(seq, "My iPad"));
        Refresh();
        Assert.Equal(WindowPage.Question, _window.Page);
        _window.GoHome();
        Assert.Null(_window.SeenByOthersText);
    }

    /// <summary>With a real window handle, which Windows needs, but nothing shows it.</summary>
    private void TheRealWindowIsKeptOutWhileTheCodeShows()
    {
        _window.GoHome();
        var main = new MainWindow(_window);
        var handle = new WindowInteropHelper(main).EnsureHandle();
        Assert.Equal(0u, AffinityOf(handle));

        _window.AddDevice();
        Assert.Equal(WindowPage.Code, _window.Page);
        // WDA_EXCLUDEFROMCAPTURE, winuser.h.
        Assert.Equal(0x11u, AffinityOf(handle));
        Assert.Null(_window.SeenByOthersText);

        _window.GoHome();
        _world.NowMicros += 5_000 * World.Ms;
        Refresh();
        // Nothing drew it away: the window was never on the screen.
        Assert.Equal(0x11u, AffinityOf(handle));

        _window.Captures.Frame(isOnScreen: true);
        _window.Captures.Frame(isOnScreen: true);
        _world.NowMicros += 500 * World.Ms;
        Refresh();
        Assert.Equal(0u, AffinityOf(handle));
        Assert.False(main.IsVisible);
        main.IsQuitting = true;
        main.Close();
    }

#if DEBUG
    /// <summary>With the start option for mirroring, as before: out for the whole run.</summary>
    private void AMirroringRunNeverLetsTheWindowBackIn()
    {
        _window.GoHome();
        var main = new MainWindow(_window);
        var handle = new WindowInteropHelper(main).EnsureHandle();
        _world.NowMicros += 5_000 * World.Ms;

        _window.AddDevice();
        Assert.Equal(WindowPage.Code, _window.Page);
        _window.GoHome();
        _window.Captures.Frame(isOnScreen: true);
        _window.Captures.Frame(isOnScreen: true);
        _world.NowMicros += 500 * World.Ms;
        Refresh();

        Assert.Equal(0x11u, AffinityOf(handle));
        main.IsQuitting = true;
        main.Close();
    }
#endif

    private void SaysThatOthersMaySeeTheCode()
    {
        _window.GoHome();
        var renderer = new PageRenderer(_window, SmallWidth, SmallHeight);
        _window.Captures.Apply = _ => false;
        _window.AddDevice();
        var texts = renderer.Render("code-seen-by-others");
        Assert.Contains($"{HowToScan} {OthersMaySee}{ForTheTestPage}", texts);
        // The window at its smallest still has the way out.
        var cancel = Assert.Single(renderer.All<System.Windows.Controls.Button>(), b => (string)b.Content == "Cancel");
        Assert.InRange(renderer.BottomOf(cancel), 1, SmallHeight - PagePadding);
        TheWordsBesideTheCodeFitInTheLargestText($"{HowToScan} {OthersMaySee}{ForTheTestPage}");
        _window.GoHome();

        _window.Captures.Apply = _ => true;
        _window.AddDevice();
        TheWordsBesideTheCodeFitInTheLargestText($"{HowToScan} {DoNotShare}{ForTheTestPage}");
        _window.GoHome();
    }

    /// <summary>In the smallest window: as wide as it, the rest by scrolling, and Cancel stays.</summary>
    private void TheWordsBesideTheCodeFitInTheLargestText(string expected) => WithLargestText(() =>
    {
        var page = new PageRenderer(_window, SmallWidth, SmallHeight);
        _ = page.Render("code-largest-text");
        var words = Assert.Single(
            page.All<System.Windows.Controls.TextBlock>(),
            t => t.Visibility == System.Windows.Visibility.Visible
                && t.Text.StartsWith(HowToScan, StringComparison.Ordinal));
        Assert.Equal(expected, words.Text);
        var area = page.RectOf(words);
        Assert.InRange(area.Left, 0, SmallWidth);
        Assert.InRange(area.Right, 0, SmallWidth);
        // Scrolled to the end, the last line of all is inside what can be seen.
        var scroll = page.All<System.Windows.Controls.ScrollViewer>().First(words.IsDescendantOf);
        scroll.ScrollToEnd();
        _ = page.Render("code-largest-text-end");
        var last = Assert.Single(
            page.All<System.Windows.Controls.TextBlock>(),
            t => t.Text.StartsWith("Works for another", StringComparison.Ordinal));
        var seen = page.RectOf(scroll);
        Assert.InRange(page.BottomOf(last), seen.Top + 1, seen.Bottom + 0.5);
        Assert.InRange(seen.Bottom, 1, SmallHeight);
        var cancel = Assert.IsType<System.Windows.Controls.Button>(page.Named("Cancel"));
        Assert.InRange(page.BottomOf(cancel), 1, SmallHeight - PagePadding);
    });

    private static uint AffinityOf(nint window)
    {
        Assert.True(GetWindowDisplayAffinity(window, out var affinity));
        return affinity;
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowDisplayAffinity(nint window, out uint affinity);
}
