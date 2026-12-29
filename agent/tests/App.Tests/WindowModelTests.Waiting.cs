using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>"Connect iPad" (ADR 0018).</summary>
public sealed partial class WindowModelTests
{
    // How long a button in the place of another one ignores clicks.
    private const long TooSoonMs = 500;

    [Fact]
    public void Connect_iPad_is_off_without_a_paired_iPad()
    {
        Assert.False(_window.CanConnect);

        _window.ConnectDevice();

        Assert.Null(_window.WaitingText);
        Assert.Empty(_network.Opened);
    }

    // Only a development build serves the Safari page, where reloading loses the key.
#if DEBUG
    private const string WaitingWords = "Open Umbrapen on your iPad. On the test page, don't reload it.";
#else
    private const string WaitingWords = "Open Umbrapen on your iPad.";
#endif

    private const string StoppedWords = "No iPad connected within 10 minutes. Click Connect iPad to try again.";

    [Fact]
    public void The_window_says_that_it_stopped_waiting_when_the_time_ran_out()
    {
        WaitsUntilTheTimeRunsOut();

        Assert.Equal((HomeState.Idle, "Stopped waiting", StoppedWords), Says());
        Assert.Equal(("Not connected", null, true), (_window.Status, _window.WaitingText, _window.CanConnect));
        // Until something else happens.
        _world.NowMicros += Connection.WaitingUs;
        _connection.Tick();
        _window.OpenDevices();
        _window.GoHome();
        Refresh();
        Assert.Equal((HomeState.Idle, "Stopped waiting", StoppedWords), Says());
    }

    [Theory]
    [InlineData("Connect iPad")]
    [InlineData("Add iPad")]
    [InlineData("Add iPad without a network")]
    [InlineData("an iPad connects")]
    [InlineData("pause")]
    [InlineData("the last iPad is removed")]
    public void What_happens_next_takes_the_place_of_stopped_waiting(string what)
    {
        WaitsUntilTheTimeRunsOut();
        ButtonsSettle();

        switch (what)
        {
            case "Connect iPad":
                _window.ConnectDevice();
                _window.StopWaiting();
                _world.NowMicros += TooSoonMs * World.Ms;
                _window.StopWaiting();
                break;
            case "Add iPad":
                _window.AddDevice();
                _window.GoHome();
                _connection.Tick();
                break;
            case "Add iPad without a network":
                _network.Network = new HomeNetwork.None();
                _window.AddDevice();
                break;
            case "an iPad connects":
                _window.ConnectDevice();
                ConnectPaired();
                _connection.Tick();
                break;
            case "pause":
                _window.SetPaused(true);
                _window.SetPaused(false);
                break;
            default:
                Assert.True(_store.Remove([.. Enumerable.Repeat((byte)7, 16)]));
                break;
        }

        Refresh();
        Assert.NotEqual("Stopped waiting", _window.HomeTitle);
    }

    [Theory]
    [InlineData("Stop waiting")]
    [InlineData("a lock")]
    [InlineData("the network changes")]
    public void A_wait_that_ends_before_its_time_does_not_say_that_the_time_ran_out(string end)
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _world.NowMicros += TooSoonMs * World.Ms;

        switch (end)
        {
            case "Stop waiting":
                _window.StopWaiting();
                break;
            case "a lock":
                _world.IsOpen = false;
                _server.Tick();
                break;
            default:
                _network.Network = new HomeNetwork.None();
                break;
        }

        _connection.Tick();
        _world.NowMicros += Connection.WaitingUs;
        _connection.Tick();
        Refresh();

        Assert.False(_connection.IsOpen);
        Assert.Equal(end == "a lock" ? "Stopped waiting" : "No iPad is connected", _window.HomeTitle);
        Assert.NotEqual(StoppedWords, _window.HomeText);
    }

    private const string InterruptedWords =
        "The PC was locked, asleep or busy, or Windows asked for permission. Click Connect iPad to try again.";
    private const string NotReadyWords = "The PC wasn't ready for over a minute. Click Connect iPad to try again.";

    /// <summary>Found by a day in random order: the click was lost, and the window went back without a word.</summary>
    [Fact]
    public void A_click_before_the_server_has_noticed_a_stall_counts()
    {
        PairWithoutConnecting();
        _world.NowMicros += 3_000 * World.Ms;

        _window.ConnectDevice();

        Assert.Equal((HomeState.Waiting, "Waiting for your iPad", WaitingWords), Says());
        // The server may only just be back: nothing opens before it has looked.
        Assert.Equal(0, _network.OpenPorts);
        for (var second = 0; second < 3; second++)
        {
            TicksForASecond();
            Assert.Equal(HomeState.Waiting, _window.Home);
        }

        Assert.Equal(1, _network.OpenPorts);
        // From when the port opened, and not from the click.
        Assert.True(_connection.WaitsUntilUs > _world.NowMicros + Connection.WaitingUs - (3_000 * World.Ms));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_click_while_the_pen_is_off_shows_and_can_be_stopped(bool isPortOpen)
    {
        ClicksWhileThePenIsOff(isPortOpen);
        TicksForASecond();

        Assert.Equal((HomeState.Waiting, "Waiting for your iPad", WaitingWords), Says());
        Assert.Equal(("Waiting for your iPad", false, 0), (_window.Status, _window.CanConnect, _network.OpenPorts));

        _window.StopWaiting();
        Assert.Equal((HomeState.Idle, "No iPad is connected"), (_window.Home, _window.HomeTitle));
        for (var second = 0; second < 70; second++)
            TicksForASecond();

        Assert.Equal((HomeState.Idle, 0), (_window.Home, _network.OpenPorts));
        Assert.Equal("No iPad is connected", _window.HomeTitle);
    }

    [Theory]
    [InlineData("lock", InterruptedWords)]
    [InlineData("sleep", InterruptedWords)]
    [InlineData("sleep without a message", InterruptedWords)]
    [InlineData("the PC isn't ready", NotReadyWords)]
    public void A_click_that_ends_before_the_port_opens_is_never_forgotten_without_a_word(string what, string words)
    {
        ClicksWhileThePenIsOff(isPortOpen: false);

        switch (what)
        {
            case "lock":
                _server.SessionChanged();
                break;
            case "sleep":
                _server.Suspending();
                break;
            case "sleep without a message":
                _world.NowMicros += 5_000 * World.Ms;
                _server.Tick();
                break;
            default:
                // Whatever the server's ticks do.
                _world.NowMicros += 71_000 * World.Ms;
                break;
        }

        _connection.Tick();
        Refresh();
        Assert.Equal((HomeState.Idle, "Stopped waiting", words), Says());
        Assert.True(_window.CanConnect);
        for (var second = 0; second < 70; second++)
            TicksForASecond();
        Assert.Equal((HomeState.Idle, "Stopped waiting", words), Says());
        Assert.Empty(_network.Opened);
    }

    private void ClicksWhileThePenIsOff(bool isPortOpen)
    {
        PairWithoutConnecting();
        if (isPortOpen)
        {
            _window.AddDevice();
            _window.GoHome();
        }

        // Windows gave this sleep up, so the pen stays away for a minute.
        _server.Suspending();
        Refresh();
        _window.ConnectDevice();
        Assert.Equal(HomeState.Waiting, _window.Home);
        _world.NowMicros += TooSoonMs * World.Ms;
    }

    private void TicksForASecond()
    {
        for (var turn = 0; turn < 10; turn++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
        }

        _connection.Tick();
        Refresh();
    }

    private (HomeState, string, string) Says() => (_window.Home, _window.HomeTitle, _window.HomeText);

    private void WaitsUntilTheTimeRunsOut()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _world.NowMicros += Connection.WaitingUs;
        _connection.Tick();
        Refresh();
    }

    [Fact]
    public void The_window_says_that_it_waits_and_stops()
    {
        PairWithoutConnecting();
        Assert.True(_window.CanConnect);

        _window.ConnectDevice();

        Assert.Equal((WindowPage.Home, "Waiting for your iPad", false), (_window.Page, _window.Status, _window.CanConnect));
        Assert.Equal(WaitingWords, _window.WaitingText);
        // No countdown: a screen reader would hear every second of it.
        var changed = new List<string?>();
        _window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        for (var second = 0; second < 594; second++)
            TicksForASecond();
        Assert.Equal(WaitingWords, _window.WaitingText);
        Assert.DoesNotContain(nameof(WindowModel.WaitingText), changed);
        Assert.DoesNotContain(nameof(WindowModel.HomeText), changed);

        _window.StopWaiting();

        Assert.Equal(("Not connected", null, true), (_window.Status, _window.WaitingText, _window.CanConnect));
        Assert.Equal(0, _network.OpenPorts);
    }

    /// <summary>A look that Windows holds up: nobody new gets in, so the window must not say that it waits.</summary>
    [Fact]
    public void While_Windows_is_too_slow_the_window_does_not_say_that_it_waits()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        TicksForASecond();
        var waits = (HomeState.Waiting, "Waiting for your iPad", WaitingWords);
        ServerTicks(50);
        Assert.Equal(waits, Says());

        ServerTicks(1);

        // "Stop waiting" stays where it is.
        Assert.Equal(
            (HomeState.Waiting, "Not ready for your iPad",
                "Windows is slow to answer right now. Your iPad can connect as soon as it does."),
            Says());
        Assert.Equal("Not ready for your iPad", _window.Status);

        // The next look that ends, without a click.
        _connection.Tick();
        Refresh();
        Assert.Equal(waits, Says());
        Assert.Equal("Waiting for your iPad", _window.Status);
    }

    [Fact]
    public void An_iPad_that_draws_hears_nothing_of_a_slow_Windows()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();
        _world.NowMicros += (Connection.WatchedForUs / 2) + 1;
        Refresh();
        _world.NowMicros += Connection.WatchedForUs / 2;
        Refresh();

        Assert.Equal((HomeState.Connected, "iPad is connected."), (_window.Home, _window.HomeText));
        Assert.Equal("Connected: iPad", _window.Status);
    }

    private void ServerTicks(int count)
    {
        for (var turn = 0; turn < count; turn++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
        }

        Refresh();
    }

    [Fact]
    public void The_window_no_longer_waits_once_an_iPad_is_connected()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();

        // Before the connection's own check, which comes once a second.
        Refresh();

        Assert.True(_window.IsConnected);
        Assert.Equal((null, false), (_window.WaitingText, _window.CanConnect));
    }

    [Fact]
    public void Pausing_ends_the_wait_in_the_window_at_once()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();

        _window.SetPaused(true);

        Assert.Equal((null, false), (_window.WaitingText, _window.CanConnect));
        _window.ConnectDevice();
        _connection.Tick();
        Assert.Equal(0, _network.OpenPorts);
        _window.SetPaused(false);
        Assert.Equal((null, true), (_window.WaitingText, _window.CanConnect));
    }

    [Fact]
    public void The_pen_can_stop_the_wait_but_not_start_it()
    {
        PairWithoutConnecting();
        _world.LastInputUs = _world.NowMicros;

        _window.ConnectDevice();
        Assert.Equal((null, PenGuard.PutItDown), (_window.WaitingText, _window.PenHint));
        Assert.Empty(_network.Opened);

        _world.NowMicros += 2_000 * World.Ms;
        _window.ConnectDevice();
        Assert.NotNull(_window.WaitingText);
        _world.NowMicros += TooSoonMs * World.Ms;
        _world.LastInputUs = _world.NowMicros;
        _window.StopWaiting();
        Assert.Null(_window.WaitingText);
    }

    [Fact]
    public void A_double_click_on_Connect_iPad_does_not_stop_the_wait()
    {
        PairWithoutConnecting();
        // The second click waits as long as the port takes to open. The server has its own thread and ticks on.
        _network.OnListen = () =>
        {
            for (var turn = 0; turn < 30; turn++)
            {
                _world.NowMicros += 100 * World.Ms;
                _server.Tick();
            }
        };
        _window.ConnectDevice();

        _world.NowMicros += (TooSoonMs - 1) * World.Ms;
        // A look in between doesn't begin the time again.
        Refresh();
        _window.StopWaiting();
        Assert.Equal((HomeState.Waiting, 1), (_window.Home, _network.OpenPorts));

        _world.NowMicros += World.Ms;
        _window.StopWaiting();
        Assert.Equal((HomeState.Idle, 0), (_window.Home, _network.OpenPorts));
    }

    /// <summary>"Connect iPad" takes the place of both, and the second click would open the port.</summary>
    [Theory]
    [InlineData("Stop waiting")]
    [InlineData("Go on")]
    public void A_double_click_on_the_button_before_Connect_iPad_opens_nothing(string button)
    {
        PairWithoutConnecting();
        if (button == "Stop waiting")
        {
            _window.ConnectDevice();
            ButtonsSettle();
            _window.StopWaiting();
        }
        else
        {
            _window.SetPaused(true);
            ButtonsSettle();
            _window.PressPause();
        }

        var opened = _network.Opened.Count;
        Assert.Equal((HomeState.Idle, 0), (_window.Home, _network.OpenPorts));

        _world.NowMicros += (TooSoonMs - 1) * World.Ms;
        // A look in between doesn't begin the time again.
        Refresh();
        _window.ConnectDevice();
        _connection.Tick();
        Assert.Equal((HomeState.Idle, 0, false), (_window.Home, _network.OpenPorts, _connection.IsWaiting));
        Assert.Equal(opened, _network.Opened.Count);

        _world.NowMicros += World.Ms;
        _window.ConnectDevice();
        Assert.Equal((HomeState.Waiting, 1), (_window.Home, _network.OpenPorts));
    }

    /// <summary>Without a paired iPad, "Show the code" takes the place of "Go on".</summary>
    [Fact]
    public void A_double_click_on_Go_on_shows_no_code()
    {
        _window.SetPaused(true);
        ButtonsSettle();
        _window.PressPause();
        Assert.Equal(HomeState.Add, _window.Home);

        _world.NowMicros += (TooSoonMs - 1) * World.Ms;
        _window.AddDevice();
        Assert.Equal((WindowPage.Home, 0), (_window.Page, _network.OpenPorts));

        _world.NowMicros += World.Ms;
        _window.AddDevice();
        Assert.Equal((WindowPage.Code, 1), (_window.Page, _network.OpenPorts));
    }

    [Fact]
    public void The_window_says_why_an_iPad_was_cut_that_came_after_a_lock()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _server.SessionChanged();
        ConnectPaired();
        Refresh();
        Assert.Equal(HomeState.Connected, _window.Home);

        _connection.Tick();
        Refresh();

        Assert.Equal((HomeState.Idle, "Stopped waiting", InterruptedWords), Says());
    }

    /// <summary>It was the same button all the time, so the click was meant for it.</summary>
    [Fact]
    public void Connect_iPad_works_in_the_moment_in_which_the_port_closes_by_itself()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        _window.GoHome();
        ButtonsSettle();
        Refresh();
        Assert.Equal(HomeState.Open, _window.Home);
        _connection.Tick();
        Refresh();
        Assert.Equal(HomeState.Idle, _window.Home);

        _window.ConnectDevice();

        Assert.Equal((HomeState.Waiting, 1), (_window.Home, _network.OpenPorts));
    }

    [Fact]
    public void Pause_works_at_once_but_Go_on_not_right_after_it()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();
        Refresh();
        Assert.Equal(HomeState.Connected, _window.Home);

        // It has just taken another button's place. A pause by mistake does no harm, a lost one could.
        _window.PressPause();
        Assert.True(_window.IsPaused);

        // "Go on" is now in its place.
        _window.PressPause();
        Assert.True(_window.IsPaused);
        _world.NowMicros += TooSoonMs * World.Ms;
        _window.PressPause();
        Assert.False(_window.IsPaused);
    }

    [Fact]
    public void Pausing_in_another_way_is_never_too_soon()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        // The button beside the one that changed.
        _window.PressPause();
        Assert.True(_window.IsPaused);

        _window.SetPaused(false);
        ConnectPaired();
        Refresh();
        Assert.Equal(HomeState.Connected, _window.Home);
        // The shortcut and the tray, in the moment in which the button changed.
        _window.SetPaused(true);
        Assert.True(_window.IsPaused);
        Assert.Null(_server.Status.ConnectedKeyId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_click_that_waited_while_the_port_closed_counts_as_made_back_then(bool penUsed)
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _network.OnClose = () =>
        {
            if (penUsed)
                _world.LastInputUs = _world.NowMicros;
            _world.NowMicros += 3_000 * World.Ms;
        };
        _world.NowMicros += TooSoonMs * World.Ms;
        _window.StopWaiting();

        Assert.Equal(!penUsed, _window.MayRemove());

        _world.NowMicros += 3_000 * World.Ms;
        Assert.True(_window.MayRemove());
    }

    [Fact]
    public void A_public_network_is_explained_instead_of_waiting()
    {
        PairWithoutConnecting();
        _network.Network = new HomeNetwork.NotPrivate();

        _window.ConnectDevice();

        Assert.Equal((null, true), (_window.WaitingText, _window.OffersNetworkSettings));
        Assert.Contains("public", _window.Notice, StringComparison.Ordinal);

        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        _window.ConnectDevice();
        Assert.Null(_window.Notice);
        Assert.NotNull(_window.WaitingText);
    }

    [Fact]
    public void The_window_offers_Stop_waiting_after_a_lost_connection()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();
        TicksForASecond();
        Assert.Equal(HomeState.Connected, _window.Home);

        _server.Disconnect(ByeReason.None);
        TicksForASecond();

        Assert.Equal((HomeState.Waiting, "Waiting for your iPad", WaitingWords), Says());
        Assert.False(_window.CanConnect);

        ButtonsSettle();
        _window.StopWaiting();

        Assert.Equal((HomeState.Idle, "No iPad is connected"), (_window.Home, _window.HomeTitle));
        Assert.Equal(("Not connected", true, 0), (_window.Status, _window.CanConnect, _network.OpenPorts));
        TicksForASecond();
        Assert.Equal((HomeState.Idle, 0), (_window.Home, _network.OpenPorts));
        Assert.Single(_window.Devices);
    }

    [Fact]
    public void The_window_does_not_offer_Stop_waiting_while_a_code_shows()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();
        TicksForASecond();
        _server.Disconnect(ByeReason.None);
        TicksForASecond();

        _window.AddDevice();

        Assert.Equal((WindowPage.Code, null), (_window.Page, _window.WaitingText));
        Assert.NotEqual(HomeState.Waiting, _window.Home);
    }

    private void PairWithoutConnecting()
    {
        Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat((byte)7, 16)], new byte[32], "iPad"));
        Refresh();
        ButtonsSettle();
    }

    /// <summary>As much time as it takes until a button in the place of another one can be pressed.</summary>
    private void ButtonsSettle()
    {
        _world.NowMicros += TooSoonMs * World.Ms;
        // Or this time would count for a gap in the ticks.
        _server.Tick();
    }

    private TestClient ConnectPaired()
    {
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        return client;
    }

    /// <summary>The real buttons, clicked on the page. Leaves no iPad behind.</summary>
    private void WaitsOnTheHomePage(Action<string, string[]> shows)
    {
        Assert.DoesNotContain("Connect iPad", new PageRenderer(_window).Render("home-none-paired"));
        PairWithoutConnecting();
        shows("home-paired", ["No iPad is connected", "Connect iPad", "Add iPad", "Pause"]);
        var renderer = new PageRenderer(_window);
        Assert.DoesNotContain("Stop waiting", renderer.Render("home-not-waiting"));

        Click(Named("Connect iPad"));
        Assert.NotNull(_window.WaitingText);
        shows("home-waiting", ["Waiting for your iPad", _window.WaitingText, "Stop waiting", "Add iPad", "Pause"]);
        // In its place, so that it can't be pressed twice.
        Assert.DoesNotContain("Connect iPad", renderer.Render("home-waiting-buttons"));

        _world.NowMicros += TooSoonMs * World.Ms;
        Click(Named("Stop waiting"));
        Assert.Null(_window.WaitingText);

        // The same button after a lost connection, without a click before it.
        ButtonsSettle();
        // The pictures took a while without a tick: the server has to find the PC ready again.
        TicksForASecond();
        TicksForASecond();
        Click(Named("Connect iPad"));
        Assert.Equal(1, _network.OpenPorts);
        ConnectPaired();
        TicksForASecond();
        Assert.Equal(HomeState.Connected, _window.Home);
        _server.Disconnect(ByeReason.None);
        TicksForASecond();
        ButtonsSettle();
        Assert.Equal(HomeState.Waiting, _window.Home);
        shows("home-lost", ["Waiting for your iPad", "Stop waiting", "Add iPad", "Pause"]);
        // The size at which the window opens. In the smallest one "Pause" wraps, as after "Connect iPad".
        var page = new PageRenderer(_window, 384, 561);
        _ = page.Render("home-lost-row");
        Button[] row = [Shown("Stop waiting"), Shown("Add iPad"), Shown("Pause")];
        Button Shown(string text) => page.All<Button>().Single(b => Equals(b.Content, text));
        // One row, without wrapping.
        Assert.Single(row.Select(b => page.RectOf(b).Top).Distinct());
        // The first is where the keyboard goes, and a screen reader says the same word.
        Assert.Equal("Stop waiting", Assert.Single(page.All<HomePage>()).NextButton()?.Content);
        Assert.True(row[0] is { Focusable: true, IsTabStop: true });
        Assert.Equal("Stop waiting", new ButtonAutomationPeer(row[0]).GetName());
        Assert.DoesNotContain(
            page.All<Button>(), b => Equals(b.Content, "Connect iPad") && b.Visibility == Visibility.Visible);
        page.LetGo();

        Click(Named("Stop waiting"));
        Assert.Equal((HomeState.Idle, 0), (_window.Home, _network.OpenPorts));
        Assert.True(_store.Remove([.. Enumerable.Repeat((byte)7, 16)]));
        Refresh();

        Button Named(string text) => renderer.All<Button>().Single(b => b.Content is string content && content == text);
    }
}
