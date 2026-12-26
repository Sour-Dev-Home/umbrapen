using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>A paired iPad that comes back while the code shows (docs/find-the-pc-again.md, way 1).</summary>
public sealed partial class WindowModelTests
{
    private const string ScanTitle = "Scan this with your iPad";
    private const string BackTitle = "Your iPad is connected";
    private const string StaysPaired = "An iPad that is already paired stays paired.";
    private const string ScanAnother = "To add another iPad, scan this code.";

    [Fact]
    public void A_paired_iPad_that_comes_back_is_said_and_the_code_stays()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        var code = _window.CodeText;
        Assert.False(_window.IsBack);

        ConnectPaired();
        Refresh();

        Assert.Equal((WindowPage.Code, true), (_window.Page, _window.IsBack));
        Assert.Equal(code, _window.CodeText);
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);
    }

    [Fact]
    public void Done_ends_the_code_at_once_and_not_the_connection()
    {
        IsBackWhileTheCodeShows();
        // One has only the code, and the other one was about to ask.
        var (late, asking) = (Client(), Scan());

        _window.GoHome();

        Assert.Equal((WindowPage.Home, null), (_window.Page, _window.CodeText));
        Assert.NotNull(_server.Status.ConnectedKeyId);
        _server.Receive(late.Init, late);
        Assert.Empty(late.Received);
        asking.Send(_server, seq => new Message.DeviceName(seq, "Stranger"));
        Refresh();
        _connection.Tick();
        Assert.Equal((WindowPage.Home, HomeState.Connected), (_window.Page, _window.Home));
        Assert.Equal((PairingStep.None, true), (_server.Status.Pairing, _connection.IsOpen));
        Assert.Single(_window.Devices);
    }

    [Fact]
    public void The_first_page_comes_when_the_time_ends_with_the_iPad_connected()
    {
        IsBackWhileTheCodeShows();

        _world.NowMicros += 121_000 * World.Ms;
        Refresh();

        Assert.Equal((WindowPage.Home, null), (_window.Page, _window.CodeText));
        Assert.Equal(HomeState.Connected, _window.Home);
        // The next code begins as usual.
        _window.AddDevice();
        Assert.Equal((WindowPage.Code, false), (_window.Page, _window.IsBack));
    }

    [Fact]
    public void An_iPad_that_only_began_to_connect_is_not_back()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);

        // The PC answers whoever knows the id. Only a sealed packet proves the key.
        client.Shake(_server);
        Refresh();
        Assert.Equal((WindowPage.Code, false), (_window.Page, _window.IsBack));

        // The control: that packet makes the difference.
        client.Send(_server, seq => new Message.Ping(seq, 1));
        Refresh();
        Assert.True(_window.IsBack);
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("sleep")]
    public void A_code_that_the_PC_ends_early_leads_to_the_first_page_without_a_word(string end)
    {
        IsBackWhileTheCodeShows();

        if (end == "lock")
            _server.SessionChanged();
        else
            _server.Suspending();
        Refresh();

        Assert.Equal((WindowPage.Home, null, null), (_window.Page, _window.CodeText, _window.Notice));
        Assert.Equal((HomeState.Connected, PairingStep.None), (_window.Home, _server.Status.Pairing));
    }

    /// <summary>
    /// The code is used just before its end. While the server still takes the pen away, the window finds the time over
    /// and leaves the page, so nobody would see the question.
    /// </summary>
    [Theory]
    [InlineData(false, nameof(WindowPage.Expired))]
    [InlineData(true, nameof(WindowPage.Home))]
    public void A_question_that_comes_after_the_page_is_gone_is_refused_and_frees_the_pen(bool isBack, string page)
    {
        PairWithoutConnecting();
        _window.AddDevice();
        // With ticks, or the server takes it for a sleep.
        for (var turn = 0; turn < 1_199; turn++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
        }

        TestClient? drawing = null;
        if (isBack)
            drawing = ConnectPaired();
        var asking = Scan();
        _world.OnInterrupt = () =>
        {
            _world.NowMicros += 101 * World.Ms;
            _window.Refresh();
        };
        asking.Send(_server, seq => new Message.DeviceName(seq, "My iPad"));
        _world.OnInterrupt = null;
        Assert.Equal((page, PairingStep.Question), (_window.Page.ToString(), _server.Status.Pairing));
        asking.Received.Clear();

        Refresh();

        Assert.Equal((page, PairingStep.None), (_window.Page.ToString(), _server.Status.Pairing));
        Assert.Equal((byte)ByeReason.PairingDenied, asking.Messages().OfType<Message.Bye>().Single().Reason);
        drawing ??= ConnectPaired();
        drawing.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0, 100, 100));
        drawing.Send(_server, _world.PenFrame);
        Assert.Contains("PenFrame", _world.Input);
    }

    /// <summary>The answer to a question that came too late is for that one only.</summary>
    [Fact]
    public void A_late_question_never_refuses_the_next_one()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        var first = Scan();
        first.Send(_server, seq => new Message.DeviceName(seq, "My iPad"));
        // The first question is still on its way when the user leaves, and a new code comes.
        _window.GoHome();
        var late = _posted.ToArray();
        _posted.Clear();
        _window.AddDevice();
        var second = Scan();
        second.Send(_server, seq => new Message.DeviceName(seq, "My iPad"));
        Refresh();
        Assert.Equal(WindowPage.Question, _window.Page);

        Assert.All(late, action => action());

        Assert.Equal((WindowPage.Question, PairingStep.Question), (_window.Page, _server.Status.Pairing));
    }

    [Fact]
    public void An_iPad_that_comes_back_in_the_last_moment_counts()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        _world.NowMicros += 121_000 * World.Ms;
        ConnectPaired();

        Refresh();

        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void An_iPad_that_is_lost_again_leaves_the_code_as_it_was()
    {
        IsBackWhileTheCodeShows();

        FallsSilent();

        Assert.Equal((WindowPage.Code, false), (_window.Page, _window.IsBack));
        Assert.NotNull(_window.CodeText);
        ConnectPaired();
        Refresh();
        Assert.True(_window.IsBack);
        FallsSilent();
        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        Assert.Equal(WindowPage.Expired, _window.Page);
    }

    [Fact]
    public void An_iPad_that_had_the_pen_before_the_code_is_no_news_until_it_was_away()
    {
        Connect();
        Refresh();
        _window.AddDevice();
        Assert.False(_window.IsBack);
        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        Assert.Equal(WindowPage.Expired, _window.Page);

        // The server takes the jump of the clock for a sleep, and the session is over.
        _server.Tick();
        ConnectPaired();
        _window.AddDevice();
        Assert.False(_window.IsBack);
        FallsSilent();
        ConnectPaired();
        Refresh();
        Assert.True(_window.IsBack);
    }

    /// <summary>The usual case after a scan: the PC still counts the old connection.</summary>
    [Fact]
    public void An_iPad_that_comes_back_before_it_was_missed_is_news_too()
    {
        Connect();
        Refresh();
        _window.AddDevice();
        Assert.False(_window.IsBack);

        ConnectPaired();
        Refresh();
        Assert.Equal((WindowPage.Code, true), (_window.Page, _window.IsBack));

        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void Another_paired_iPad_that_takes_the_place_of_the_first_is_news()
    {
        Connect();
        byte[] other = [.. Enumerable.Repeat((byte)8, 16)];
        Assert.True(((IDeviceKeys)_store).TryAdd(other, new byte[32], "Other"));
        Refresh();
        _window.AddDevice();
        var second = new TestClient(other, new byte[32]);
        _clients.Add(second);

        // While the first one has the pen, it is sent away.
        second.Shake(_server);
        second.Send(_server, seq => new Message.Ping(seq, 1));
        Refresh();
        Assert.False(_window.IsBack);
        Assert.Equal((byte)ByeReason.Busy, second.Messages().OfType<Message.Bye>().Single().Reason);

        // Without a look of the window in between.
        _server.Disconnect(ByeReason.None);
        var again = new TestClient(other, new byte[32]);
        _clients.Add(again);
        _world.Activate(_server, again);
        Refresh();
        Assert.True(_window.IsBack);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_new_iPad_still_gets_its_question_and_its_place(bool inTheSameMoment)
    {
        PairWithoutConnecting();
        _window.AddDevice();
        ConnectPaired();
        if (!inTheSameMoment)
        {
            Refresh();
            Assert.True(_window.IsBack);
        }

        var client = Scan();
        client.Send(_server, seq => new Message.DeviceName(seq, "My iPad"));
        client.Received.Clear();
        Refresh();

        Assert.Equal((WindowPage.Question, "My iPad", false), (_window.Page, _window.DeviceName, _window.IsBack));
        _world.NowMicros += 500 * World.Ms;
        _window.Answer(allow: true);
        Refresh();
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        Assert.Equal((WindowPage.Paired, 2), (_window.Page, _window.Devices.Count));
        Assert.NotNull(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void A_pause_ends_the_code_and_the_connection()
    {
        IsBackWhileTheCodeShows();

        _window.SetPaused(true);

        Assert.Equal((WindowPage.Home, HomeState.Paused, null), (_window.Page, _window.Home, _window.CodeText));
        Assert.Equal((null, PairingStep.None), (_server.Status.ConnectedKeyId, _server.Status.Pairing));
        Assert.False(_window.IsBack);
    }

    private void IsBackWhileTheCodeShows()
    {
        PairWithoutConnecting();
        _window.AddDevice();
        ConnectPaired();
        Refresh();
        Assert.True(_window.IsBack);
    }

    // Longer than a session lives without a word, with the ticks that the server needs.
    private void FallsSilent()
    {
        for (var turn = 0; turn < 40; turn++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
        }

        Assert.Null(_server.Status.ConnectedKeyId);
        Refresh();
    }

    private void TheCodePageSaysThatAnIPadIsBack()
    {
        _window.Captures.Apply = _ => true;
        PairWithoutConnecting();
        _window.AddDevice();
        ConnectPaired();
        Refresh();
        var texts = DrawEverywhere("code-connected", (width, height) => new PageRenderer(_window, width, height));
        Assert.Equal(
            [BackTitle, $"{ScanAnother} Don't let anyone else scan it.", "Works for another 120 seconds", "Done"], texts);
        AllWordsCanBeReached("code-connected-largest-text");
        _window.GoHome();

        // When Windows doesn't keep the window out of pictures, that is still said.
        _server.Disconnect(ByeReason.None);
        _window.Captures.Apply = _ => false;
        _window.AddDevice();
        ConnectPaired();
        Refresh();
        texts = DrawEverywhere("code-connected-seen", (width, height) => new PageRenderer(_window, width, height));
        Assert.Equal([BackTitle, $"{ScanAnother} {OthersMaySee}", "Works for another 120 seconds", "Done"], texts);
        AllWordsCanBeReached("code-connected-seen-largest-text");
    }

    private void AllWordsCanBeReached(string picture) => WithLargestText(() =>
    {
        var page = Small(picture);
        AssertOnThePage(page, "Done");
        // Still large enough to scan.
        Assert.InRange(page.RectOf(Assert.Single(page.All<Image>())).Height, 180, 248);
        var last = page.All<TextBlock>().Single(t => t.Text == _window.CountdownText);
        var scroll = page.All<ScrollViewer>().First(last.IsDescendantOf);
        scroll.ScrollToEnd();
        _ = page.Render($"{picture}-end");
        Assert.InRange(page.BottomOf(last), page.RectOf(scroll).Top + 1, page.BottomOf(scroll) + 0.5);

        // Whoever is far down the words still sees the next headline: each side begins at its start.
        _server.Disconnect(ByeReason.None);
        BeginsAtItsStart(isBack: false, "lost");
        ConnectPaired();
        BeginsAtItsStart(isBack: true, "again");

        void BeginsAtItsStart(bool isBack, string name)
        {
            Refresh();
            Assert.Equal(isBack, _window.IsBack);
            _ = page.Render($"{picture}-{name}");
            var side = page.All<ScrollViewer>().First();
            Assert.Equal(0, side.VerticalOffset);
            // For its next turn.
            side.ScrollToEnd();
            side.UpdateLayout();
            Assert.True(side.VerticalOffset > 0);
        }
    });

    /// <summary>Only the words change: the code and the button keep their place and their size.</summary>
    private void NothingMovesWhenAnIPadIsBack()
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
                WithLargestText(() => Compare(width, height, 2.25));
            }

            void Compare(int width, int height, double text)
            {
                // The PC answers one iPad only so often.
                _world.NowMicros += 60_000 * World.Ms;
                _window.AddDevice();
                var page = new PageRenderer(_window, width, height);
                var before = Places(page, "Cancel");
                ConnectPaired();
                Refresh();
                var back = Places(page, "Done");
                _server.Disconnect(ByeReason.None);
                Refresh();
                var lost = Places(page, "Cancel");
                _window.GoHome();
                if (before != back || before != lost)
                    moved.Add($"{width} x {height}, text {text}, seen {canBeSeen}: {before} {back} {lost}");
            }
        }

        Assert.True(moved is [], string.Join("; ", moved));

        static (Rect Code, Rect Button) Places(PageRenderer page, string button)
        {
            _ = page.Render("code-in-place");
            return (page.RectOf(Assert.Single(page.All<Image>())), page.RectOf(page.Named(button)));
        }
    }

    private void AnIPadThatIsBackIsSaidOnceAndTheKeyboardStays()
    {
        _window.Captures.Apply = _ => true;
        PairWithoutConnecting();
        var page = new PageRenderer(_window, SmallWidth, SmallHeight);
        using var root = page.InHiddenWindow();
        _window.AddDevice();
        _ = page.Render("code-says");
        var said = new List<string>();
        Assert.Single(page.All<CodePage>()).Announce = text => said.Add(text.Text);
        Assert.Contains(StaysPaired, page.All<TextBlock>().Select(t => t.Text));
        var button = page.Named("Cancel");
        Assert.True(button.Focus());

        ConnectPaired();
        Refresh();
        Drain();
        _world.NowMicros += 1_000 * World.Ms;
        Refresh();
        _ = page.Render("code-says-connected");

        Assert.Equal([BackTitle], said);
        Assert.Equal(
            AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(Assert.Single(page.All<Headline>())));
        Assert.Same(button, page.Named("Done"));
        Assert.Equal("Done", new ButtonAutomationPeer((Button)button).GetName());
        Assert.True(button.IsKeyboardFocused);

        Click((Button)button);
        Refresh();
        Drain();
        Assert.Equal(WindowPage.Home, _window.Page);
        _window.AddDevice();
        Drain();
        Assert.Equal([BackTitle], said);
    }

    /// <summary>Who scrolls the words by the keyboard isn't thrown out when fewer words come.</summary>
    private void TheKeyboardStaysInTheWordsBesideTheCode()
    {
        _window.Captures.Apply = _ => true;
        PairWithoutConnecting();
        var page = new PageRenderer(_window, SmallWidth, SmallHeight);
        using var root = page.InHiddenWindow();
        _window.AddDevice();
        _ = page.Render("code-scrolled");
        var scan = page.All<ScrollViewer>().First();
        Assert.True(scan.ScrollableHeight > 0);
        Assert.True(scan.Focus());

        ConnectPaired();
        Refresh();
        _ = page.Render("code-scrolled-connected");
        var back = page.All<ScrollViewer>().First();
        Assert.NotSame(scan, back);
        Assert.True(back.IsKeyboardFocused);

        _server.Disconnect(ByeReason.None);
        Refresh();
        _ = page.Render("code-scrolled-lost");
        Assert.True(scan.IsKeyboardFocused);
    }
}
