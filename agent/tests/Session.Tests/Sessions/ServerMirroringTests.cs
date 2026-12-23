#if DEBUG
using Umbrapen.Core.Keys;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>When the server offers a mirroring, and what ends it.</summary>
public sealed class ServerMirroringTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    private readonly World _world = new();
    private readonly CountingKeyboard _keyboard = new();
    private readonly SessionServer _server;
    private readonly List<TestClient> _clients = [];

    public ServerMirroringTests()
    {
        Assert.True(_world.TryAdd(Id, Key, "iPad"));
        var taps = new TapKeys(_keyboard, _world) { IsOn = true, AreToolsOn = true };
        _server = new SessionServer(_world, _world, _world, _world, _world, taps: taps);
        for (var i = 0; i < 20; i++)
            _server.Tick();
    }

    public void Dispose()
    {
        _server.Dispose();
        foreach (var client in _clients)
            client.Dispose();
    }

    [Fact]
    public void Only_a_yes_on_the_PC_makes_one_offer()
    {
        Enable();
        var client = Activate();
        Hello(client);
        client.Send(_server, _world.PenFrame);
        Assert.IsType<Message.HelloAck>(Assert.Single(client.Messages()));

        var question = Ask();
        Assert.Empty(client.Messages());
        Assert.False(_server.IsMirroring);
        Assert.True(_server.AnswerMirroring(question, show: true));

        var offer = Assert.IsType<Message.MirrorOffer>(Assert.Single(client.Messages()));
        Assert.False(offer.AgentKey.Span.SequenceEqual(offer.ClientKey.Span));
        Assert.Equal(offer.Mirroring, _server.CurrentMirroring!.Number);
        Assert.True(_server.IsMirroring);
        // The same yes counts once, and a second question waits for the end.
        Assert.False(_server.AnswerMirroring(question, show: true));
        Assert.Null(_server.AskToMirror());
        Hello(client);
        Assert.IsType<Message.HelloAck>(Assert.Single(client.Messages()));
    }

    // A used code pairs nobody any more, but stays for its 2 minutes, to tell a second device why it can't.
    [Fact]
    public void An_iPad_that_has_just_been_paired_can_be_shown_the_monitor_at_once()
    {
        Enable();
        var pairing = AskToPair();
        _server.AnswerPairing(_world.Question!, allow: true);
        var key = pairing.Messages().OfType<Message.PairingKey>().Single();
        pairing.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Hello(Activate());

        Assert.True(_server.AnswerMirroring(Ask(), show: true));
    }

    [Fact]
    public void A_no_offers_nothing_and_the_pen_draws_again()
    {
        Enable();
        var client = Activate();
        Hello(client);

        Assert.False(_server.AnswerMirroring(Ask(), show: false));

        Assert.IsType<Message.HelloAck>(Assert.Single(client.Messages()));
        Assert.False(_server.IsAskingToMirror);
        client.Send(_server, _world.PenFrame);
        Assert.Equal("PenFrame", _world.Input[^1]);
        // After a no, the user may ask again.
        _ = Ask();
    }

    [Fact]
    public void While_the_question_is_open_the_pen_is_away_and_nothing_reaches_it()
    {
        Enable();
        var client = Activate();
        Hello(client);
        var lifts = _world.Interruptions;
        _world.Input.Clear();

        var question = Ask();
        Assert.Equal(lifts + 1, _world.Interruptions);
        client.Send(_server, _world.PenFrame);
        client.Send(_server, seq => new Message.ToolEvent(
            seq, (ulong)_world.NowMicros, ToolId.Undo, ButtonPhase.Ended));
        Live(client, seconds: 1);
        client.Send(_server, seq => new Message.ButtonEvent(
            seq, (ulong)_world.NowMicros, ButtonKind.TwoFingerTap, ButtonPhase.Ended));

        Assert.Empty(_world.Input);
        Assert.Equal(0, _keyboard.Sent);
        Assert.True(_server.AnswerMirroring(question, show: true));
        client.Send(_server, _world.PenFrame);
        Assert.Equal(["PenFrame"], _world.Input);
        // The button does press keys when nothing is asked.
        Live(client, seconds: 1);
        client.Send(_server, seq => new Message.ToolEvent(
            seq, (ulong)_world.NowMicros, ToolId.Undo, ButtonPhase.Ended));
        Assert.Equal(1, _keyboard.Sent);
    }

    [Fact]
    public void A_moved_view_ends_no_mirroring_and_is_held_back_while_the_question_is_open()
    {
        Enable();
        var client = Activate();
        Hello(client);
        var question = Ask();
        client.Send(_server, Wish);
        Assert.DoesNotContain("WantedView", _world.Input);
        Assert.True(_server.AnswerMirroring(question, show: true));

        client.Send(_server, Wish);
        _server.Tick();

        Assert.Equal("WantedView", _world.Input[^1]);
        Assert.True(_server.IsMirroring);

        Message Wish(uint seq) => new Message.WantedView(seq, (ulong)_world.NowMicros, 0.5f, 0.5f, 0.5f);
    }

    [Fact]
    public void A_pen_that_cannot_be_lifted_opens_no_question()
    {
        Enable();
        Hello(Activate());
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(() => _server.AskToMirror());

        Assert.False(_server.IsAskingToMirror);
        _world.PenFails = false;
    }

    [Theory]
    [InlineData("the option is off")]
    [InlineData("no iPad")]
    [InlineData("no hello yet")]
    [InlineData("paused")]
    [InlineData("a code is shown")]
    [InlineData("an iPad asks to pair")]
    [InlineData("an iPad is being saved")]
    [InlineData("just locked")]
    [InlineData("the desktop is closed")]
    [InlineData("the ticks stalled")]
    [InlineData("a question is open")]
    [InlineData("disposed")]
    public void The_question_does_not_open_while(string state)
    {
        if (state != "the option is off")
            Enable();
        if (state != "no iPad")
        {
            var client = Activate();
            if (state != "no hello yet")
                Hello(client);
        }

        switch (state)
        {
            case "paused":
                _server.Pause();
                break;
            case "a code is shown":
                _server.ShowPairingCode();
                break;
            case "an iPad asks to pair":
                AskToPair();
                break;
            case "an iPad is being saved":
                AskToPair();
                _server.AnswerPairing(_world.Question!, allow: true);
                break;
            case "just locked":
                _server.SessionChanged();
                break;
            case "the desktop is closed":
                _world.IsOpen = false;
                break;
            case "the ticks stalled":
                _world.NowMicros += 1_001 * Ms;
                break;
            case "a question is open":
                _ = Ask();
                break;
            case "disposed":
                _server.Dispose();
                break;
        }

        Assert.Null(_server.AskToMirror());
        Assert.Null(_server.CurrentMirroring);
    }

    [Theory]
    [MemberData(nameof(Ends))]
    public void Whatever_would_end_mirroring_answers_the_question_with_no(string end)
    {
        Enable();
        var client = Activate();
        Hello(client);
        var question = Ask();

        if (end == "stale offer")
            Live(client, seconds: 60);
        else
            End(end, client);

        Assert.False(_server.IsAskingToMirror);
        Assert.False(_server.AnswerMirroring(question, show: true));
        Assert.Null(_server.CurrentMirroring);
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("a minute over")]
    public void A_yes_that_comes_before_the_next_tick_saw_it_does_not_count(string change)
    {
        Enable();
        var client = Activate();
        Hello(client);
        var question = Ask();
        if (change == "locked")
        {
            _world.IsOpen = false;
        }
        else
        {
            Live(client, seconds: 59);
            Assert.True(_server.IsAskingToMirror);
            _world.NowMicros += 1_000 * Ms;
        }

        Assert.False(_server.AnswerMirroring(question, show: true));

        Assert.Null(_server.CurrentMirroring);
    }

    public static TheoryData<string> OtherScreens =>
    [
        "another monitor", "another place", "another resolution", "a rotation", "unknown", "an area half outside",
        "a larger area", "a smaller area inside",
    ];

    [Theory]
    [MemberData(nameof(OtherScreens))]
    public void What_the_question_did_not_name_ends_it_and_the_pen_goes_on(string change)
    {
        _world.Reach = Agreed;
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        Assert.Equal(Agreed, mirroring.Agreed);
        Live(client, seconds: 1);
        Assert.False(mirroring.IsEnded);

        _world.Reach = Other(change);
        _server.Tick();

        Assert.True(mirroring.IsEnded);
        Assert.Null(_server.CurrentMirroring);
        Assert.Equal(0, _world.Ends);
        // The old screen doesn't bring it back.
        _world.Reach = Agreed;
        _server.Tick();
        Assert.False(_server.IsMirroring);
    }

    [Theory]
    [MemberData(nameof(OtherScreens))]
    public void A_change_that_is_told_ends_it_without_a_tick(string change)
    {
        _world.Reach = Agreed;
        var (_, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        _server.ScreenChanged();
        Assert.False(mirroring.IsEnded);

        _world.Reach = Other(change);
        _server.ScreenChanged();

        Assert.True(mirroring.IsEnded);
    }

    [Fact]
    public void A_screen_that_cannot_be_read_ends_it_and_the_desktop_is_still_looked_at()
    {
        var (_, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        var looks = 0;
        _world.OnLook = () => looks++;
        _world.ReachFails = true;

        Assert.Throws<InvalidOperationException>(_server.Tick);

        Assert.True(mirroring.IsEnded);
        Assert.NotEqual(0, looks);
        Assert.Null(_server.CurrentMirroring);
    }

    [Theory]
    [MemberData(nameof(OtherScreens))]
    public void A_yes_is_worth_nothing_once_the_screen_is_another(string change)
    {
        Enable();
        Hello(Activate());
        _world.Reach = Agreed;
        var question = Ask();
        Assert.Equal(Agreed, question.Agreed);

        _world.Reach = Other(change);

        Assert.False(_server.AnswerMirroring(question, show: true));
        Assert.Null(_server.CurrentMirroring);
    }

    [Fact]
    public void The_question_closes_when_the_screen_changes_and_going_back_does_not_revive_it()
    {
        Enable();
        Hello(Activate());
        var question = Ask();
        var before = _world.Reach;

        _world.Reach = Agreed with { Monitor = Agreed.Monitor with { Device = "two" } };
        _server.Tick();

        Assert.False(_server.IsAskingToMirror);
        _world.Reach = before;
        Assert.False(_server.AnswerMirroring(question, show: true));
    }

    [Fact]
    public void Without_a_known_screen_there_is_no_question()
    {
        Enable();
        Hello(Activate());
        _world.Reach = null;

        Assert.Null(_server.AskToMirror());

        Assert.False(_server.IsAskingToMirror);
    }

    [Fact]
    public void It_ends_when_nobody_has_seen_the_sign_for_three_seconds()
    {
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        Live(client, seconds: 10);
        Live(client, seconds: 3, seesSign: false);
        Assert.False(mirroring.IsEnded);

        Live(client, seconds: 1, seesSign: false);

        Assert.True(mirroring.IsEnded);
        Assert.False(_server.IsMirroring);
    }

    /// <summary>A quarter of a monitor, in its middle.</summary>
    private static readonly MirrorScope Agreed =
        new(new MonitorPlace("one", new PenRegion(0, 0, 1920, 1080), 0), new PenRegion(480, 270, 960, 540));

    private static MirrorScope? Other(string change) => change switch
    {
        "another monitor" => Agreed with { Monitor = Agreed.Monitor with { Device = "two" } },
        "another place" => Agreed with { Monitor = Agreed.Monitor with { Edges = new PenRegion(1, 0, 1920, 1080) } },
        "another resolution" =>
            Agreed with { Monitor = Agreed.Monitor with { Edges = new PenRegion(0, 0, 2560, 1440) } },
        "a rotation" => Agreed with { Monitor = Agreed.Monitor with { RotationDeg = 180 } },
        "an area half outside" => Agreed with { Area = new PenRegion(481, 270, 960, 540) },
        "a larger area" => Agreed with { Area = Agreed.Monitor.Edges },
        "a smaller area inside" => Agreed with { Area = new PenRegion(480, 270, 480, 270) },
        _ => null,
    };

    [Fact]
    public void It_ends_after_2_minutes_without_touch()
    {
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        Live(client, seconds: 100);
        client.Send(_server, seq => Frame(seq, PenPhase.Down));
        Live(client, seconds: 119);
        Assert.True(_server.IsMirroring);

        // What an iPad that nobody touches sends, or a finger, isn't touch.
        client.Send(_server, seq => Frame(seq, PenPhase.Hover));
        client.Send(_server, seq => Frame(seq, PenPhase.Leave));
        client.Send(_server, seq => new Message.ButtonEvent(
            seq, (ulong)_world.NowMicros, ButtonKind.TwoFingerTap, ButtonPhase.Ended));
        client.Send(_server, seq => new Message.ToolEvent(
            seq, (ulong)_world.NowMicros, ToolId.Undo, ButtonPhase.Ended));
        Hello(client);
        Assert.True(mirroring.TrySeal([2], new byte[64], pictureFromUs: null, out var _));
        Assert.True(mirroring.TryReceive(Shown(iPad, 1), this));
        Live(client, seconds: 1);

        Assert.True(mirroring.IsEnded);
        Assert.False(_server.IsMirroring);
        // The pen goes on.
        client.Send(_server, _world.PenFrame);
        Assert.Equal("PenFrame", _world.Input[^1]);
        Assert.Null(_server.CurrentMirroring);
    }

    [Fact]
    public void Old_pen_input_is_no_touch()
    {
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        Live(client, seconds: 60);
        var old = client.Seal(seq => Frame(seq, PenPhase.Move));
        Live(client, seconds: 59);
        _server.Receive(old, client);
        Assert.False(mirroring.IsEnded);

        Live(client, seconds: 1);

        Assert.True(mirroring.IsEnded);
    }

    [Fact]
    public void It_ends_after_30_minutes_however_much_the_pen_touches()
    {
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        for (var second = 0; second < (30 * 60) - 1; second++)
        {
            Live(client, seconds: 1);
            client.Send(_server, seq => Frame(seq, PenPhase.Move));
        }

        Assert.True(_server.IsMirroring);
        Live(client, seconds: 1);

        Assert.True(mirroring.IsEnded);
        Assert.False(_server.IsMirroring);
    }

    [Fact]
    public void Stop_ends_the_pictures_without_waiting_for_the_lock_and_leaves_the_pen()
    {
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _world.OnHandle = _ =>
        {
            held.Set();
            release.Wait(Patience);
        };
        var injection = Start(() => client.Send(_server, _world.PenFrame));
        Assert.True(held.Wait(Patience, TestContext.Current.CancellationToken));

        _server.StopPictures();

        Assert.True(mirroring.IsEnded);
        Assert.False(_server.IsMirroring);
        // Stop came back while the pen call still holds the lock.
        Assert.True(injection.IsAlive);
        release.Set();
        Assert.True(injection.Join(Patience));
        Assert.Equal(Id, _server.Status.ConnectedKeyId);
    }

    [Fact]
    public void With_the_option_off_nothing_is_offered()
    {
        var client = Activate();

        Hello(client);

        Assert.Empty(client.Messages().OfType<Message.MirrorOffer>());
        Assert.Null(_server.CurrentMirroring);
        Assert.Null(_server.Pictures);
    }

    public static TheoryData<string> Ends =>
    [
        "pause", "remove", "disconnect", "dispose", "session changed", "suspending", "resumed", "desktop closed",
        "silent session", "new session", "bye", "new code", "stale offer",
    ];

    [Theory]
    [MemberData(nameof(Ends))]
    public void Every_end_of_the_pen_ends_the_mirroring_for_good(string end)
    {
        Enable();
        var client = Activate();
        Hello(client);
        var mirroring = Agree();
        Assert.False(mirroring.IsEnded);

        End(end, client);

        Assert.True(mirroring.IsEnded);
        Assert.Null(_server.CurrentMirroring);

        // It never starts again by itself, not even for a new session.
        _server.Resume();
        _world.IsOpen = true;
        for (var i = 0; i < 700; i++)
        {
            _world.NowMicros += 100 * Ms;
            _server.Tick();
        }

        if (end is "dispose" or "remove")
            return;
        var again = Activate();
        Hello(again);
        Assert.Empty(again.Messages().OfType<Message.MirrorOffer>());
        Assert.Null(_server.CurrentMirroring);
    }

    [Fact]
    public void The_mirroring_is_marked_before_the_pen_is_lifted_and_ends_when_the_lift_throws()
    {
        Enable();
        var client = Activate();
        Hello(client);
        var mirroring = Agree();
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(_server.Pause);

        Assert.True(mirroring.IsEnded);
        Assert.Null(_server.CurrentMirroring);
        _world.PenFails = false;
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("session changed")]
    [InlineData("disconnect")]
    [InlineData("suspending")]
    [InlineData("resumed")]
    [InlineData("dispose")]
    [InlineData("remove")]
    public void An_end_stops_the_pictures_while_the_pen_holds_the_lock(string end)
    {
        var (client, mirroring, iPad) = Mirrored();
        using var owned = iPad;
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _world.OnHandle = message =>
        {
            if (message is not Message.PenFrame)
                return;
            held.Set();
            release.Wait(Patience);
        };
        var injection = Start(() => client.Send(_server, _world.PenFrame));
        Assert.True(held.Wait(Patience, TestContext.Current.CancellationToken));
        Assert.True(mirroring.TrySeal([2], new byte[64], pictureFromUs: null, out _));

        var ending = Start(() => End(end, client));
        var stopped = SpinWait.SpinUntil(() => mirroring.IsEnded, Patience);
        var isSealed = mirroring.TrySeal([2], new byte[64], pictureFromUs: null, out _);
        release.Set();

        Assert.True(injection.Join(Patience));
        Assert.True(ending.Join(Patience));
        Assert.True(stopped);
        Assert.False(isSealed);
    }

    [Theory]
    [InlineData("pause", true)]
    [InlineData("remove", true)]
    [InlineData("remove another", false)]
    public void An_offer_made_while_an_end_waits_for_the_lock_is_marked_from_the_start(string end, bool isMarked)
    {
        Enable();
        var client = Activate();
        Hello(client);
        var question = Ask();
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _world.OnLook = () =>
        {
            held.Set();
            release.Wait(Patience);
        };
        bool? endedWhenSent = null;
        client.OnSend = () => endedWhenSent ??= _server.CurrentMirroring?.IsEnded;
        var isOffered = false;
        var answer = Start(() => isOffered = _server.AnswerMirroring(question, show: true));
        Assert.True(held.Wait(Patience, TestContext.Current.CancellationToken));
        var ending = Start(() => End(end, client));
        Assert.True(SpinWait.SpinUntil(() => ending.ThreadState.HasFlag(ThreadState.WaitSleepJoin), Patience));

        release.Set();

        Assert.True(answer.Join(Patience));
        Assert.True(ending.Join(Patience));
        Assert.Equal(isMarked, endedWhenSent);
        Assert.Equal(!isMarked, isOffered);
    }

    [Fact]
    public void A_stop_between_the_question_and_the_offer_marks_it_from_the_start()
    {
        Enable();
        var client = Activate();
        Hello(client);
        // One from before the question changes nothing.
        _server.StopPictures();
        var question = Ask();
        bool? endedWhenSent = null;
        client.OnSend = () => endedWhenSent ??= _server.CurrentMirroring?.IsEnded;

        _server.StopPictures();

        Assert.False(_server.AnswerMirroring(question, show: true));
        Assert.True(endedWhenSent);
        Assert.True(_server.CurrentMirroring!.IsEnded);
        _server.Tick();
        Assert.True(_server.AnswerMirroring(Ask(), show: true));
    }

    private MirrorQuestion Ask()
    {
        var question = _server.AskToMirror();
        Assert.NotNull(question);
        return question;
    }

    private Mirroring Agree()
    {
        Assert.True(_server.AnswerMirroring(Ask(), show: true));
        return _server.CurrentMirroring!;
    }

    /// <summary>An iPad that was agreed to and has opened its picture connection.</summary>
    private (TestClient Client, Mirroring Mirroring, PictureChannel IPad) Mirrored()
    {
        Enable();
        var client = Activate();
        Hello(client);
        var mirroring = Agree();
        var offer = client.Messages().OfType<Message.MirrorOffer>().Single();
        var iPad = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        Assert.True(mirroring.TryReceive(Shown(iPad, 0), this));
        return (client, mirroring, iPad);
    }

    private static byte[] Shown(PictureChannel iPad, ulong count)
    {
        Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
        var packet = new byte[2_000];
        Assert.True(iPad.TrySeal(
            shown[..Codec.Encode(new Message.PictureShown((uint)count, count), shown)], packet, out var length));
        return packet[..length];
    }

    private Message Frame(uint seq, PenPhase phase) => _world.PenFrame(seq, phase);

    /// <summary>Time passes with the app's ticks, and the pen session stays alive.</summary>
    private void Live(TestClient client, int seconds, bool seesSign = true)
    {
        for (var i = 0; i < seconds; i++)
        {
            _world.NowMicros += 1_000 * Ms;
            var now = (ulong)_world.NowMicros;
            client.Send(_server, seq => new Message.Pong(seq, now, now, now));
            _server.Tick();
            if (seesSign)
                _server.SignSeen();
        }
    }

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static Thread Start(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.Start();
        return thread;
    }

    private void End(string end, TestClient client)
    {
        switch (end)
        {
            case "pause":
                _server.Pause();
                break;
            case "remove":
                _world.Devices.Clear();
                _server.Remove(Id);
                break;
            case "remove another":
                _server.Remove(new byte[16]);
                break;
            case "disconnect":
                _server.Disconnect(ByeReason.Finished);
                break;
            case "dispose":
                _server.Dispose();
                break;
            case "session changed":
                _server.SessionChanged();
                break;
            case "suspending":
                _server.Suspending();
                break;
            case "resumed":
                _server.Resumed();
                break;
            case "desktop closed":
                _world.IsOpen = false;
                _server.Tick();
                break;
            case "silent session":
                _world.NowMicros += 3_001 * Ms;
                _server.Tick();
                break;
            case "new session":
                Activate();
                break;
            case "bye":
                client.Send(_server, seq => new Message.Bye(seq, 1));
                break;
            case "new code":
                _server.ShowPairingCode();
                _server.HidePairingCode();
                break;
            default:
                // The pen's session stays alive while nobody takes the offer.
                for (var i = 0; i < 11; i++)
                {
                    _world.NowMicros += 1_000 * Ms;
                    var now = (ulong)_world.NowMicros;
                    client.Send(_server, seq => new Message.Pong(seq, now, now, now));
                    _server.Tick();
                }

                break;
        }
    }

    private void Enable() =>
        _server.EnableMirroring<NoPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach);

    private TestClient Activate()
    {
        var client = new TestClient(Id, Key);
        _clients.Add(client);
        _world.Activate(_server, client);
        return client;
    }

    private TestClient AskToPair()
    {
        var code = _server.ShowPairingCode();
        var client = new TestClient(code.KeyId, code.Secret);
        _clients.Add(client);
        client.Shake(_server);
        client.Send(_server, seq => new Message.DeviceName(seq, "new"));
        return client;
    }

    private void Hello(TestClient client) =>
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));

    /// <summary>Counts what it is given. No key is pressed.</summary>
    private sealed class CountingKeyboard : IKeyboard
    {
        public int Sent { get; private set; }

        public bool IsModifierHeld() => false;

        public int Send(ReadOnlySpan<KeyStroke> strokes)
        {
            Sent++;
            return strokes.Length;
        }
    }

    private sealed class NoPictures : INamedPictureSource
    {
        public static string WhatItShows => "Nothing.";

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            loss = null;
            return false;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
            throw new InvalidOperationException("No pictures here.");

        public void Clear()
        {
        }

        public void Dispose()
        {
        }
    }
}
#endif
