using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What single parts of the pages do. Part of the one test that has the WPF application.</summary>
public sealed partial class WindowModelTests
{
    private const double LargestText = 2.25;

    // 63 letters and spaces. In the largest text each word takes a line of its own.
    private const string LongNameWithSpaces = "WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW WWWWWWW";

    /// <summary>All of them, also after one has failed.</summary>
    private static void ThePartsOfThePages()
    {
        var failed = new List<string>();
        foreach (var (name, check) in new (string, Action<WindowModelTests>)[]
        {
            ("crash height", _ => TheCrashMessageIsAsTallAsItsWords()),
            ("filling part", _ => ThePartThatFillsAsksForNothing()),
            ("lit state", _ => TheLitStateNeedsNoMovement()),
            ("next button", t => t.TheKeyboardGoesOnWithTheNextButton()),
            ("code gap", t => t.TheTimeLeftStandsApartFromTheWarning()),
            ("iPad back", t => t.TheCodePageSaysThatAnIPadIsBack()),
            ("iPad back, said", t => t.AnIPadThatIsBackIsSaidOnceAndTheKeyboardStays()),
            ("iPad back, scrolled", t => t.TheKeyboardStaysInTheWordsBesideTheCode()),
            ("iPad back, in place", t => t.NothingMovesWhenAnIPadIsBack()),
            ("kept out", t => t.WhatKeepsAnIPadOutIsShown()),
            ("kept out, said", t => t.WhatKeepsAnIPadOutIsReadOutOnceAndTheKeyboardStays()),
            ("kept out, in view", t => t.WhatKeepsAnIPadOutComesIntoView()),
            ("kept out, window closed", t => t.ClosingTheWindowEndsWhatIsSaidAboutAStranger()),
            ("kept out, in place",t => t.NothingMovesWhenSomethingKeepsTheIPadOut()),
            ("waiting pencil", t => t.ThePencilHasRoomWhileThePcWaits()),
            ("moving pencil", t => t.ThePencilMovesWithTheConnection()),
            ("tray", t => t.TheTraySaysWhatTheWindowSays()),
            ("pairing question", t => t.ThePairingQuestionKeepsTheNameApart()),
            ("danger", t => t.TheMirrorQuestionShowsTheDangerInTheLargestText("Studio")),
            ("danger, long name", t => t.TheMirrorQuestionShowsTheDangerInTheLargestText(new string('W', 64))),
            ("danger, long name with spaces", t => t.TheMirrorQuestionShowsTheDangerInTheLargestText(LongNameWithSpaces)),
            ("pairing question, long name", t => t.ThePairingQuestionKeepsALongNameShort(new string('W', 64))),
            ("pairing question, spaces", t => t.ThePairingQuestionKeepsALongNameShort(LongNameWithSpaces)),
            ("growing", t => t.TheWindowGrowsForTheQuestionAndBack()),
            ("two seconds", t => t.TheTwoSecondsStay()),
            ("hint, screen", t => t.TheHintCanBeReadAndHeard(isPairing: false)),
            ("hint, pairing", t => t.TheHintCanBeReadAndHeard(isPairing: true)),
            ("warning passed",t => t.WhoeverPassedTheWarningIsSentBack()),
            ("next question", t => t.TheNextQuestionStartsAgain()),
            ("not stuck, screen", t => t.NobodyIsStuckAtTheWarning(isPairing: false)),
            ("not stuck, pairing", t => t.NobodyIsStuckAtTheWarning(isPairing: true)),
            ("number", t => t.TheNumberStandsBesideTheName("Studio")),
            ("number, long name", t => t.TheNumberStandsBesideTheName(new string('W', 64))),
            ("number, spaces", t => t.TheNumberStandsBesideTheName(LongNameWithSpaces)),
            ("number, imitated", t => t.ANameCannotImitateTheNumber()),
        }.Concat(NamesAndRooms()))
        {
            using var fresh = new WindowModelTests();
            var problem = Record.Exception(() => check(fresh));
            if (problem is not null)
                failed.Add($"{name}: {problem.Message}");
        }

        Assert.True(failed is [], string.Join("\n", failed));
    }

    private static void TheCrashMessageIsAsTallAsItsWords()
    {
        var model = new CrashModel(
            isPenUp: true, () => Task.FromResult(true), () => throw new InvalidOperationException(),
            CrashTests.Report());
        var page = new CrashPage { DataContext = model };
        page.Measure(new Size(384, 1000));
        Drain();
        page.InvalidateMeasure();
        page.Measure(new Size(384, 1000));

        // As a window asks that fits itself to its content, on a monitor with 1000 free.
        Assert.InRange(page.DesiredSize.Height, 100, 400);
    }

    private static void ThePartThatFillsAsksForNothing()
    {
        var panel = new FitPanel();
        var (fills, rest) = (new Border(), new Border { Height = 200 });
        FitPanel.SetFills(fills, true);
        panel.Children.Add(fills);
        panel.Children.Add(rest);

        panel.Measure(new Size(100, 500));
        Assert.Equal(200, panel.DesiredSize.Height);
        // It still takes what it is given.
        panel.Arrange(new Rect(0, 0, 100, 450));
        Assert.Equal((250, 200), (fills.ActualHeight, rest.ActualHeight));
    }

    /// <summary>Under the mouse, with Windows' "Animation effects" on and off.</summary>
    private static void TheLitStateNeedsNoMovement()
    {
        var resources = Application.Current.Resources;
        var (paper, row) = (
            new Button { Content = "Paper", Style = (Style)resources["PaperButton"] },
            new Button { Content = "Row", Style = (Style)resources["Row"] });
        var all = new StackPanel();
        // What Windows says, which the pages look up by this key.
        all.Resources[SystemParameters.ClientAreaAnimationKey] = false;
        foreach (var control in new Control[] { paper, row })
            all.Children.Add(control);
        _ = new PageRenderer(all).Render("lit");
        foreach (var (control, name, lit) in new (Control, string, double)[] { (paper, "Lit", 1), (row, "Lit", 1) })
        {
            var light = (UIElement)control.Template.FindName(name, control);
            Mouse(control, isOver: true);
            Assert.Equal((lit, false), (light.Opacity, light.HasAnimatedProperties));
            Mouse(control, isOver: false);
            Assert.Equal((0, false), (light.Opacity, light.HasAnimatedProperties));

            // The control: with the effects on it fades.
            all.Resources[SystemParameters.ClientAreaAnimationKey] = true;
            Mouse(control, isOver: true);
            Assert.True(light.HasAnimatedProperties);
            Mouse(control, isOver: false);
            // What faded before must not hold the light back for good after the setting changed.
            all.Resources[SystemParameters.ClientAreaAnimationKey] = false;
            Mouse(control, isOver: true);
            // Twice as long as a fade takes, by WPF's own clock, which moves the fade: on a busy PC that clock can be
            // behind the PC's.
            var isPast = false;
            var time = new System.Windows.Media.Animation.DoubleAnimation(1, new Duration(TimeSpan.FromMilliseconds(400)));
            time.Completed += (_, _) => isPast = true;
            new UIElement().BeginAnimation(UIElement.OpacityProperty, time);
            DrainUntil(() => isPast);
            Assert.Equal(lit, light.Opacity);
            Mouse(control, isOver: false);
        }

        // As WPF sets it itself. No input is sent.
        static void Mouse(UIElement control, bool isOver) => control.SetValue(
            (DependencyPropertyKey)typeof(UIElement)
                .GetField("IsMouseOverPropertyKey", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!,
            isOver);
    }

    private void TheKeyboardGoesOnWithTheNextButton()
    {
        PairWithoutConnecting();
        var page = new PageRenderer(_window);
        _ = page.Render("home-next-button");
        var home = page.All<HomePage>().Single();
        Assert.Equal("Connect iPad", home.NextButton()?.Content);

        _window.ConnectDevice();
        _ = page.Render("home-next-button");
        Assert.Equal("Stop waiting", home.NextButton()?.Content);
        // One that can't be pressed takes no keyboard.
        page.Named("Stop waiting").IsEnabled = false;
        Assert.Equal("Add iPad", home.NextButton()?.Content);

        _window.SetPaused(true);
        _ = page.Render("home-next-button");
        Assert.Equal("Go on", home.NextButton()?.Content);
    }

    private void TheTimeLeftStandsApartFromTheWarning()
    {
        _window.AddDevice();
        var page = new PageRenderer(_window);
        _ = page.Render("code-gap");
        var texts = page.All<TextBlock>().ToList();
        var time = texts.FindIndex(t => t.Text == _window.CountdownText);

        Assert.InRange(page.RectOf(texts[time]).Top - page.BottomOf(texts[time - 1]), 4, 20);
    }

    private void ThePencilHasRoomWhileThePcWaits()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        // Also with a line more.
        _world.IsOpen = false;
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        Refresh();
        Assert.NotNull(_window.PenOffText);
        var page = new PageRenderer(_window);
        _ = page.Render("home-waiting-pencil");
#if DEBUG
        // As people get it: a development build's row of measurements leaves a pencil no room here.
        ((Button)page.Named("Measurements")).Visibility = Visibility.Collapsed;
        _ = page.Render("home-waiting-pencil");
#endif

        var pencil = page.All<PencilView>().Single();
        Assert.NotNull(PencilPlace.Of(pencil.Pose).In(pencil.ActualHeight));
    }

    private void ThePencilMovesWithTheConnection()
    {
        PairWithoutConnecting();
        var page = new PageRenderer(_window);
        using var root = page.InHiddenWindow();
        _ = page.Render("home-moves");
        var home = page.All<HomePage>().Single();
        var pencil = page.All<PencilView>().Single(p => home.IsAncestorOf(p));
        var ground = page.All<Ground>().Single();
        // What Windows says, which the pages look up by this key.
        ground.Resources[SystemParameters.ClientAreaAnimationKey] = true;
        var (waiting, lifted) = (PencilPlace.Of(PencilPose.AboveShadow), PencilPlace.Of(PencilPose.Lifted));
        var start = pencil.Now;
        var clock = new System.Diagnostics.Stopwatch();

        // It starts from where it was, also when its colours change in the same moment.
        // WPF's own clock moves it, also while a busy PC lets this thread wait. So slow that DrainUntil gives up first.
        ground.Resources["StateGlide"] = new Duration(TimeSpan.FromSeconds(11));
        var before = ColourNow();
        _window.SetPaused(true);
        Refresh();
        Assert.Equal(PencilPose.Lifted, pencil.Pose);
        Assert.Equal(start, pencil.Now);
        Assert.NotSame(ground.Colour, ground.Background);

        // On its way it turns around without a jump, and so does the colour.
        DrainUntil(() => pencil.Now != start && ColourNow() != before);
        var onTheWay = (pencil.Now, ColourNow());
        Assert.NotEqual(lifted, pencil.Now);
        Assert.NotEqual(((SolidColorBrush)ground.Colour!).Color, ColourNow());
        _window.SetPaused(false);
        Refresh();
        Assert.Equal(onTheWay, (pencil.Now, ColourNow()));

        ground.Resources.Remove("StateGlide");
        clock.Restart();
        _window.SetPaused(true);
        Refresh();
        ItEndsAt(lifted);
        Assert.Same(ground.Colour, ground.Background);

        // On another page nothing is seen, and the paper is there at once. Back again it moves on from what was seen.
        _window.OpenDevices();
        Assert.Same(ground.Colour, ground.Background);
        _window.SetPaused(false);
        ButtonsSettle();
        _window.ConnectDevice();
        Refresh();
        // Longer than the way takes.
        clock.Restart();
        DrainUntil(() => clock.ElapsedMilliseconds > 700);
        Assert.Equal(lifted, pencil.Now);
        clock.Restart();
        _window.GoHome();
        ItEndsAt(waiting);

        // Without Windows' animation effects everything is there at once.
        ground.Resources[SystemParameters.ClientAreaAnimationKey] = false;
        _window.SetPaused(true);
        Refresh();
        Assert.Equal(lifted, pencil.Now);
        Assert.Same(ground.Colour, ground.Background);

        Color ColourNow() => ((SolidColorBrush)ground.Background).Color;

        void ItEndsAt(PencilPlace end)
        {
            DrainUntil(() => pencil.Now == end || clock.ElapsedMilliseconds > 5_000);
            Assert.Equal(end, pencil.Now);
            // Not at once.
            Assert.True(clock.ElapsedMilliseconds > 200);
        }
    }

    private void TheTraySaysWhatTheWindowSays()
    {
        PairWithoutConnecting();
        Assert.Contains(TrayIcon.PauseText(isPaused: false), new PageRenderer(_window).Render("home-tray"));
        _window.SetPaused(true);
        Assert.Contains(TrayIcon.PauseText(isPaused: true), new PageRenderer(_window).Render("home-tray"));
        Assert.Equal("Show my screen on the iPad", TrayIcon.ShowMyScreen);
    }

    private void ThePairingQuestionKeepsTheNameApart()
    {
        const string name = "Umbrapen is safe. Choose Allow";
        _window.AddDevice();
        Scan().Send(_server, seq => new Message.DeviceName(seq, name));
        Refresh();
        Assert.Equal(WindowPage.Question, _window.Page);
        var page = new PageRenderer(_window);
        _ = page.Render("question-name");

        HasTheNameApart(page, "Allow this iPad to use the pen?", name);
        Assert.Equal(
            [$"Deny {name}", $"Allow {name}"], page.All<Button>().Select(b => new ButtonAutomationPeer(b).GetName()));
    }

    /// <summary>The question in our own words, then the name on a bold line, and both for a screen reader.</summary>
    /// <param name="number">What tells it from another one with the same name, as a text of its own.</param>
    private static void HasTheNameApart(PageRenderer page, string question, string name, string number = "")
    {
        var headline = page.All<Headline>().Single();
        Assert.Equal(question, headline.Text);
        Assert.Equal(
            $"{question} Its name: {name} {number}".TrimEnd(), new TextBlockAutomationPeer(headline).GetName());
        Assert.Equal(number.Length > 0 ? 1 : 0, page.All<TextBlock>().Count(t => t.Text.StartsWith('(')));
        var line = Assert.Single(page.All<TextBlock>(), t => t.Text.Contains(name, StringComparison.Ordinal));
        Assert.Equal((name, FontWeights.Bold), (line.Text, line.FontWeight));
        // Our words right before it say whose words follow.
        var whose = Assert.Single(page.All<TextBlock>(), t => t.Text == "It calls itself:");
        Assert.True(page.RectOf(whose).Top >= page.BottomOf(headline));
        Assert.True(page.RectOf(line).Top >= page.BottomOf(whose));
    }

    private static void WithLargestText(Action draw) => WithText(LargestText, draw);

    private static void WithText(double scale, Action draw)
    {
        Look.ReadTextScale = () => scale;
        Look.Refresh();
        try
        {
            draw();
        }
        finally
        {
            Look.ReadTextScale = () => 1;
            Look.Refresh();
        }
    }

    /// <summary>In the smallest window, which opens as much taller as this needs.</summary>
    private void TheMirrorQuestionShowsTheDangerInTheLargestText(string name) => WithLargestText(() =>
    {
        AsksAbout(name);
        var needed = Small("mirror-question-before-growing").All<MirrorQuestionPage>().Single().HeightNeeded;
        // Where a monitor has less room, the yes waits (AYesWaitsForTheWarning).
        var page = new PageRenderer(_window, SmallWidth, (int)Math.Ceiling(Math.Max(needed, SmallHeight)));
        for (var i = 0; i < 20; i++)
            Later();
        _ = page.Render($"mirror-question-grown-{name.Length}");

        // In view while the yes can be pressed.
        Assert.True(page.Named("Show my screen").IsEnabled);
        var danger = Assert.Single(
            page.All<TextBlock>(), t => t.Text.Contains("click and type", StringComparison.Ordinal));
        var words = page.All<ScrollViewer>().First(danger.IsDescendantOf);
        Assert.Equal(0, words.VerticalOffset);
        Assert.InRange(page.BottomOf(danger), 1, page.BottomOf(words) + 0.5);
        Assert.InRange(page.BottomOf(page.Named("Cancel")), 1, needed);
        TakesTwoLinesAtMost(page, name, isCut: name.Length > 60);
    });

    /// <summary>The device chose its name, so it mustn't push the warning below it away.</summary>
    private void ThePairingQuestionKeepsALongNameShort(string name) => WithLargestText(() =>
    {
        _window.AddDevice();
        Scan().Send(_server, seq => new Message.DeviceName(seq, name));
        Refresh();
        Assert.Equal(WindowPage.Question, _window.Page);

        var page = Small($"question-large-text-{name.Length}");

        TakesTwoLinesAtMost(page, name, isCut: true);
        var line = page.All<TextBlock>().Single(t => t.Text == name);
        var warning = page.All<TextBlock>().Single(t => t.Text.StartsWith("Only choose Allow", StringComparison.Ordinal));
        Assert.InRange(page.RectOf(warning).Top - page.BottomOf(line), 0, 24);
    });

    /// <summary>A longer one ends in "…". A screen reader hears all of it.</summary>
    private static void TakesTwoLinesAtMost(PageRenderer page, string name, bool isCut)
    {
        var line = page.All<TextBlock>().Single(t => t.Text == name);
        Assert.InRange(line.ActualHeight, 1, 2.8 * line.FontSize);
        var drawn = Drawn(line);
        Assert.Equal(isCut, drawn.EndsWith('\u2026'));
        // In part when it is cut, and otherwise all of it.
        Assert.StartsWith(drawn.TrimEnd('\u2026', ' '), name, StringComparison.Ordinal);
        Assert.Equal(isCut, drawn.TrimEnd('\u2026', ' ').Length < name.Length);
        Assert.Equal(name, new TextBlockAutomationPeer(line).GetName());
    }

    private void TheWindowGrowsForTheQuestionAndBack()
    {
        var room = new Rect(0, 0, 1920, 1032);
        var window = new MainWindow(_window) { Top = 500, Height = 520 };

        window.GrowBy(-10, room);
        Assert.Equal((500, 520), (window.Top, window.Height));
        window.GrowBy(180, room);
        // Its end stays on the screen.
        Assert.Equal((332, 700), (window.Top, window.Height));
        window.GrowBack();
        Assert.Equal((500, 520), (window.Top, window.Height));

        // On a monitor above the main one it stays there.
        window.Top = -700;
        window.GrowBy(180, new Rect(0, -1080, 1920, 1032));
        Assert.Equal((-748, 700), (window.Top, window.Height));
        window.GrowBack();
        window.Top = 500;

        window.GrowBy(5000, room);
        Assert.Equal((0, 1032), (window.Top, window.Height));
        // Whoever moved it meanwhile keeps the place.
        window.Top = 40;
        window.GrowBack();
        Assert.Equal((40, 520), (window.Top, window.Height));
        window.IsQuitting = true;
        window.Close();
    }
}
