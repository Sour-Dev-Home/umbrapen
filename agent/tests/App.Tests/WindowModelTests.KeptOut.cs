using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Umbrapen.Core;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What the window says while something keeps the iPad out (docs/own-network-check.md, step 4).</summary>
public sealed partial class WindowModelTests
{
    private const string NotAccepting =
        "Umbrapen can't take connections right now. Choose Add iPad to try again. If that doesn't help, restart Windows.";

    private const string NotAcceptingTheCode =
        "Umbrapen can't take connections right now. Choose Cancel, then ask for a new code. If that doesn't help, restart Windows.";

    private const string NotAcceptingAfterTheCode =
        "Umbrapen can't take connections right now. Choose Show a new code to try again. If that doesn't help, restart Windows.";

    private const string AddingDisconnects =
        "Umbrapen can't take new connections right now. Add iPad would disconnect the iPad that is connected.";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_outside_sender_is_said_once_while_the_code_shows_or_the_PC_waits(bool isCode)
    {
        PairWithoutConnecting();
        Begin(isCode);
        Assert.Null(_window.KeptOutText);
        var (page, code) = (_window.Page, _window.CodeText);
        var said = Said();

        _network.RefuseFromOutside();
        Refresh();
        _network.RefuseFromOutside();
        Refresh();

        Assert.Equal([ProblemTexts.FromOutside], said);
        // The code is still there, and nothing else has changed.
        Assert.Equal((page, code, null), (_window.Page, _window.CodeText, _window.Notice));
        // It never asks for the user near the clock.
        Assert.False(_window.Tells(nameof(WindowModel.KeptOutText)));
    }

    [Fact]
    public void Something_on_the_PC_itself_is_never_said()
    {
        PairWithoutConnecting();
        foreach (var isCode in new[] { true, false })
        {
            Begin(isCode);
            _network.RefuseFromThePc();
            Refresh();
            Assert.Null(_window.KeptOutText);
            _window.GoHome();
        }

        Assert.Equal(2, _connection.Refused.All);
    }

    [Fact]
    public void An_outside_sender_at_any_other_time_is_never_said_and_not_later_either()
    {
        PairWithoutConnecting();
        var said = Said();
        _window.ConnectDevice();
        IsConnectedAfterTheWait();

        _network.RefuseFromOutside();
        Refresh();
        FallsSilent();
        Assert.Equal(HomeState.Waiting, _window.Home);
        _window.SetPaused(true);
        _network.RefuseFromOutside();
        Refresh();
        _window.SetPaused(false);
        Begin(isCode: true);

        Assert.Empty(said);
        _network.RefuseFromOutside();
        Refresh();
        Assert.Equal([ProblemTexts.FromOutside], said);
    }

    /// <summary>
    /// A stranger sends without end: one message, no line in the log and no event but that one, however many come.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_flood_from_outside_changes_the_window_once_and_leaves_no_line(bool isCode)
    {
        PairWithoutConnecting();
        Begin(isCode);
        Refresh();
        // The control: this one is a line.
        _log.Add(LogEvent.Started);
        Assert.Single(_log.Read()!);
        var before = File.ReadAllBytes(LogPath);
        var changes = new List<string?>();
        _window.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        var noticed = 0;
        _window.Noticed += () => noticed++;

        // Without time passing, so that only the stranger can change anything.
        for (var i = 0; i < 2_000; i++)
        {
            _network.RefuseFromOutside(5_000);
            Refresh();
        }

        Assert.Equal([nameof(WindowModel.KeptOutText)], changes);
        Assert.Equal(0, noticed);
        Assert.NotNull(_log.Read());
        Assert.Equal(before, File.ReadAllBytes(LogPath));
        _window.OpenReport();
        Assert.Contains(
            "Connections turned away since Umbrapen started: 100 or more", _window.ProblemReport!.Text,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("close the window beside the code")]
    [InlineData("close the window")]
    public void A_closed_message_does_not_come_back_before_the_next_code(string end)
    {
        // It was here a moment ago, so the port stays open for it.
        PairWithoutConnecting();
        _window.ConnectDevice();
        IsConnectedAfterTheWait();
        FallsSilent();
        if (end != "close the window")
            _window.AddDevice();
        _network.RefuseFromOutside();
        Refresh();
        Assert.NotNull(_window.KeptOutText);

        if (end == "cancel")
            _window.GoHome();
        else
            _window.CloseWindow();

        Assert.Null(_window.KeptOutText);
        _connection.Tick();
        _network.RefuseFromOutside();
        Refresh();
        Assert.Equal((WindowPage.Home, HomeState.Waiting, null), (_window.Page, _window.Home, _window.KeptOutText));
        _window.AddDevice();
        _network.RefuseFromOutside();
        Refresh();
        Assert.NotNull(_window.KeptOutText);
    }

    [Fact]
    public void A_message_that_nobody_saw_yet_is_there_when_the_first_page_comes_back()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _window.OpenDevices();
        _network.RefuseFromOutside();
        Refresh();

        _window.GoHome();
        Refresh();

        Assert.Equal(ProblemTexts.FromOutside, _window.KeptOutText);
    }

    [Fact]
    public void Who_was_turned_away_is_still_said_when_the_wait_ran_out_and_ends_with_the_next_one()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _network.RefuseFromOutside();
        Refresh();

        _world.NowMicros += Connection.WaitingUs;
        _connection.Tick();
        Refresh();

        Assert.Equal(("Stopped waiting", ProblemTexts.FromOutside), (_window.HomeTitle, _window.KeptOutText));
        ButtonsSettle();
        _window.ConnectDevice();
        Assert.Null(_window.KeptOutText);
    }

    [Fact]
    public void A_notice_stays_above_who_was_turned_away()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _window.Report("Something more important.");

        _network.RefuseFromOutside();
        Refresh();

        Assert.Equal(
            ("Something more important.", ProblemTexts.FromOutside), (_window.Notice, _window.KeptOutText));
    }

    [Theory]
    [InlineData(true, NotAcceptingTheCode)]
    [InlineData(false, NotAccepting)]
    public void A_port_that_takes_no_connections_is_said_once_and_the_next_click_helps(bool isCode, string text)
    {
        PairWithoutConnecting();
        Begin(isCode);
        // Less important, so it makes room.
        _network.RefuseFromOutside();
        Refresh();
        var said = Said();
        var tray = Tray();

        // A stranger may be the cause, and may do it again and again.
        for (var i = 0; i < 50; i++)
        {
            _network.IsBroken = i % 2 == 0;
            _network.RefuseFromOutside();
            Refresh();
            _connection.Tick();
        }

        Assert.Equal([text], said);
        Assert.Equal([text], tray);
        Assert.Single(_log.Read()!, line => line.What == LogEvent.NotAccepting);
        // It closes nothing by itself.
        Assert.Single(_network.Opened);
        Assert.Equal(isCode ? WindowPage.Code : WindowPage.Home, _window.Page);

        _network.IsBroken = true;
        if (isCode)
            _window.GoHome();
        _window.AddDevice();

        Assert.Equal((2, 1), (_network.Opened.Count, _network.OpenPorts));
        Assert.Equal((WindowPage.Code, null), (_window.Page, _window.KeptOutText));
    }

    [Fact]
    public void A_port_that_breaks_after_an_iPad_came_and_went_is_said_again()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _network.IsBroken = true;
        Refresh();
        Assert.Equal(NotAccepting, _window.KeptOutText);

        _network.IsBroken = false;
        IsConnectedAfterTheWait();
        Assert.Null(_window.KeptOutText);
        _network.IsBroken = true;
        FallsSilent();

        Assert.Equal((HomeState.Waiting, NotAccepting), (_window.Home, _window.KeptOutText));
    }

    /// <summary>"Add iPad" would end its connection, so nobody is sent there, and the list says what it would do.</summary>
    [Fact]
    public void While_an_iPad_is_connected_a_broken_port_only_warns_beside_Add_iPad()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();
        Refresh();
        Assert.Null(_window.AddingText);

        _network.IsBroken = true;
        Refresh();

        Assert.Equal((null, null, AddingDisconnects), (_window.KeptOutText, _window.Notice, _window.AddingText));
        Assert.DoesNotContain(_log.Read()!, line => line.What == LogEvent.NotAccepting);
        // It works again, but the words don't come and go with it.
        _network.IsBroken = false;
        _world.NowMicros += 9_000 * World.Ms;
        Refresh();
        Assert.Equal(AddingDisconnects, _window.AddingText);
        _world.NowMicros += 2_000 * World.Ms;
        Refresh();
        Assert.Null(_window.AddingText);

        // The control: that is what the click does.
        _network.IsBroken = true;
        Refresh();
        Assert.NotNull(_server.Status.ConnectedKeyId);
        _window.AddDevice();
        Assert.Equal((null, null), (_server.Status.ConnectedKeyId, _window.AddingText));
    }

    [Fact]
    public void An_iPad_that_comes_back_beside_the_code_takes_the_message_away_for_good()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        _network.RefuseFromOutside();
        Refresh();
        Assert.NotNull(_window.KeptOutText);

        ConnectPaired();
        Refresh();
        Assert.Equal((true, null), (_window.IsBack, _window.KeptOutText));
        FallsSilent();
        _network.RefuseFromOutside();
        Refresh();

        Assert.Equal((false, null), (_window.IsBack, _window.KeptOutText));
    }

    /// <summary>One iPad draws, and a second one is to be added.</summary>
    [Fact]
    public void Beside_the_code_the_second_iPads_refusal_is_said_while_the_first_one_has_the_pen()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        IsConnectedAfterTheWait();
        _window.AddDevice();
        Refresh();

        _network.RefuseFromOutside();
        // Its advice would disconnect the first one.
        _network.IsBroken = true;
        Refresh();

        Assert.Equal(ProblemTexts.FromOutside, _window.KeptOutText);
        Assert.Equal((true, false), (_window.IsConnected, _window.IsBack));
        Assert.DoesNotContain(_log.Read()!, line => line.What == LogEvent.NotAccepting);

        // Without the first one it may be said.
        FallsSilent();
        Assert.Equal(NotAcceptingTheCode, _window.KeptOutText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fault_that_is_over_for_a_while_is_no_longer_said_and_makes_room(bool isCode)
    {
        PairWithoutConnecting();
        Begin(isCode);
        KeepsOut(isBroken: true);
        var said = Said();
        _network.RefuseFromOutside();

        // Not when it comes and goes.
        for (var i = 0; i < 5; i++)
        {
            _network.IsBroken = false;
            Passes(9_000);
            Assert.StartsWith("Umbrapen can't take connections", _window.KeptOutText, StringComparison.Ordinal);
            _network.IsBroken = true;
            Refresh();
        }

        _network.IsBroken = false;
        Passes(10_000);

        Assert.Equal(ProblemTexts.FromOutside, _window.KeptOutText);
        // A stranger may be the cause of the next one, so only one that lasts is said, and gives the place back.
        _network.IsBroken = true;
        Refresh();
        Assert.Equal([ProblemTexts.FromOutside], said);
        Passes(10_000);
        _network.IsBroken = false;
        Passes(10_000);
        Assert.Equal(
            [ProblemTexts.FromOutside, isCode ? NotAcceptingTheCode : NotAccepting, ProblemTexts.FromOutside], said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Who_was_turned_away_is_said_again_when_the_fault_that_took_its_place_is_over(bool isCode)
    {
        PairWithoutConnecting();
        Begin(isCode);
        KeepsOut(isBroken: false);
        var said = Said();
        KeepsOut(isBroken: true);

        _network.IsBroken = false;
        Passes(10_000);

        Assert.Equal([isCode ? NotAcceptingTheCode : NotAccepting, ProblemTexts.FromOutside], said);
        Assert.Equal(ProblemTexts.FromOutside, _window.KeptOutText);
    }

    [Fact]
    public void Who_was_turned_away_is_not_said_again_after_a_fault_when_it_was_closed_before()
    {
        PairWithoutConnecting();
        Begin(isCode: false);
        KeepsOut(isBroken: false);
        _window.CloseWindow();
        KeepsOut(isBroken: true);
        Assert.Equal(NotAccepting, _window.KeptOutText);

        _network.IsBroken = false;
        Passes(10_000);

        Assert.Null(_window.KeptOutText);
    }

    /// <summary>Its own side of the page says that it is back, and neither message comes again.</summary>
    [Fact]
    public void An_iPad_that_comes_back_beside_the_code_during_a_fault_takes_both_messages_away()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        KeepsOut(isBroken: false);
        KeepsOut(isBroken: true);

        ConnectPaired();
        Refresh();
        Assert.Equal((true, null), (_window.IsBack, _window.KeptOutText));
        _network.IsBroken = false;
        Passes(10_000);

        Assert.Null(_window.KeptOutText);
    }

    /// <summary>A stranger may be the cause, so there is an end to it.</summary>
    [Theory]
    [InlineData(true, NotAcceptingTheCode)]
    [InlineData(false, NotAccepting)]
    public void After_a_short_fault_one_that_lasts_is_said_once_more_and_no_third_one(bool isCode, string text)
    {
        PairWithoutConnecting();
        Begin(isCode);
        var said = Said();
        var tray = Tray();
        KeepsOut(isBroken: true);
        Works();
        Assert.Null(_window.KeptOutText);

        // Neither of these two lasts.
        for (var i = 0; i < 2; i++)
        {
            KeepsOut(isBroken: true);
            Passes(9_000);
            Assert.Null(_window.KeptOutText);
            _network.IsBroken = false;
            Refresh();
        }

        KeepsOut(isBroken: true);
        Passes(9_999);
        Assert.Null(_window.KeptOutText);
        Passes(1);
        Assert.Equal(text, _window.KeptOutText);
        Passes(5_000);
        Works();
        Assert.Null(_window.KeptOutText);

        KeepsOut(isBroken: true);
        Passes(30_000);

        Assert.Null(_window.KeptOutText);
        Assert.Equal([text, text], said);
        Assert.Equal([text, text], tray);
        Assert.Equal(2, _log.Read()!.Count(line => line.What == LogEvent.NotAccepting));

        void Works()
        {
            _network.IsBroken = false;
            Passes(10_000);
        }
    }

    [Fact]
    public void Other_words_for_the_same_fault_are_no_news_near_the_clock()
    {
        _window.AddDevice();
        var tray = Tray();
        KeepsOut(isBroken: true);

        Passes(121_000);
        _connection.Tick();
        Refresh();

        Assert.Equal((WindowPage.Expired, NotAcceptingAfterTheCode), (_window.Page, _window.KeptOutText));
        Assert.Equal([NotAcceptingTheCode], tray);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("close the window")]
    public void A_fault_that_lasts_is_said_again_on_the_first_page(string end)
    {
        // It was here a moment ago, so the port stays open for it.
        PairWithoutConnecting();
        _window.ConnectDevice();
        IsConnectedAfterTheWait();
        FallsSilent();
        _window.AddDevice();
        KeepsOut(isBroken: true);
        Assert.Equal(NotAcceptingTheCode, _window.KeptOutText);

        if (end == "cancel")
            _window.GoHome();
        else
            _window.CloseWindow();

        Refresh();
        // Not yet: usually the port closes with the code, a moment later.
        Assert.Equal((HomeState.Waiting, null), (_window.Home, _window.KeptOutText));
        _connection.Tick();
        Passes(2_000);
        Assert.Equal((HomeState.Waiting, NotAccepting), (_window.Home, _window.KeptOutText));
        _window.CloseWindow();
        Refresh();
        Assert.Equal(NotAccepting, _window.KeptOutText);
    }

    [Theory]
    [InlineData(false, ProblemTexts.FromOutside)]
    [InlineData(true, NotAcceptingAfterTheCode)]
    public void When_the_code_runs_out_the_message_stays_until_the_page_is_left(bool isBroken, string text)
    {
        _window.AddDevice();
        KeepsOut(isBroken);

        Passes(121_000);
        _connection.Tick();
        Refresh();

        Assert.Equal((WindowPage.Expired, text), (_window.Page, _window.KeptOutText));
        _window.GoHome();
        Refresh();
        Assert.Equal((HomeState.Add, null), (_window.Home, _window.KeptOutText));
    }

    [Fact]
    public void Nothing_is_said_on_the_page_that_has_no_Add_iPad()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        KeepsOut(isBroken: true);
        Passes(Connection.WaitingUs / World.Ms);
        _connection.Tick();
        Refresh();
        Assert.Equal(("Stopped waiting", NotAccepting), (_window.HomeTitle, _window.KeptOutText));

        Assert.True(_store.Remove([.. Enumerable.Repeat((byte)7, 16)]));
        Refresh();

        Assert.Equal(("Add your iPad", null), (_window.HomeTitle, _window.KeptOutText));
    }

    private void Passes(long ms)
    {
        _world.NowMicros += ms * World.Ms;
        Refresh();
    }

    // The connection looks once a second, and the wait is over with its next look.
    private void IsConnectedAfterTheWait()
    {
        ConnectPaired();
        _connection.Tick();
        Refresh();
        Assert.Equal(HomeState.Connected, _window.Home);
    }

    private void Begin(bool isCode)
    {
        if (isCode)
            _window.AddDevice();
        else
            _window.ConnectDevice();
        Assert.Equal((isCode, true), (_window.Page == WindowPage.Code, _connection.IsOpen));
    }

    /// <summary>Every message from now on, each time that it comes.</summary>
    private List<string> Said()
    {
        var said = new List<string>();
        _window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WindowModel.KeptOutText) && _window.KeptOutText is { } text)
                said.Add(text);
        };
        return said;
    }

    /// <summary>Those that would show near the clock while nobody sees the window.</summary>
    private List<string> Tray()
    {
        var told = new List<string>();
        _window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WindowModel.KeptOutText) && _window.Tells(e.PropertyName))
                told.Add(_window.KeptOutText!);
        };
        return told;
    }

    /// <summary>For the pictures: both messages beside the code and on the first page, and the warning in the list.</summary>
    private void WhatKeepsAnIPadOutIsShown()
    {
        _window.Captures.Apply = _ => true;
        PairWithoutConnecting();
        foreach (var isBroken in new[] { false, true })
        {
            var name = isBroken ? "broken" : "outside";
            _window.AddDevice();
            KeepsOut(isBroken);
            var texts = Draw($"kept-out-code-{name}");
            Assert.Equal(
                [
                    isBroken ? NotAcceptingTheCode : ProblemTexts.FromOutside,
                    "Scan it inside the Umbrapen app, and don't let anyone else scan it.", StaysPaired,
                    "Works for another 120 seconds", "Cancel",
                ],
                texts);
            WhatIsSaidBesideTheCodeIsInView();
            AllWordsBesideTheCodeCanBeReached($"kept-out-code-{name}-end");

            // With the server's turns, or the page would say that Umbrapen has fallen behind.
            for (var turn = 0; turn < 1_210; turn++)
            {
                _world.NowMicros += 100 * World.Ms;
                _server.Tick();
            }

            Refresh();
            _connection.Tick();
            Refresh();
            texts = Draw($"kept-out-expired-{name}");
            Assert.Equal(
                [isBroken ? NotAcceptingAfterTheCode : ProblemTexts.FromOutside, "The code has expired"], texts.Take(2));
            _window.GoHome();

            _window.ConnectDevice();
            KeepsOut(isBroken);
            texts = Draw($"kept-out-waiting-{name}");
            Assert.Equal([isBroken ? NotAccepting : ProblemTexts.FromOutside, "Waiting for your iPad"], texts.Take(2));
            _window.StopWaiting();
        }

        // When Windows doesn't keep the window out of pictures, that is still said.
        _window.Captures.Apply = _ => false;
        _window.AddDevice();
        KeepsOut(isBroken: false);
        Assert.Contains(
            "Others may see this code: stop sharing or recording your screen. Scan it inside the Umbrapen app, and don't "
            + "let anyone else scan it.",
            Draw("kept-out-code-seen"));
        WhatIsSaidBesideTheCodeIsInView();
        AllWordsBesideTheCodeCanBeReached("kept-out-code-seen-end");
        _window.GoHome();
        ButtonsSettle();

        _window.ConnectDevice();
        IsConnectedAfterTheWait();
        _window.OpenDevices();
        KeepsOut(isBroken: true);
        Assert.Contains(AddingDisconnects, Draw("kept-out-list"));
        _window.GoHome();

        // Its text, as a click on "Connect iPad" brings it.
        _server.Disconnect(ByeReason.None);
        _network.IsBroken = false;
        _network.Network = new HomeNetwork.Several();
        // Ends the wait for the iPad that was lost, and with it "Stop waiting".
        _connection.Tick();
        Refresh();
        ButtonsSettle();
        _window.ConnectDevice();
        Assert.Contains(ProblemTexts.Of(ConnectionProblem.SeveralNetworks), Draw("home-problem-SeveralNetworks"));

        IReadOnlyList<string> Draw(string name)
        {
            // The message takes the headline's place beside the code.
            var texts = DrawEverywhere(
                name, (width, height) => new PageRenderer(_window, width, height), _window.Page != WindowPage.Code);
            Assert.All(texts, PlainWordsTests.AssertPlain);
            return texts;
        }
    }

    /// <summary>Its first words, without scrolling, also in the lowest window and with the largest text.</summary>
    private void WhatIsSaidBesideTheCodeIsInView()
    {
        foreach (var (width, height) in new[] { (384, 561), (SmallWidth, SmallHeight), (384, 393) })
        {
            Check(lines: 3);
            WithLargestText(() => Check(lines: 1));

            void Check(int lines)
            {
                var page = new PageRenderer(_window, width, height);
                _ = page.Render("kept-out-in-view");
                var said = Assert.Single(page.All<NewsText>());
                var scroll = page.All<ScrollViewer>().First(said.IsDescendantOf);
                var end = page.RectOf(said).Top + Math.Min(lines * said.FontSize * 1.3, said.ActualHeight);
                Assert.True(
                    end <= page.BottomOf(scroll) + 0.5,
                    $"{width} x {height}, {lines}: ends at {end}, and the view at {page.BottomOf(scroll)}");
            }
        }
    }

    // Its button does nothing in its first moment, and neither does the one that takes its place.
    private void StopsWaiting()
    {
        ButtonsSettle();
        _window.StopWaiting();
        Assert.NotEqual(HomeState.Waiting, _window.Home);
        ButtonsSettle();
    }

    private void KeepsOut(bool isBroken)
    {
        if (isBroken)
            _network.IsBroken = true;
        else
            _network.RefuseFromOutside();
        Refresh();
    }

    private void AllWordsBesideTheCodeCanBeReached(string picture) => WithLargestText(() =>
    {
        var page = Small(picture);
        AssertOnThePage(page, "Cancel");
        Assert.InRange(page.RectOf(Assert.Single(page.All<Image>())).Height, 180, 248);
        var last = page.All<TextBlock>().Single(t => t.Text == _window.CountdownText);
        var scroll = page.All<ScrollViewer>().First(last.IsDescendantOf);
        scroll.ScrollToEnd();
        _ = page.Render(picture);
        Assert.InRange(page.BottomOf(last), page.RectOf(scroll).Top + 1, page.BottomOf(scroll) + 0.5);
    });

    /// <summary>The code, the headline and the buttons keep their place when a message comes and goes.</summary>
    private void NothingMovesWhenSomethingKeepsTheIPadOut()
    {
        var moved = new List<string>();
        PairWithoutConnecting();
        foreach (var canBeSeen in new[] { false, true })
        {
            _window.Captures.Apply = _ => !canBeSeen;
            foreach (var (width, height) in new[]
            {
                (384, 561), (SmallWidth, SmallHeight), (384, 393), (450, 561), (560, 561), (900, 800),
            })
            {
                Compare(width, height, 1);
                WithLargestText(() => Compare(width, height, LargestText));
            }

            void Compare(int width, int height, double text)
            {
                _window.AddDevice();
                var page = new PageRenderer(_window, width, height);
                _ = page.Render("kept-out-in-place");
                // As in a release, whose usual words are shorter: then they no longer keep the room by themselves.
                var code = Assert.Single(page.All<CodePage>());
                foreach (var words in new[] { (TextBlock)code.FindName("Words"), (TextBlock)code.FindName("WordsWhenSeen") })
                    words.Text = words.Text.Replace(" For the test page, use the Camera app.", "", StringComparison.Ordinal);
                var before = Places(page);
                KeepsOut(isBroken: false);
                var outside = Places(page);
                KeepsOut(isBroken: true);
                var broken = Places(page);
                _window.GoHome();
                if (before != outside || before != broken)
                    moved.Add($"{width} x {height}, text {text}, seen {canBeSeen}: {before} {outside} {broken}");
            }
        }

        // The first page in its usual size.
        _window.ConnectDevice();
        var home = new PageRenderer(_window);
        var (headline, button) = Home();
        KeepsOut(isBroken: false);
        // Not to the last digit: the layout adds up the same heights in another order.
        if (Home() is var now && !(Near(now.Headline, headline) && Near(now.Button, button)))
            moved.Add($"home: {headline} {button} {now}");
        Assert.True(moved is [], string.Join("; ", moved));

        static bool Near(Rect one, Rect other) =>
            Math.Abs(one.X - other.X) < 0.5 && Math.Abs(one.Y - other.Y) < 0.5
            && Math.Abs(one.Width - other.Width) < 0.5 && Math.Abs(one.Height - other.Height) < 0.5;

        static (Rect Code, Rect Button) Places(PageRenderer page)
        {
            _ = page.Render("kept-out-in-place");
            return (page.RectOf(Assert.Single(page.All<Image>())), page.RectOf(page.Named("Cancel")));
        }

        (Rect Headline, Rect Button) Home()
        {
            _ = home.Render("kept-out-home-in-place");
            return (home.RectOf(Assert.Single(home.All<Headline>())), home.RectOf(home.Named("Stop waiting")));
        }
    }

    /// <summary>Who has scrolled down sees it, unless a notice is there, which says more.</summary>
    private void WhatKeepsAnIPadOutComesIntoView() => WithLargestText(() =>
    {
        PairWithoutConnecting();
        foreach (var (isCode, notice) in new[] { (false, null), (false, "Something more important."), (true, null) })
        {
            var page = new PageRenderer(_window, 384, 393);
            using var root = page.InHiddenWindow();
            Begin(isCode);
            if (notice is not null)
                _window.Report(notice);
            Refresh();
            _ = page.Render("kept-out-scrolled");
            FrameworkElement words = isCode
                ? page.All<TextBlock>().Single(t => t.Text == StaysPaired) : page.All<Headline>().Single();
            var scroll = page.All<ScrollViewer>().First(words.IsDescendantOf);
            // Not ScrollToEnd, which stays at the end when the page grows.
            scroll.ScrollToVerticalOffset(scroll.ScrollableHeight);
            _ = page.Render("kept-out-scrolled");
            var before = scroll.VerticalOffset;
            Assert.True(before > 0);

            KeepsOut(isBroken: false);
            Drain();
            _ = page.Render("kept-out-scrolled");
            Drain();

            if (notice is not null)
            {
                Assert.Equal(before, scroll.VerticalOffset);
            }
            else
            {
                var top = page.RectOf(Assert.Single(page.All<NewsText>())).Top;
                Assert.InRange(top, page.RectOf(scroll).Top - 0.5, page.BottomOf(scroll) - 20);
            }

            _window.GoHome();
            StopsWaiting();
        }
    });

    /// <summary>The main window gets a handle here, but nothing shows it.</summary>
    private void ClosingTheWindowEndsWhatIsSaidAboutAStranger()
    {
        PairWithoutConnecting();
        var main = new MainWindow(_window);
        _ = new WindowInteropHelper(main).EnsureHandle();
        var hidden = 0;
        main.Hidden += () => hidden++;
        _window.ConnectDevice();
        KeepsOut(isBroken: false);
        Assert.NotNull(_window.KeptOutText);

        main.Close();

        Assert.Equal((1, null, HomeState.Waiting), (hidden, _window.KeptOutText, _window.Home));
        Assert.False(main.IsVisible);
        main.IsQuitting = true;
        main.Close();
        Assert.Equal(1, hidden);
    }

    /// <summary>On every page: once for each message, only on the open page, and the keyboard stays where it was.</summary>
    private void WhatKeepsAnIPadOutIsReadOutOnceAndTheKeyboardStays()
    {
        PairWithoutConnecting();
        var page = new PageRenderer(_window, SmallWidth, SmallHeight);
        using var root = page.InHiddenWindow();
        var said = new List<string>();
        _ = page.Render("kept-out-says");
        Assert.Single(page.All<HomePage>()).KeptOutWords.Announce = text => said.Add($"home: {Of(text)}");
        _window.AddDevice();
        _ = page.Render("kept-out-says");
        Assert.Single(page.All<CodePage>()).KeptOutWords.Announce = text => said.Add($"code: {Of(text)}");

        Check(page.Named("Cancel"), $"code: {ProblemTexts.FromOutside}", $"code: {NotAcceptingTheCode}");
        _network.IsBroken = false;
        _window.GoHome();
        Drain();
        _window.ConnectDevice();
        _ = page.Render("kept-out-says");
        Assert.Empty(said);
        Check(page.Named("Stop waiting"), $"home: {ProblemTexts.FromOutside}", $"home: {NotAccepting}");

        // What came while another page was open is said when the first page is back, and not a second time.
        _network.IsBroken = false;
        StopsWaiting();
        _window.ConnectDevice();
        _window.OpenDevices();
        KeepsOut(isBroken: false);
        Drain();
        Assert.Empty(said);
        for (var i = 0; i < 2; i++)
        {
            _window.GoHome();
            Drain();
            Assert.Equal([$"home: {ProblemTexts.FromOutside}"], said);
            _window.OpenDevices();
        }

        said.Clear();
        IsConnectedAfterTheWait();
        _ = page.Render("kept-out-says");
        Assert.Single(page.All<DevicesPage>()).AddingWords.Announce = text => said.Add($"list: {Of(text)}");
        // It comes and goes, and is said once while the list is open.
        for (var i = 0; i < 3; i++)
        {
            KeepsOut(isBroken: true);
            _network.IsBroken = false;
            Passes(11_000);
            Drain();
        }

        Assert.Equal([$"list: {AddingDisconnects}"], said);

        void Check(UIElement button, params string[] expected)
        {
            Assert.True(button.Focus());
            foreach (var isBroken in new[] { false, true })
            {
                KeepsOut(isBroken);
                KeepsOut(isBroken);
                Drain();
            }

            Assert.Equal(expected, said);
            Assert.Same(button, Keyboard.FocusedElement);
            said.Clear();
        }

        static string Of(TextBlock text)
        {
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(text));
            Assert.Equal(Visibility.Visible, text.Visibility);
            return text.Text;
        }
    }
}
