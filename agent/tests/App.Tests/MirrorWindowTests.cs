#if DEBUG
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

    public MirrorWindowTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        Assert.True(((IDeviceKeys)_store).TryAdd(Id, new byte[32], "Studio"));
        _server = new SessionServer(_store, _world, _world, _world, _world);
        _server.EnableMirroring<MadeUpPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);
        _connection = new Connection(_server, _store, _world, new TestNetwork().Parts(_server), _ => { });
        _window = new WindowModel(
            _server, _store, _world, _connection,
            new PenModel(
                Path.Combine(_folder, "settings.json"), _ => { },
                new PenGuard(_world, () => _server.Status.LastPenInputUs), runSave: save => save()));
        _window.SetPauseShortcut(works: true);
        _window.KeepsOutOfCaptures = () => true;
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
        _window.KeepsOutOfCaptures = () => false;

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.StartsWith("Mirroring can't start, because Windows wouldn't keep this window out", _window.Notice!, StringComparison.Ordinal);
        Assert.False(_server.IsAskingToMirror);
    }

    [Fact]
    public void It_needs_a_monitor_that_can_be_shown()
    {
        _world.Reach = null;

        _window.AskToMirror();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.StartsWith("Mirroring can't start, because the main monitor is rotated", _window.Notice!, StringComparison.Ordinal);
        Assert.False(_server.IsAskingToMirror);
    }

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
            (true, "Paused. A touch on the iPad shows this screen again."),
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
        Assert.Equal((3, "Paused. A touch on the iPad shows this screen again."), (posted.Count, _window.MirrorSignText));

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
#endif
