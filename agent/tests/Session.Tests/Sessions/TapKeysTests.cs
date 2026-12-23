using Umbrapen.Core.Keys;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// Finger taps that undo and redo (ADR 0013, spec-v0 §4.7, threats 21 and 30). The keyboard only writes down what it
/// was asked to send; no key is ever sent.
/// </summary>
public sealed class TapKeysTests : IDisposable
{
    private const string Undo = "+11 +5A -5A -11";
    private const string Redo = "+11 +10 +5A -5A -10 -11";

    private static readonly byte[] KeyId = new byte[16];

    private readonly World _world = new();
    private readonly Keyboard _keys = new();
    private readonly TapKeys _taps;
    private readonly SessionServer _server;
    private readonly List<TestClient> _clients = [];
    private TestClient _client;
    private uint _seq;

    public TapKeysTests()
    {
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
        _taps = new TapKeys(_keys, _world) { IsOn = true };
        _server = new SessionServer(_world, _world, _world, _world, _world, taps: _taps);
        _client = Connect();
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _clients.ForEach(c => c.Dispose());
    }

    [Theory]
    [InlineData(ButtonKind.TwoFingerTap, Undo)]
    [InlineData(ButtonKind.ThreeFingerTap, Redo)]
    public void A_tap_sends_its_keys_in_one_call_by_virtual_key_code(ButtonKind kind, string keys)
    {
        Tap(kind);

        Assert.Equal([keys], _keys.Calls);
    }

    [Theory]
    [InlineData(ButtonKind.DoubleTap)]
    [InlineData(ButtonKind.Squeeze)]
    public void A_gesture_of_the_pencil_sends_nothing(ButtonKind kind)
    {
        Tap(kind);

        Assert.Empty(_keys.Calls);
    }

    [Fact]
    public void Switched_off_from_the_start_a_tap_is_only_counted()
    {
        var taps = new TapKeys(_keys, _world);
        Assert.False(taps.IsOn);
        _taps.IsOn = false;

        Tap();
        _world.IsStrokeOpen = true;
        Later(100);
        Tap();

        Assert.Empty(_keys.Calls);
        // The second one wouldn't have counted switched on either.
        Assert.Equal(1, _taps.CountedWhileOff);
        Assert.Null(_server.Status.LastPenInputUs);
    }

    [Fact]
    public void A_tap_during_a_stroke_is_dropped()
    {
        _world.IsStrokeOpen = true;
        Tap();
        _world.IsStrokeOpen = false;
        _server.Tick();

        Assert.Empty(_keys.Calls);
    }

    [Theory]
    [InlineData(250, 1)]
    [InlineData(251, 0)]
    [InlineData(-251, 0)]
    public void A_tap_counts_only_within_250_ms(int ageMs, int calls)
    {
        Send(seq => new Message.ButtonEvent(
            seq, (ulong)(_world.NowMicros - (ageMs * World.Ms)), ButtonKind.TwoFingerTap, ButtonPhase.Ended));

        Assert.Equal(calls, _keys.Calls.Count);
    }

    [Theory]
    [InlineData(10u, 1)]
    [InlineData(9u, 1)]
    [InlineData(11u, 2)]
    public void Only_a_newer_tap_counts(uint second, int calls)
    {
        Tap(seq: 10);
        Later(100);
        Tap(seq: second);

        Assert.Equal(calls, _keys.Calls.Count);
    }

    [Fact]
    public void Taps_less_than_100_ms_after_the_newest_one_are_dropped_counted_or_not()
    {
        Tap();
        Later(99);
        Tap();
        // 100 ms and more after the one that counted, but not after the dropped one.
        Later(99);
        Tap();
        Assert.Single(_keys.Calls);

        Later(100);
        Tap();
        Assert.Equal(2, _keys.Calls.Count);
    }

    [Fact]
    public void After_40_in_10_s_no_more_count()
    {
        Tap40();

        Tap();
        Assert.Equal(40, _keys.Calls.Count);

        // The first of them was 9.9 s ago.
        WaitWithSession(5_000);
        Later(900);
        Tap();
        Assert.Equal(40, _keys.Calls.Count);

        // And now 10 s ago.
        Later(100);
        Tap();
        Assert.Equal(41, _keys.Calls.Count);
    }

    [Fact]
    public void Neither_reconnecting_nor_a_pause_nor_another_device_resets_the_limits()
    {
        Tap40();

        Reconnect();
        Tap();
        _server.Pause();
        _server.Resume();
        _client = Connect();
        Later(100);
        Tap();
        _server.Disconnect(ByeReason.None);
        var other = Enumerable.Repeat((byte)1, 16).ToArray();
        Assert.True(_world.TryAdd(other, new byte[32], "another"));
        _client = Connect(other);
        Later(100);
        Tap();

        Assert.Equal(40, _keys.Calls.Count);
    }

    [Fact]
    public void Reconnecting_within_100_ms_of_a_tap_does_not_allow_the_next()
    {
        Tap();
        Reconnect();
        Later(99);
        Tap();

        Assert.Single(_keys.Calls);
    }

    [Fact]
    public void The_last_taps_number_is_forgotten_with_its_session()
    {
        Tap(seq: 500);
        Reconnect();
        Later(100);
        Tap(seq: 1);

        Assert.Equal(2, _keys.Calls.Count);
    }

    [Fact]
    public void A_tap_while_the_user_holds_a_modifier_is_dropped()
    {
        _keys.IsHeld = true;
        Tap();
        _keys.IsHeld = false;
        _server.Tick();

        Assert.Empty(_keys.Calls);
    }

    [Fact]
    public void A_tap_after_a_lock_is_dropped_before_any_tick_has_seen_it()
    {
        // The message of a lock or an administrator prompt can be late.
        _world.IsOpen = false;

        Tap();

        Assert.Empty(_keys.Calls);
        Assert.Equal(0, _taps.CountedWhileOff);
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("suspending")]
    [InlineData("missed ticks")]
    [InlineData("pairing")]
    [InlineData("paused")]
    public void A_tap_or_button_that_the_server_drops_is_never_sent(string why)
    {
        switch (why)
        {
            case "locked":
                _world.IsOpen = false;
                _server.Tick();
                break;
            case "suspending":
                _server.Suspending();
                break;
            case "missed ticks":
                _server.Tick();
                Later(1_001);
                break;
            case "pairing":
                var code = _server.ShowPairingCode();
                var device = new TestClient(code.KeyId, code.Secret);
                _clients.Add(device);
                device.Shake(_server);
                device.Send(_server, seq => new Message.DeviceName(seq, "new"));
                Assert.NotNull(_world.Question);
                break;
            default:
                _server.Pause();
                break;
        }

        _taps.IsOn = false;
        Tap();
        (_taps.IsOn, _taps.AreToolsOn) = (true, true);
        Later(100);
        Tap();
        Later(100);
        Tool();

        // Not even counted, and not kept for after it.
        Assert.Equal(0, _taps.CountedWhileOff);
        Assert.Empty(_keys.Calls);
    }

    [Theory]
    [InlineData(ButtonKind.TwoFingerTap, 0, "")]
    [InlineData(ButtonKind.TwoFingerTap, 1, "-11")]
    [InlineData(ButtonKind.TwoFingerTap, 2, "-5A -11")]
    [InlineData(ButtonKind.TwoFingerTap, 3, "-11")]
    [InlineData(ButtonKind.TwoFingerTap, 4, "")]
    [InlineData(ButtonKind.ThreeFingerTap, 2, "-10 -11")]
    [InlineData(ButtonKind.ThreeFingerTap, 3, "-5A -10 -11")]
    [InlineData(ButtonKind.ThreeFingerTap, 5, "-11")]
    public void A_release_is_owed_for_each_press_that_windows_took(ButtonKind kind, int took, string owed)
    {
        _keys.Takes.Enqueue(took);
        Tap(kind);

        _server.Tick();
        _server.Tick();

        Assert.Equal(owed.Length == 0 ? [] : [owed], _keys.Calls.Skip(1));
    }

    [Fact]
    public void Owed_releases_are_tried_at_every_tick_until_windows_takes_them()
    {
        _keys.Takes.Enqueue(2);
        _keys.Takes.Enqueue(0);
        _keys.Takes.Enqueue(1);
        Tap();

        for (var i = 0; i < 4; i++)
            _server.Tick();

        Assert.Equal([Undo, "-5A -11", "-5A -11", "-11"], _keys.Calls);
    }

    [Fact]
    public void A_tap_while_a_release_is_owed_is_dropped()
    {
        _keys.Takes.Enqueue(2);
        _keys.Takes.Enqueue(0);
        Tap();
        Later(100);
        Tap();
        _server.Tick();
        _server.Tick();

        Assert.Equal([Undo, "-5A -11", "-5A -11"], _keys.Calls);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("lock")]
    [InlineData("disconnect")]
    [InlineData("bye")]
    public void Releases_go_on_after_a_pause_a_lock_and_the_end_of_the_session(string how)
    {
        _keys.Takes.Enqueue(2);
        _keys.Takes.Enqueue(0);
        Tap();

        switch (how)
        {
            case "pause":
                _server.Pause();
                break;
            case "lock":
                _world.IsOpen = false;
                break;
            case "disconnect":
                _server.Disconnect(ByeReason.None);
                break;
            default:
                Send(seq => new Message.Bye(seq, (byte)ByeReason.Finished));
                break;
        }

        _server.Tick();
        _server.Tick();

        Assert.Equal([Undo, "-5A -11", "-5A -11"], _keys.Calls);
    }

    [Fact]
    public void Releases_are_tried_also_when_ending_the_session_throws()
    {
        _keys.Takes.Enqueue(2);
        Tap();
        _world.PenFails = true;
        // The session is over by its idle limit, and lifting the pen fails.
        _world.NowMicros += 3_001 * World.Ms;

        Assert.Throws<InvalidOperationException>(_server.Tick);

        Assert.Equal([Undo, "-5A -11"], _keys.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Releases_are_tried_once_more_at_exit(bool penFails)
    {
        _keys.Takes.Enqueue(2);
        Tap();
        _world.PenFails = penFails;

        if (penFails)
            Assert.Throws<InvalidOperationException>(_server.Dispose);
        else
            _server.Dispose();

        Assert.Equal([Undo, "-5A -11"], _keys.Calls);
    }

    [Fact]
    public void A_tap_that_was_sent_counts_as_pen_input_for_the_2_s_rule()
    {
        _world.LastInputUs = 5;

        Tap();

        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);
        Later(100);
        _world.LastInputUs = _world.NowMicros;
        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);
    }

    [Fact]
    public void A_tap_that_hangs_in_Windows_counts_as_pen_input_all_along()
    {
        long? seenUs = null;
        _keys.OnSend = () =>
        {
            _world.NowMicros += 3_000 * World.Ms;
            seenUs = _server.Status.LastPenInputUs;
        };

        Tap();

        Assert.Equal(_world.NowMicros, seenUs);
        Later(5);
        Assert.Equal(_world.NowMicros - (5 * World.Ms), _server.Status.LastPenInputUs);
    }

    [Fact]
    public void An_interrupted_stroke_still_counts_as_open_for_taps()
    {
        var pen = new PenInput(new Sink(), new PenRegion(0, 0, 1000, 1000), _world);
        using var server = new SessionServer(_world, pen, _world, _world, _world, taps: _taps);
        using var client = new TestClient(KeyId, new byte[32]);
        _world.Activate(server, client);
        client.Send(server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 100, 100));
        server.SessionChanged();
        // Begun while locked, so the pen never hears of it.
        Frame(PenPhase.Down);
        for (var i = 0; i < 10; i++)
            server.Tick();
        // The rest of the stroke doesn't draw, and the Pencil is still on the glass.
        Frame(PenPhase.Move);

        TapHere();
        Assert.Empty(_keys.Calls);

        Frame(PenPhase.Up);
        Later(100);
        TapHere();
        Assert.Equal([Undo], _keys.Calls);

        void Frame(PenPhase phase) => client.Send(server, seq =>
        {
            var now = (ulong)_world.NowMicros;
            var sample = new PenSample(
                now, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
            return new Message.PenFrame(
                seq, 1, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, pen.View?.Number ?? 0);
        });

        void TapHere() => client.Send(server, _ => new Message.ButtonEvent(
            _seq++, (ulong)_world.NowMicros, ButtonKind.TwoFingerTap, ButtonPhase.Ended));
    }

    [Theory]
    [InlineData(ToolId.Undo, Undo)]
    [InlineData(ToolId.Redo, Redo)]
    public void A_button_on_the_iPad_sends_its_keys_once(ToolId tool, string keys)
    {
        _taps.AreToolsOn = true;

        Tool(tool);
        _server.Tick();

        Assert.Equal([keys], _keys.Calls);
        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Taps_and_buttons_each_have_their_own_switch(bool taps, bool tools)
    {
        Assert.False(new TapKeys(_keys, _world).AreToolsOn);
        (_taps.IsOn, _taps.AreToolsOn) = (taps, tools);

        Tap(ButtonKind.TwoFingerTap);
        Later(100);
        Tool(ToolId.Redo);

        Assert.Equal([taps ? Undo : Redo], _keys.Calls);
        // Only taps are counted for the development build's table.
        Assert.Equal(taps ? 0 : 1, _taps.CountedWhileOff);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Taps_and_buttons_share_the_100_ms_gap(bool tapFirst)
    {
        _taps.AreToolsOn = true;
        Action tap = () => Tap(), tool = () => Tool();

        (tapFirst ? tap : tool)();
        Later(99);
        (tapFirst ? tool : tap)();

        Assert.Single(_keys.Calls);
        Later(100);
        (tapFirst ? tool : tap)();
        Assert.Equal(2, _keys.Calls.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Taps_and_buttons_share_the_40_in_10_s(bool toolsOn)
    {
        // A press that is only counted, because the buttons are switched off, counts too.
        _taps.AreToolsOn = toolsOn;
        for (var i = 0; i < 40; i++)
        {
            if (i % 2 == 0)
                Tap();
            else
                Tool();
            Later(100);
            _server.Tick();
        }

        _taps.AreToolsOn = true;
        Tap();
        Later(100);
        Tool();

        Assert.Equal(toolsOn ? 40 : 20, _keys.Calls.Count);
    }

    [Theory]
    [InlineData(true, 9u, 1)]
    [InlineData(true, 11u, 2)]
    [InlineData(false, 9u, 1)]
    [InlineData(false, 11u, 2)]
    public void Only_what_is_newer_than_the_last_tap_or_button_counts(bool tapFirst, uint second, int calls)
    {
        _taps.AreToolsOn = true;

        if (tapFirst)
            Tap(seq: 10);
        else
            Tool(seq: 10);
        Later(100);
        if (tapFirst)
            Tool(seq: second);
        else
            Tap(seq: second);

        Assert.Equal(calls, _keys.Calls.Count);
    }

    [Theory]
    [InlineData("stroke")]
    [InlineData("modifier")]
    [InlineData("late")]
    [InlineData("late lock message")]
    [InlineData("locked")]
    [InlineData("paused")]
    public void A_button_is_dropped_as_a_tap_is_and_never_kept(string why)
    {
        _taps.AreToolsOn = true;
        var ageMs = 0;
        switch (why)
        {
            case "stroke":
                _world.IsStrokeOpen = true;
                break;
            case "modifier":
                _keys.IsHeld = true;
                break;
            case "late":
                ageMs = 251;
                break;
            case "late lock message":
                _world.IsOpen = false;
                break;
            case "locked":
                _world.IsOpen = false;
                _server.Tick();
                break;
            default:
                _server.Pause();
                break;
        }

        Tool(ageMs: ageMs);
        (_world.IsStrokeOpen, _keys.IsHeld) = (false, false);
        _server.Tick();

        Assert.Empty(_keys.Calls);
    }

    [Fact]
    public void A_release_that_a_button_owes_is_tried_again_and_blocks_the_next_tap()
    {
        _taps.AreToolsOn = true;
        _keys.Takes.Enqueue(2);
        _keys.Takes.Enqueue(0);
        Tool();
        Later(100);
        Tap();
        _server.Tick();
        _server.Tick();

        Assert.Equal([Undo, "-5A -11", "-5A -11"], _keys.Calls);
    }

    private void Tool(ToolId tool = ToolId.Undo, uint? seq = null, int ageMs = 0) => Send(_ => new Message.ToolEvent(
        seq ?? _seq++, (ulong)(_world.NowMicros - (ageMs * World.Ms)), tool, ButtonPhase.Ended));

    private TestClient Connect(byte[]? keyId = null)
    {
        var client = new TestClient(keyId ?? KeyId, new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        return client;
    }

    private void Reconnect() => _client = Connect();

    /// <summary>Lets time pass without the session ending by its idle limit.</summary>
    private void WaitWithSession(int ms)
    {
        for (var i = 0; i < ms / 1_000; i++)
        {
            _world.NowMicros += 1_000 * World.Ms;
            Send(seq => new Message.Ping(seq, 1));
            var ping = _client.Messages().OfType<Message.Ping>().LastOrDefault();
            _server.Tick();
            ping ??= _client.Messages().OfType<Message.Ping>().LastOrDefault();
            if (ping is not null)
                _world.Answer(_server, _client, ping);
        }
    }

    /// <summary>40 taps that count, 100 ms apart, with the ticks that keep the server from seeing a sleep.</summary>
    private void Tap40()
    {
        for (var i = 0; i < 40; i++)
        {
            Tap();
            Later(100);
            _server.Tick();
        }
    }

    private void Later(int ms) => _world.NowMicros += ms * World.Ms;

    private void Send(Func<uint, Message> create) => _client.Send(_server, create);

    private void Tap(ButtonKind kind = ButtonKind.TwoFingerTap, uint? seq = null) => Send(_ =>
        new Message.ButtonEvent(seq ?? _seq++, (ulong)_world.NowMicros, kind, ButtonPhase.Ended));

    /// <summary>Sends nothing: it writes down each call, as "+11 +5A -5A -11" (virtual-key codes, down and up).</summary>
    private sealed class Keyboard : IKeyboard
    {
        public List<string> Calls { get; } = [];

        /// <summary>How many strokes the next calls take. All of them once this is empty.</summary>
        public Queue<int> Takes { get; } = [];

        public bool IsHeld { get; set; }

        /// <summary>Runs while Windows takes the strokes.</summary>
        public Action? OnSend { get; set; }

        public bool IsModifierHeld() => IsHeld;

        public int Send(ReadOnlySpan<KeyStroke> strokes)
        {
            var written = new List<string>();
            foreach (var stroke in strokes)
                written.Add($"{(stroke.IsUp ? '-' : '+')}{stroke.VirtualKey:X2}");
            Calls.Add(string.Join(' ', written));
            OnSend?.Invoke();
            return Takes.TryDequeue(out var taken) ? taken : strokes.Length;
        }
    }

    private sealed class Sink : IPenSink
    {
        public bool Apply(in PenState state) => true;

        public bool Lift() => true;

        public void Dispose()
        {
        }
    }
}
