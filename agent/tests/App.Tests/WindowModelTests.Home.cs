using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Umbrapen.Core.Delay;
using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

/// <summary>What the first page says in each state, and the ways between the pages.</summary>
public sealed partial class WindowModelTests
{
    [Fact]
    public void The_first_page_says_whether_the_pen_draws()
    {
        Is(HomeState.Add, "Add your iPad", "Draw in any Windows program with your Pencil.");
        Assert.False(_window.HasDevices);

        PairWithoutConnecting();
        Is(HomeState.Idle, "No iPad is connected", "Connect one that is paired, or add a new one.");
        Assert.True(_window.HasDevices);

        _window.ConnectDevice();
        Is(HomeState.Waiting, "Waiting for your iPad", _window.WaitingText!);

        ConnectPaired();
        Refresh();
        Is(HomeState.Connected, "Ready to draw", "iPad is connected.");

        // The reason stands below, so the headline must not say the opposite.
        _world.IsOpen = false;
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        Refresh();
        Assert.NotNull(_window.PenOffText);
        Is(HomeState.Connected, "Not ready to draw", "iPad is connected.");

        _window.SetPaused(true);
        Is(HomeState.Paused, "Paused", "The pen does nothing on this PC.");

        // The port is open again for the iPad that the pause sent away.
        _connection.Tick();
        _window.SetPaused(false);
        _connection.Tick();
        Refresh();
        Is(HomeState.Open, "Waiting for your iPad", "Open Umbrapen on your iPad.");

        void Is(HomeState home, string title, string text) =>
            Assert.Equal((home, title, text), (_window.Home, _window.HomeTitle, _window.HomeText));
    }

    /// <summary>Threat 12. TrayIcon shows this state; a test of the icon itself would put one on the screen.</summary>
    [Fact]
    public void The_tray_icon_says_who_controls_the_pen()
    {
        Is(isPaused: false, isConnected: false, TrayState.Waiting);

        Connect();
        Refresh();
        Is(isPaused: false, isConnected: true, TrayState.Connected);

        // A pause sends the iPad away at once.
        _window.SetPaused(true);
        Is(isPaused: true, isConnected: false, TrayState.Paused);

        void Is(bool isPaused, bool isConnected, TrayState state) => Assert.Equal(
            (isPaused, isConnected, state), (_window.IsPaused, _window.IsConnected, TrayPicture.StateOf(_window)));
    }

    [Fact]
    public void The_pens_pages_lead_back_and_give_up_a_drag()
    {
        _window.OpenPen();
        Assert.True(_window.IsPaperPage);
        _window.OpenPenPress();
        _window.Pen.BeginCurveDrag(CurvePart.Start);
        _window.Pen.StartPercent = 20;

        _window.OpenPen();

        Assert.Equal((WindowPage.Pen, false, 0f), (_window.Page, _window.Pen.IsDraggingCurve, _window.Pen.Curve.Start));
        _window.OpenPenButtons();
        Assert.Equal(WindowPage.PenButtons, _window.Page);
        _window.OpenPenView();
        Assert.Equal(WindowPage.PenView, _window.Page);
        _window.OpenDevices();
        Assert.Equal((WindowPage.Devices, true), (_window.Page, _window.IsPaperPage));
        _window.GoHome();
        Assert.False(_window.IsPaperPage);
    }

    /// <summary>A development build's table, on its own page. Leaves no iPad behind.</summary>
    private void ShowsTheMeasurements(Action<string, string[]> shows)
    {
        PairWithoutConnecting();
        shows("home-measurements", ["Measurements"]);
        using (var release = new Connection(
            _server, _store, _world, _network.Parts(_server), p => _posted.Enqueue(() => { })))
        {
            // As a release builds it: without figures, and no way to their page.
            var window = new WindowModel(_server, _store, _world, release, Pen());
            var texts = new PageRenderer(window).Render("home-no-delay");
            Assert.Contains("Pen feel", texts);
            Assert.DoesNotContain("Measurements", texts);
            window.OpenMeasurements();
            Assert.Equal(WindowPage.Home, window.Page);
        }

        _delay.Record(0, 4_000, 0, 1_000, 7_000);
        _window.Refresh();
        var home = new PageRenderer(_window);
        _ = home.Render("home-measurements-click");
        Click((Button)home.Named("Measurements"));
        shows(
            "measurements",
            [
                "Measurements", "Delay", "Stage", "typical", "slow", "slowest 1\u00A0%", "longest", "count",
                "Network (slowest)", "Total", "Total, newest points", "Start again", "Save to a file", "Open folder", "Back",
            ]);
        // Without mirroring there is no heading over nothing.
        Assert.DoesNotContain("Picture", new PageRenderer(_window).Render("measurements-no-picture"));
        _mirror.Add(MirrorStage.Make, 8_000);
        _window.Refresh();
        shows("measurements-picture", ["Picture", "Mirroring:\nMake: p50 8.0, p95 8.0 ms, 1"]);
        _window.SaveDelay();
        shows("measurements-saved", ["Saved delay-20261222-153012.txt in Umbrapen's folder."]);
        // Keyboard and screen reader: each row can be reached and says what it shows.
        var table = new PageRenderer(_window);
        _ = table.Render("measurements-rows");
        var rows = table.All<ListBoxItem>().ToList();
        Assert.Equal(10, rows.Count);
        Assert.All(rows, row => Assert.True(row.Focusable));
        Assert.StartsWith(
            "Network, the slowest stage", AutomationProperties.GetName(rows[4]), StringComparison.Ordinal);
        Click((Button)table.Named("Back"));
        Assert.Equal(WindowPage.Home, _window.Page);
        _delay.Reset();
        Assert.True(_store.Remove([.. Enumerable.Repeat((byte)7, 16)]));
        Refresh();
    }

#if DEBUG
    /// <summary>"More about this" has the rest of the safety text, and each question begins with it closed.</summary>
    private void OpensTheRestOfTheQuestion()
    {
        string[] rest =
        [
            "That is all of the main monitor, 1920 × 1080 pixels. No other monitor is shown.",
            "The iPad can see the whole of it, whatever part it shows now: messages, notifications, passwords you make visible.",
            "It has no time limit while the iPad is touched. The same iPad also goes on without asking you after up to a minute without a connection.",
            "What was seen, done or installed by then stays.",
        ];
        var page = new PageRenderer(_window, SmallWidth, SmallHeight);
        Assert.Empty(page.Render("mirror-question-closed").Intersect(rest));
        var more = Assert.Single(page.All<Expander>());

        ((IExpandCollapseProvider)new ExpanderAutomationPeer(more)).Expand();
        Assert.Equal(rest, page.Render("mirror-question-open").Intersect(rest));
        Assert.Empty(page.Unreadable());
        Assert.Empty(page.Misplaced());

        _window.GoHome();
        _ = page.Render("mirror-question-left");
        // The window that said so is closed again.
        _window.KeepsOutOfCaptures = () => true;
        _window.AskToMirror();
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        Assert.Empty(page.Render("mirror-question-again").Intersect(rest));
    }
#endif
}
