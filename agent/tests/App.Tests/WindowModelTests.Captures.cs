using System.Runtime.InteropServices;
using System.Windows.Interop;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The window left out of pictures of the screen while a code or the question shows.</summary>
public sealed partial class WindowModelTests
{
    private const string OthersMaySee =
        "Others may see this code: stop sharing or recording your screen, and don't let anyone else scan it.";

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
        var renderer = new PageRenderer(_window);
        _window.Captures.Apply = _ => false;
        _window.AddDevice();
        var texts = renderer.Render("code-seen-by-others");
        Assert.Contains($"Open the Camera app and point it at the code. {OthersMaySee}", texts);
        // The window at its smallest still has the way out.
        var cancel = Assert.Single(renderer.All<System.Windows.Controls.Button>(), b => (string)b.Content == "Cancel");
        Assert.InRange(renderer.BottomOf(cancel), 0, SmallestContentHeight);
        _window.GoHome();
    }

    // MinHeight 520 of the window, less the title bar and frame (about 32) and a margin below (16).
    private const double SmallestContentHeight = 520 - 32 - 16;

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
