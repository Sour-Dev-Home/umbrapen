using System.IO;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The question before mirroring and what the sign follows, with the real server and a simulated iPad.</summary>
public sealed class MirrorWindowTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)7, 16)];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly World _world = new();
    private readonly DeviceStore _store;
    private readonly SessionServer _server;
    private readonly Connection _connection;
    private readonly WindowModel _window;
    private readonly TestClient _client = new(Id, new byte[32]);
    private readonly List<string> _events = [];
    private readonly Queue<Action> _posted = new();

    // What Windows was asked for the window: out of captures or back in. And what it says to "out".
    private readonly List<bool> _keptOut = [];
    private bool _windowsKeepsOut = true;

    private const string Rotated =
        "Your screen can't be shown while the main monitor is rotated. Turn it back in Windows' display settings, then try again.";

    private const string NotNow = "Your screen can't be shown right now. Try again in a moment.";

    private const string Changed =
        "Your iPad no longer shows this screen, because the monitor changed. The pen still works. To show it again, choose it here again.";

    private static readonly MonitorPlace Upright = new("one", new PenRegion(0, 0, 1080, 1920), 90);
    private static readonly MonitorPlace Smaller = new("one", new PenRegion(0, 0, 1280, 720), 0);

    // What the window reads for its words.
    private MonitorPlace? _monitor;

    public MirrorWindowTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        Assert.True(((IDeviceKeys)_store).TryAdd(Id, new byte[32], "Studio"));
        _server = new SessionServer(_store, _world, _world, _world, _world);
        // As the program does it, but for the source. Making one would be a failure of any test here.
        AgentWiring.TurnOnMirroring<NoPictures>(
            CrashReports.LeaveOutHeap(), _server, _ => throw new InvalidOperationException("No pictures here."),
            () => new MonitorLook(_world.Reach, (_world.Reach?.Monitor ?? _monitor)?.Edges), _posted.Enqueue,
            () => _window!);
        _connection = new Connection(_server, _store, _world, new TestNetwork().Parts(_server), _ => { });
        _window = new WindowModel(
            _server, _store, _world, _connection,
            new PenGuard(_world, () => _server.Status.LastPenInputUs))
        {
            ReadMonitor = () => _monitor,
        };
        // No page here to say that the warning is in view.
        _window.PropertyChanged += (_, _) => _window.WarningLooked(WarningPlace.InView);
        _window.SetPauseShortcut(works: true);
        _window.Captures.Apply = keepOut =>
        {
            _keptOut.Add(keepOut);
            return !keepOut || _windowsKeepsOut;
        };
        _window.NeedsAttention += () => _events.Add($"front on {_window.Page}");
        _world.Activate(_server, _client);
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        _client.Received.Clear();
        _window.Refresh();
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _connection.Dispose();
        _store.Dispose();
        _client.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Asking_brings_the_window_to_the_front_and_a_late_yes_starts_it()
    {
        Assert.True(_window.CanAskToMirror);

        _window.AskToMirror();

        Assert.Equal(["front on Home"], _events);
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        Assert.Equal("Studio", _window.MirrorName);
        Assert.Empty(_client.Received);
        Later(2_000);
        Assert.True(_window.MayShowMonitor);
        SayYes();

        Assert.Single(_client.Messages().OfType<Message.MirrorOffer>());
        Assert.Equal((WindowPage.Home, true, false), (_window.Page, _window.IsMirroring, _window.CanAskToMirror));
        Assert.Equal(["front on Home"], _events);
    }

    [Fact]
    public void The_iPad_is_offered_nothing_before_the_sign_was_drawn()
    {
        Ask();

        _window.AnswerMirroring(show: true);

        // The sign may show, the pen stays away, and a second yes adds nothing.
        Assert.Equal(
            (true, WindowPage.MirrorQuestion, true, false),
            (_window.IsMirroring, _window.Page, _server.IsAskingToMirror, _window.MayShowMonitor));
        Later(999);
        _window.AnswerMirroring(show: true);
        Assert.True(_window.IsMirroring);
        Assert.Null(_server.CurrentMirroring);
        Assert.Empty(_client.Messages().OfType<Message.MirrorOffer>());
        Assert.Equal(["front on Home"], _events);

        _window.SignLooked(SignFault.None);

        Assert.Single(_client.Messages().OfType<Message.MirrorOffer>());
        Assert.Equal((true, WindowPage.Home), (_window.IsMirroring, _window.Page));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_sign_that_is_not_drawn_within_a_second_starts_nothing(bool looksBefore)
    {
        Ask();
        _window.AnswerMirroring(show: true);
        if (looksBefore)
            Later(1_000);
        else
            _world.NowMicros += 1_000 * Ms;

        _window.SignLooked(SignFault.None);

        Assert.Equal((false, WindowPage.Home), (_window.IsMirroring, _window.Page));
        Assert.StartsWith("Mirroring didn't start, because its sign", _window.Notice!, StringComparison.Ordinal);
        Assert.False(_server.IsAskingToMirror);
        Assert.Null(_server.CurrentMirroring);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("closing the window")]
    [InlineData("stop")]
    [InlineData("pause key")]
    [InlineData("a pause")]
    [InlineData("a lock")]
    [InlineData("another session")]
    [InlineData("add iPad")]
    public void What_comes_between_the_yes_and_the_sign_undoes_the_yes(string change)
    {
        using var reconnected = new TestClient(Id, new byte[32]);
        Ask();
        _window.AnswerMirroring(show: true);
        Assert.True(_window.IsMirroring);
        switch (change)
        {
            case "cancel":
                _window.AnswerMirroring(show: false);
                break;
            case "closing the window":
                _window.GoHome();
                break;
            case "stop":
                _window.StopMirroring();
                break;
            case "pause key":
                // The rest of the key's work waits for the window's thread, which is busy with the sign.
                AgentWiring.PauseKey(_server.StopPictures, _ => { }, () => { })();
                break;
            case "a pause":
                _window.SetPaused(true);
                break;
            case "a lock":
                _server.SessionChanged();
                break;
            case "another session":
                _world.Activate(_server, reconnected);
                break;
            case "add iPad":
                _window.AddDevice();
                break;
        }

        _window.SignLooked(SignFault.None);
        _window.Refresh();

        Assert.False(_window.IsMirroring);
        Assert.False(_server.IsMirroring);
    }

    [Fact]
    public void A_sign_without_a_yes_starts_nothing()
    {
        Ask();

        _window.SignLooked(SignFault.None);

        Assert.Null(_server.CurrentMirroring);
        Assert.Equal((false, WindowPage.MirrorQuestion), (_window.IsMirroring, _window.Page));
    }

    [Fact]
    public void A_yes_in_the_first_two_seconds_does_not_count()
    {
        _window.AskToMirror();
        Later(1_999);

        SayYes();

        Assert.False(_window.MayShowMonitor);
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        Assert.Null(_server.CurrentMirroring);
    }

    /// <summary>At once, not only at the next look, which comes a moment later.</summary>
    [Fact]
    public void A_yes_that_could_be_pressed_ends_with_its_page()
    {
        Ask();
        Assert.True(_window.MayShowMonitor);

        _window.GoHome();
        Assert.False(_window.MayShowMonitor);

        _window.AddDevice();
        _window.Ask(new Session.Pairing.PairingRequest("Another iPad"));
        Assert.True(_window.MayAllow);
        _window.GoHome();
        Assert.False(_window.MayAllow);
    }

    [Fact]
    public void The_two_seconds_begin_again_when_the_window_comes_back_to_the_front()
    {
        Ask();
        Assert.True(_window.MayShowMonitor);

        _window.Reappeared();
        Assert.False(_window.MayShowMonitor);
        Later(1_999);
        SayYes();

        Assert.Null(_server.CurrentMirroring);
        Later(1);
        SayYes();
        Assert.NotNull(_server.CurrentMirroring);
    }

    [Fact]
    public void The_pen_can_neither_ask_nor_say_yes_but_it_can_say_no_and_stop()
    {
        _world.LastInputUs = _world.NowMicros;
        _window.AskToMirror();
        Assert.Equal((WindowPage.Home, PenGuard.PutItDown), (_window.Page, _window.PenHint));
        Later(2_000);
        Ask();

        _world.LastInputUs = _world.NowMicros;
        SayYes();
        Assert.Equal((WindowPage.MirrorQuestion, PenGuard.PutItDown), (_window.Page, _window.PenHint));
        Assert.Null(_server.CurrentMirroring);
        _window.AnswerMirroring(show: false);
        Assert.Equal((WindowPage.Home, false), (_window.Page, _server.IsAskingToMirror));

        Later(2_000);
        Agree();
        _world.LastInputUs = _world.NowMicros;
        _window.StopMirroring();
        Assert.False(_window.IsMirroring);
        Assert.True(_window.IsConnected);
    }

    [Theory]
    [InlineData("closing the window")]
    [InlineData("a pause")]
    [InlineData("a minute")]
    [InlineData("a lost connection")]
    [InlineData("a lock")]
    public void The_question_goes_with_no_after(string end)
    {
        Ask();
        switch (end)
        {
            case "closing the window":
                _window.GoHome();
                break;
            case "a pause":
                _window.SetPaused(true);
                break;
            case "a minute":
                Later(58_000);
                break;
            case "a lost connection":
                _server.Disconnect(ByeReason.None);
                break;
            case "a lock":
                _server.SessionChanged();
                break;
        }

        _window.Refresh();
        Assert.Equal(WindowPage.Home, _window.Page);
        SayYes();
        Assert.False(_server.IsAskingToMirror);
        Assert.Null(_server.CurrentMirroring);
        Assert.False(_window.IsMirroring);
    }

    [Fact]
    public void It_needs_the_pause_shortcut()
    {
        _window.SetPauseShortcut(works: false);

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.StartsWith("Mirroring can't start, because another program uses Ctrl+Alt+P", _window.Notice!, StringComparison.Ordinal);
        Assert.False(_server.IsAskingToMirror);
    }

    [Fact]
    public void It_needs_a_window_that_stays_out_of_the_pictures()
    {
        _windowsKeepsOut = false;

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.StartsWith("Mirroring can't start, because Windows wouldn't keep this window out", _window.Notice!, StringComparison.Ordinal);
        Assert.False(_server.IsAskingToMirror);
    }

    [Theory]
    [InlineData("rotated", Rotated)]
    [InlineData("Windows doesn't say", NotNow)]
    [InlineData("the pen hasn't followed yet", NotNow)]
    public void It_needs_a_monitor_that_can_be_shown(string why, string notice)
    {
        _world.Reach = null;
        _monitor = Now(why);

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.Equal(notice, _window.Notice);
        PlainWordsTests.AssertPlain(notice);
        Assert.False(_server.IsAskingToMirror);
    }

    [Theory]
    [InlineData("another resolution", true, Changed)]
    [InlineData("rotated", true, Rotated)]
    // It never showed a picture, so it doesn't show one "no longer".
    [InlineData("another resolution", false, NotNow)]
    public void Another_monitor_says_why_the_iPad_shows_nothing_any_more(string change, bool hasShown, string notice)
    {
        if (hasShown)
            TakeOffer();
        else
            Agree();
        _posted.Clear();
        var told = new List<Core.LogEvent>();
        _server.Happened = told.Add;
        (_world.Reach, _monitor) = (null, Now(change));

        _server.Tick();
        _window.ScreenChanged();
        _window.SignLooked(SignFault.OffTheMonitor);

        Assert.Equal([Core.LogEvent.ScreenMonitorChanged], told);
        Assert.Null(_window.Notice);
        Assert.Single(_posted);
        _posted.Dequeue()();
        Assert.Equal(notice, _window.Notice);
        PlainWordsTests.AssertPlain(notice);
        Assert.True(_window.IsConnected);
    }

    [Fact]
    public void A_sign_that_a_change_of_the_monitor_moved_away_is_not_blamed()
    {
        TakeOffer();
        _posted.Clear();
        var told = new List<Core.LogEvent>();
        _server.Happened = told.Add;
        (_world.Reach, _monitor) = (null, Smaller);

        // Before any tick, and before Windows' message.
        _window.SignLooked(SignFault.OffTheMonitor);

        Assert.True(_server.CurrentMirroring!.IsEnded);
        Assert.Equal([Core.LogEvent.ScreenMonitorChanged], told);
        Assert.Null(_window.Notice);
        _posted.Dequeue()();
        Assert.Equal(Changed, _window.Notice);
    }

    /// <summary>The notice comes a moment later, and the monitor changed all the same.</summary>
    [Fact]
    public void A_change_stays_one_when_Windows_says_nothing_any_more()
    {
        TakeOffer();
        _posted.Clear();
        (_world.Reach, _monitor) = (null, Smaller);
        _server.Tick();
        _monitor = null;

        _posted.Dequeue()();

        Assert.Equal(Changed, _window.Notice);
    }

    [Fact]
    public void A_monitor_that_cannot_be_read_is_not_called_another_one()
    {
        TakeOffer();
        _posted.Clear();
        var told = new List<Core.LogEvent>();
        _server.Happened = told.Add;
        _world.Reach = null;

        _server.Tick();
        _window.ScreenChanged();
        _window.SignLooked(SignFault.OffTheMonitor);

        Assert.Equal([Core.LogEvent.ScreenTaken], told);
        Assert.Single(_posted);
        _posted.Dequeue()();
        Assert.Equal(
            "Mirroring stopped, because Windows took the picture away without saying why. The pen still works. To try again, choose it here again.",
            _window.Notice);
    }

    [Fact]
    public void A_sign_that_is_gone_is_the_reason_when_nobody_knows_of_another_monitor()
    {
        TakeOffer();
        _posted.Clear();
        var told = new List<Core.LogEvent>();
        _server.Happened = told.Add;
        _world.Reach = null;

        _window.SignLooked(SignFault.Hidden);

        Assert.Equal([Core.LogEvent.ScreenSignGone], told);
        Assert.Empty(_posted);
        Assert.Equal("Mirroring stopped, because its sign was hidden. The pen still works.", _window.Notice);
    }

    [Fact]
    public void A_question_that_the_monitor_ended_closes_without_a_word_about_the_iPad()
    {
        Ask();
        _world.Reach = null;

        Later(100);

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.Empty(_posted);
        Assert.Null(_window.Notice);
    }

    private static MonitorPlace? Now(string what) => what switch
    {
        "rotated" => Upright,
        "Windows doesn't say" => null,
        _ => Smaller,
    };

    [Fact]
    public void The_question_names_the_monitor_that_a_yes_agrees_to()
    {
        // The monitor lies to the right of another one.
        var monitor = new MonitorPlace("one", new PenRegion(2560, 0, 1920, 1080), 0);
        _world.Reach = new MirrorScope(monitor, monitor.Edges);

        _window.AskToMirror();

        Assert.Equal(
            "That is all of the main monitor, 1920 × 1080 pixels. No other monitor is shown.", _window.MirrorArea);
    }

    [Theory]
    [InlineData((int)SignFault.Unknown, "couldn't be checked")]
    [InlineData((int)SignFault.Hidden, "was hidden")]
    [InlineData((int)SignFault.Minimised, "was minimised")]
    [InlineData((int)SignFault.OffTheMonitor, "wasn't on the main monitor")]
    public void A_sign_that_is_gone_ends_it_at_once_and_says_why(int fault, string why)
    {
        Agree();
        _window.SignLooked(SignFault.None);
        Assert.True(_window.IsMirroring);
        var mirroring = _server.CurrentMirroring!;
        var told = new List<Core.LogEvent>();
        _server.Happened = told.Add;

        _window.SignLooked((SignFault)fault);

        Assert.Equal([Core.LogEvent.ScreenSignGone], told);
        Assert.True(mirroring.IsEnded);
        Assert.Equal($"Mirroring stopped, because its sign {why}. The pen still works.", _window.Notice);
        Assert.True(_window.IsConnected);
        // A second look before the sign has closed says nothing more.
        _window.SignLooked((SignFault)fault);
        Assert.Equal($"Mirroring stopped, because its sign {why}. The pen still works.", _window.Notice);
    }

    [Theory]
    [InlineData((int)SignFault.NotOnTop, "didn't stay on top of other windows")]
    [InlineData((int)SignFault.Cloaked, "was kept off the screen by Windows")]
    [InlineData((int)SignFault.Elsewhere, "didn't stay in its place")]
    public void What_may_pass_by_itself_ends_it_after_half_a_second(int fault, string why)
    {
        Agree();
        var mirroring = _server.CurrentMirroring!;
        // It passes, and the half second begins again.
        _window.SignLooked((SignFault)fault);
        Later(499);
        _window.SignLooked((SignFault)fault);
        Assert.False(mirroring.IsEnded);
        _window.SignLooked(SignFault.None);
        Later(1);
        _window.SignLooked((SignFault)fault);
        Later(499);
        _window.SignLooked((SignFault)fault);
        Assert.False(mirroring.IsEnded);
        Assert.Null(_window.Notice);

        Later(1);
        _window.SignLooked((SignFault)fault);

        Assert.True(mirroring.IsEnded);
        Assert.Equal($"Mirroring stopped, because its sign {why}. The pen still works.", _window.Notice);
    }

    [Theory]
    [InlineData((int)SignFault.Hidden)]
    [InlineData((int)SignFault.OffTheMonitor)]
    [InlineData((int)SignFault.NotOnTop)]
    [InlineData((int)SignFault.Cloaked)]
    public void A_sign_with_a_fault_starts_nothing_until_a_look_finds_none(int fault)
    {
        Ask();
        _window.AnswerMirroring(show: true);

        _window.SignLooked((SignFault)fault);

        Assert.Null(_server.CurrentMirroring);
        Assert.Empty(_client.Messages().OfType<Message.MirrorOffer>());
        Later(250);
        _window.SignLooked(SignFault.None);
        Assert.NotNull(_server.CurrentMirroring);
    }

    [Fact]
    public void Looks_that_stop_end_it_and_looks_that_find_nothing_wrong_keep_it()
    {
        Agree();
        var mirroring = _server.CurrentMirroring!;
        for (var i = 0; i < 10; i++)
        {
            Later(1_000, seesSign: false);
            _window.SignLooked(SignFault.None);
        }

        Assert.False(mirroring.IsEnded);

        Later(4_000, seesSign: false);

        Assert.True(mirroring.IsEnded);
        Assert.False(_window.IsMirroring);
    }

    [Fact]
    public void Another_screen_ends_it_and_the_sign_goes()
    {
        Agree();
        _world.Reach = null;

        _window.ScreenChanged();

        Assert.True(_server.CurrentMirroring!.IsEnded);
        Later(100);
        Assert.False(_window.IsMirroring);
    }

    [Fact]
    public void A_question_that_cannot_open_says_so()
    {
        _server.SessionChanged();

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.StartsWith("Mirroring can't start now.", _window.Notice!, StringComparison.Ordinal);
        Assert.False(_window.IsMirroring);
    }

    [Fact]
    public void A_pen_that_cannot_be_lifted_opens_no_question_and_does_not_end_the_app()
    {
        _world.PenFails = true;

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.StartsWith("Windows didn't let go of the pen", _window.Notice!, StringComparison.Ordinal);
    }

    [Fact]
    public void Asking_never_takes_a_pairing_code_away()
    {
        _window.AddDevice();
        Assert.Equal(WindowPage.Code, _window.Page);

        _window.AskToMirror();

        Assert.Equal((WindowPage.Code, PairingIsOpen: true), (_window.Page, PairingIsOpen: _window.CodeText is not null));
        Assert.False(_server.IsAskingToMirror);
    }

    [Fact]
    public void An_iPad_that_is_back_can_be_asked_about_only_after_Done()
    {
        _server.Disconnect(ByeReason.None);
        _window.AddDevice();
        using var back = new TestClient(Id, new byte[32]);
        _world.Activate(_server, back);
        back.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        _window.Refresh();

        _window.AskToMirror();
        Assert.Equal((WindowPage.Code, true), (_window.Page, _window.IsBack));
        Assert.False(_server.IsAskingToMirror);

        _window.GoHome();
        _window.AskToMirror();
        Assert.Equal((WindowPage.MirrorQuestion, false), (_window.Page, _window.IsBack));
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("pause")]
    [InlineData("add iPad")]
    [InlineData("remove")]
    [InlineData("lock")]
    [InlineData("lost connection")]
    [InlineData("pause key")]
    public void The_sign_goes_when_mirroring_ends(string end)
    {
        Agree();
        var mirroring = _server.CurrentMirroring!;
        switch (end)
        {
            case "stop":
                _window.StopMirroring();
                break;
            case "pause":
                _window.SetPaused(true);
                break;
            case "add iPad":
                _window.AddDevice();
                break;
            case "remove":
                _window.Remove(_window.Devices[0]);
                break;
            case "lock":
                _server.SessionChanged();
                break;
            case "lost connection":
                _server.Disconnect(ByeReason.None);
                break;
            case "pause key":
                AgentWiring.PauseKey(_server.StopPictures, _ => { }, () => { })();
                break;
        }

        _window.Refresh();
        Assert.True(mirroring.IsEnded);
        Assert.False(_window.IsMirroring);
    }

    [Fact]
    public void After_an_end_only_a_new_yes_starts_it_again()
    {
        Agree();
        var first = _server.CurrentMirroring!;
        _window.StopMirroring();
        Later(1_000);
        Assert.False(_window.IsMirroring);

        Agree();

        Assert.NotEqual(first.Number, _server.CurrentMirroring!.Number);
        Assert.True(_window.IsMirroring);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_sign_stays_and_says_so_while_it_is_paused_and_while_the_iPad_is_away(bool isLostPaused)
    {
        Agree(keepsOffer: true);
        var offer = _client.Messages().OfType<Message.MirrorOffer>().Single();
        using var channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        var mirroring = _server.CurrentMirroring!;
        Assert.True(mirroring.TryReceive(Shown(0), this));
        Assert.True(mirroring.TrySeal(World.Picture(), new byte[64], _world.NowMicros, out _));
        Assert.True(mirroring.TryReceive(Shown(1), this));
        Assert.Equal((true, "iPad sees this screen."), (_window.IsMirroring, _window.MirrorSignText));

        Later(600_000);
        Assert.Equal(
            (true, "Picture paused. A touch on the iPad shows this screen again."),
            (_window.IsMirroring, _window.MirrorSignText));

        // A touch. The pictures wait until the sign has changed, and it changes at once.
        var posted = new List<Action>();
        Touch();
        Assert.False(_window.SignSaysSeen(posted.Add));
        Assert.False(_window.SignSaysSeen(posted.Add));
        Assert.Single(posted)();
        Assert.Equal("iPad sees this screen.", _window.MirrorSignText);
        Assert.True(_window.SignSaysSeen(posted.Add));
        Assert.Single(posted);
        Assert.True(mirroring.TrySeal(World.Picture(), new byte[64], _world.NowMicros, out _));
        Assert.True(mirroring.TryReceive(Shown(2), this));

        // Again, so that catching up works more than once.
        Later(600_000);
        Assert.False(_window.SignSaysSeen(posted.Add));
        posted[^1]();
        Assert.False(_window.SignSaysSeen(posted.Add));
        Assert.Equal((3, "Picture paused. A touch on the iPad shows this screen again."), (posted.Count, _window.MirrorSignText));

        // Lost while the pictures run, and lost during a pause, need different things of the user.
        if (!isLostPaused)
        {
            Touch();
            _window.Refresh();
        }

        // A sign with a fault ends it now too.
        for (var i = 0; i < 4; i++)
            Silence();
        Assert.Equal(
            (true, isLostPaused
                ? "iPad lost while paused. If it is back within a minute, a touch on it shows this screen again."
                : "iPad lost. It sees this screen again if it is back within a minute."),
            (_window.IsMirroring, _window.MirrorSignText));
        // Nobody is connected, and yet there is something to stop.
        Assert.False(_window.IsConnected);
        _window.SignLooked(SignFault.Hidden);
        Assert.Equal(MirrorState.None, _server.MirrorState);
        Assert.False(_window.IsMirroring);
        Assert.StartsWith("Mirroring stopped, because its sign was hidden.", _window.Notice!, StringComparison.Ordinal);

        void Touch() => _client.Send(
            _server, seq => new Message.MirrorSignal(seq, (ulong)_world.NowMicros, MirrorSignalKind.Touch));

        void Silence()
        {
            _world.NowMicros += 1_000 * Ms;
            _server.Tick();
            _window.SignLooked(SignFault.None);
            _window.Refresh();
        }

        byte[] Shown(ulong count)
        {
            Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
            var packet = new byte[2_000];
            Assert.True(channel.TrySeal(
                shown[..Codec.Encode(new Message.PictureShown((uint)count, count), shown)], packet, out var length));
            return packet[..length];
        }
    }

    [Fact]
    public void Turning_it_on_sets_the_sign_the_reach_and_the_reports_of_what_ends_it()
    {
        // The button and the tray's entry need no start option.
        Assert.True(_window.OffersMirroring);
        Assert.Equal(_world.Reach, _server.Reach);
        using (var turns = _server.MirrorTurns?.Invoke())
            Assert.IsType<WaitableTimer>(turns);

        Assert.NotNull(_server.PicturesLost);
        _server.PicturesLost(PictureLoss.ModeChanged);
        Assert.Null(_window.Notice);
        _posted.Dequeue()();
        Assert.StartsWith("Mirroring stopped, because the screen's resolution", _window.Notice, StringComparison.Ordinal);

        _window.SetPaused(false);
        Assert.NotNull(_server.MirrorFailed);
        _server.MirrorFailed(new InvalidOperationException("secret detail"));
        _posted.Dequeue()();
        Assert.StartsWith("Mirroring stopped because of a problem.", _window.Notice, StringComparison.Ordinal);

        // The pictures wait for what the sign says now, and not for whether there is one.
        Assert.NotNull(_server.SignSaysSeen);
        TakeOffer();
        Assert.True(_server.SignSaysSeen());
        Later(600_000);
        Assert.False(_server.SignSaysSeen());
        Assert.Single(_posted);
    }

    [Fact]
    public void Without_a_clean_crash_report_it_is_off_and_the_window_says_so()
    {
        using var server = new SessionServer(_store, _world, _world, _world, _world);

        // Only Windows makes a yes; the default is a refusal.
        AgentWiring.TurnOnMirroring<NoPictures>(
            default, server, _ => new NoPictures(), () => _world.Reach, _posted.Enqueue, () => _window);

        Assert.Null(server.Pictures);
        _posted.Dequeue()();
        Assert.Equal(
            "Mirroring is off, because Windows wouldn't keep pictures out of its crash reports. The pen works.",
            _window.Notice);
        // Without a button that could do nothing.
        using var connection = new Connection(server, _store, _world, new TestNetwork().Parts(server), _ => { });
        Assert.False(new WindowModel(server, _store, _world, connection, _window.Guard).OffersMirroring);
    }

    [Fact]
    public void What_the_program_offers_is_the_real_screen_and_nothing_is_opened_for_the_offer()
    {
        using var server = new SessionServer(_store, _world, _world, _world, _world);

        // Where this PC's monitor is and how large, never what it shows.
        var now = Assert.NotNull(MainMonitor.Read());
        AgentWiring.OfferTheScreen(
            CrashReports.LeaveOutHeap(), server, _ => throw new InvalidOperationException("Nobody asked for a picture."),
            () => null, () => now.Edges, _posted.Enqueue, () => _window);

        Assert.NotNull(server.Pictures);
        Assert.Equal(ScreenPictures.WhatItShows, server.WhatPicturesShow);
        // A turned monitor can't be shown, and then there is no reach.
        Assert.Equal(now.RotationDeg == 0 ? new MirrorScope(now, now.Edges) : null, server.Reach);
        Assert.Empty(_posted);
    }

    [Fact]
    public void A_yes_asks_Windows_once_more_to_keep_the_window_out_before_the_iPad_is_offered_anything()
    {
        Ask();
        _client.Received.Clear();
        _window.AnswerMirroring(show: true);
        var offersBefore = new List<int>();
        _window.Captures.Apply = keepOut =>
        {
            Assert.True(keepOut);
            offersBefore.Add(_client.Messages().OfType<Message.MirrorOffer>().Count());
            return true;
        };

        _window.SignLooked(SignFault.None);

        Assert.Equal([0], offersBefore);
        Assert.True(_server.IsMirroring);
        Assert.Single(_client.Messages().OfType<Message.MirrorOffer>());
    }

    [Fact]
    public void A_yes_starts_nothing_when_Windows_no_longer_keeps_the_window_out()
    {
        Ask();
        _client.Received.Clear();
        _windowsKeepsOut = false;

        SayYes();

        Assert.Equal((false, false), (_window.IsMirroring, _server.IsMirroringAgreed));
        Assert.Empty(_client.Messages().OfType<Message.MirrorOffer>());
        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.Contains("wouldn't keep this window out", _window.Notice, StringComparison.Ordinal);
        // The pen goes on, and the window comes back.
        Assert.Null(_window.PenOffText);
        DrawnAndAWhileLater();
        Assert.Equal([true, true, false], _keptOut);
    }

    [Fact]
    public void A_yes_that_no_iPad_can_follow_makes_no_picture_and_ends_by_itself()
    {
        // As with an iPad that has no way to "/mirror". The source here throws.
        Agree();
        Later(9_000);
        Assert.True(_window.IsMirroring);

        Later(2_000);

        Assert.Equal((false, MirrorState.None), (_window.IsMirroring, _server.MirrorState));
        Assert.True(_window.IsConnected);
        // The pen goes on.
        Assert.Null(_window.PenOffText);
        DrawnAndAWhileLater();
        Assert.False(_keptOut[^1]);
        // And it isn't offered again by itself.
        _client.Received.Clear();
        Later(5_000);
        Assert.Empty(_client.Messages().OfType<Message.MirrorOffer>());
    }

    [Fact]
    public void The_window_is_out_of_captures_before_the_question_and_back_after_a_no()
    {
        var pages = new List<WindowPage>();
        _window.Captures.Apply = keepOut =>
        {
            pages.Add(_window.Page);
            _keptOut.Add(keepOut);
            return true;
        };
        DrawnAndAWhileLater();
        Assert.Empty(_keptOut);

        _window.AskToMirror();

        Assert.Equal((WindowPage.Home, true), (Assert.Single(pages), Assert.Single(_keptOut)));
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        DrawnAndAWhileLater();
        Assert.Equal([true], _keptOut);

        _window.AnswerMirroring(show: false);
        _window.Refresh();
        Later(10_000);
        // Not before what was on it is drawn away.
        Assert.Equal([true], _keptOut);
        DrawnAndAWhileLater();
        Assert.Equal([true, false], _keptOut);
    }

    [Theory]
    [InlineData("shortcut")]
    [InlineData("monitor")]
    [InlineData("server")]
    [InlineData("Windows")]
    public void A_question_that_was_not_asked_leaves_the_window_in_captures(string refusal)
    {
        switch (refusal)
        {
            case "shortcut":
                _window.SetPauseShortcut(works: false);
                break;
            case "monitor":
                _world.Reach = null;
                break;
            case "server":
                _server.SessionChanged();
                break;
            case "Windows":
                _windowsKeepsOut = false;
                break;
        }

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        DrawnAndAWhileLater();
        // The server says no only when it is asked, and by then the window has to be out.
        Assert.Equal(refusal switch { "server" => [true, false], "Windows" => [true], _ => (bool[])[] }, _keptOut);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_window_stays_out_of_captures_while_it_is_paused_or_away_and_comes_back_after_the_end(bool isLostPaused)
    {
        TakeOffer();
        StaysOut();
        if (isLostPaused)
        {
            Later(600_000);
            Assert.Equal(MirrorState.Paused, _server.MirrorState);
            StaysOut();
        }

        // The iPad is gone, and the window still sees to the sign.
        for (var i = 0; i < 4; i++)
            Alone();
        Assert.Equal(isLostPaused ? MirrorState.AwayPaused : MirrorState.Away, _server.MirrorState);
        StaysOut();
        for (var i = 0; i < 50; i++)
            Alone();
        Assert.True(_window.IsMirroring);
        StaysOut();

        for (var i = 0; i < 10; i++)
            Alone();
        Assert.False(_window.IsMirroring);
        DrawnAndAWhileLater();
        Assert.Equal([true, true, false], _keptOut);

        void StaysOut()
        {
            Assert.True(_window.IsMirroring);
            // As when the user opens another page, and whatever is drawn.
            _window.OpenDevices();
            _window.Captures.Frame(isOnScreen: true);
            _window.Captures.Frame(isOnScreen: true);
            _window.Captures.Tick();
            _window.GoHome();
            _window.Captures.Frame(isOnScreen: true);
            _window.Captures.Frame(isOnScreen: true);
            Assert.False(_window.Captures.AwaitsFrames);
            // Before the question, and again at the yes.
            Assert.Equal([true, true], _keptOut);
        }

        void Alone()
        {
            _world.NowMicros += 1_000 * Ms;
            _server.Tick();
            _server.SignSeen();
            _window.Refresh();
        }
    }

    [Fact]
    public void A_question_right_after_a_code_closed_is_never_let_back_into_captures()
    {
        _window.AddDevice();
        _window.GoHome();
        _window.Captures.Frame(isOnScreen: true);
        _window.Captures.Frame(isOnScreen: true);
        Later(400);
        Assert.DoesNotContain(false, _keptOut);

        _window.AskToMirror();
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        DrawnAndAWhileLater();
        Later(2_000);
        SayYes();
        DrawnAndAWhileLater();

        Assert.True(_window.IsMirroring);
        Assert.DoesNotContain(false, _keptOut);
        _window.StopMirroring();
        Later(100);
        DrawnAndAWhileLater();
        Assert.Equal([false], _keptOut.Where(keptOut => !keptOut));
    }

    /// <summary>The window draws two frames, and they have the time to reach the screen.</summary>
    private void DrawnAndAWhileLater()
    {
        _window.Captures.Frame(isOnScreen: true);
        _window.Captures.Frame(isOnScreen: true);
        Later(500);
    }

    /// <summary>The iPad takes the offer and shows a picture, which the test makes up.</summary>
    private void TakeOffer()
    {
        Agree(keepsOffer: true);
        var offer = _client.Messages().OfType<Message.MirrorOffer>().Single();
        using var channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        var mirroring = _server.CurrentMirroring!;
        Shows(0);
        Assert.True(mirroring.TrySeal(World.Picture(), new byte[64], _world.NowMicros, out _));
        Shows(1);

        void Shows(uint count)
        {
            Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
            var packet = new byte[2_000];
            Assert.True(channel.TrySeal(
                shown[..Codec.Encode(new Message.PictureShown(count, count), shown)], packet, out var length));
            Assert.True(mirroring.TryReceive(packet.AsSpan(0, length), this));
        }
    }

    private void Ask()
    {
        _window.AskToMirror();
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        Later(2_000);
    }

    private void Agree(bool keepsOffer = false)
    {
        Ask();
        _client.Received.Clear();
        SayYes();
        Assert.True(_window.IsMirroring);
        if (!keepsOffer)
            _client.Received.Clear();
    }

    /// <summary>The click, and a sign that is drawn at once.</summary>
    private void SayYes()
    {
        _window.AnswerMirroring(show: true);
        _window.SignLooked(SignFault.None);
    }

    /// <summary>Time passes with the app's ticks, the pen session stays alive, and the window looks.</summary>
    private void Later(long ms, bool seesSign = true)
    {
        for (var left = ms; left > 0; left -= 1_000)
        {
            _world.NowMicros += Math.Min(left, 1_000) * Ms;
            var now = (ulong)_world.NowMicros;
            _client.Send(_server, seq => new Message.Pong(seq, now, now, now));
            _server.Tick();
            if (seesSign)
                _server.SignSeen();
            _window.Refresh();
        }
    }
}
