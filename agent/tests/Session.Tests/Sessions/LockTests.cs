using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// The pen while the PC is locked, asleep, someone else's, or showing another desktop (threat 30). Everything Windows
/// would say is simulated.
/// </summary>
public sealed class LockTests : IDisposable
{
    private const int SettleTurns = 10;
    private const int SuspendTurns = 600;
    private const long LongestTickGapUs = 1_000 * World.Ms;
    private static readonly byte[] KeyId = new byte[16];

    private readonly World _world = new();
    private readonly Pen _pen = new();
    private readonly PenInput _input;
    private readonly TestClient _client = new(KeyId, new byte[32]);
    private readonly List<TestClient> _others = [];
    private SessionServer _server;

    public LockTests()
    {
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
        _input = new PenInput(_pen, new PenRegion(0, 0, 1000, 1000), _world);
        _server = NewServer();
    }

    public void Dispose()
    {
        _pen.IsBroken = false;
        _server.Dispose();
        _client.Dispose();
        _others.ForEach(c => c.Dispose());
        _pen.Dispose();
    }

    [Fact]
    public void A_lock_that_no_message_told_of_is_found_at_the_next_tick()
    {
        BeginStroke();

        _world.IsOpen = false;
        _server.Tick();

        Assert.Equal(PenContact.OutOfRange, _pen.States[^1].Contact);
        NothingDraws();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_message_lifts_the_pen_at_once_even_when_the_desktop_still_looks_open(bool sleeps)
    {
        BeginStroke();

        if (sleeps)
            _server.Suspending();
        else
            _server.SessionChanged();

        Assert.Equal(PenContact.OutOfRange, _pen.States[^1].Contact);
        NothingDraws();
        // The next look can still be from before the lock.
        _server.Tick();
        NothingDraws();
    }

    [Fact]
    public void After_the_unlock_only_a_new_stroke_draws()
    {
        BeginStroke();
        _world.IsOpen = false;
        _server.Tick();
        // Begun while locked, so it isn't new after the unlock.
        Send(PenPhase.Up);
        Send(PenPhase.Down, stroke: 2);

        _world.IsOpen = true;
        Tick(SettleTurns);
        var before = _pen.States.Count;
        Send(PenPhase.Move, stroke: 2);
        Assert.Equal(before, _pen.States.Count);

        Send(PenPhase.Up, stroke: 2);
        Send(PenPhase.Down, stroke: 3);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void The_desktop_must_stay_open_for_a_second()
    {
        BeginStroke();
        _server.SessionChanged();
        Tick(SettleTurns - 1);
        NothingDraws();

        _world.IsOpen = false;
        _server.Tick();
        _world.IsOpen = true;
        Tick(SettleTurns - 1);
        NothingDraws();

        _server.Tick();
        Send(PenPhase.Down, stroke: 9);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void Before_sleeping_an_open_desktop_does_not_bring_the_pen_back()
    {
        BeginStroke();

        _server.Suspending();
        // Windows locks on its way to sleep, which must not shorten the wait.
        _server.SessionChanged();
        Tick(SuspendTurns - 1);
        NothingDraws();

        // Never told of waking up: the pen comes back all the same.
        _server.Tick();
        Send(PenPhase.Down, stroke: 9);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void After_waking_up_the_usual_second_is_enough()
    {
        BeginStroke();
        _server.Suspending();

        _server.Resumed();
        Tick(SettleTurns - 1);
        NothingDraws();

        _server.Tick();
        Send(PenPhase.Down, stroke: 9);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void Started_while_locked_nothing_draws_until_the_unlock()
    {
        _world.IsOpen = false;
        _server.Dispose();
        _server = NewServer();

        // Before the first tick.
        Connect();
        Send(PenPhase.Down);
        Assert.Empty(_pen.States);

        // Already open at the first tick, so that no tick ever found it closed.
        _world.IsOpen = true;
        Tick(SettleTurns);
        // The stroke that began while locked, whose start the pen never saw.
        Send(PenPhase.Move);
        Assert.Empty(_pen.States);

        Send(PenPhase.Down, stroke: 2);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void A_gap_in_the_ticks_is_a_sleep_that_nobody_told_of()
    {
        BeginStroke();

        _world.NowMicros += LongestTickGapUs + 1;
        _server.Tick();

        Assert.Equal(PenContact.OutOfRange, _pen.States[^1].Contact);
        NothingDraws();
        Tick(SettleTurns - 1);
        Send(PenPhase.Down, stroke: 9);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void Input_that_comes_before_the_first_tick_after_a_gap_is_dropped()
    {
        BeginStroke();

        _world.NowMicros += LongestTickGapUs + 1;

        NothingDraws();
    }

    [Fact]
    public void A_tick_that_is_a_second_old_is_still_good()
    {
        BeginStroke();
        var before = _pen.States.Count;

        _world.NowMicros += LongestTickGapUs;
        Send(PenPhase.Up);

        Assert.True(_pen.States.Count > before);
    }

    [Fact]
    public void A_clock_jump_after_suspending_is_a_wake_that_no_message_told_of()
    {
        BeginStroke();
        _server.Suspending();

        _world.NowMicros += LongestTickGapUs + 1;
        Tick(SettleTurns - 1);
        NothingDraws();

        _server.Tick();
        Send(PenPhase.Down, stroke: 9);
        // Over a second after the last touch it hovers first (ADR 0014, "The hover before a touch").
        _world.NowMicros += 16_000;
        _input.Tick();
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    [Fact]
    public void The_status_says_that_the_desktop_is_closed_only_when_it_stays_so()
    {
        _world.IsOpen = false;
        Tick(SettleTurns - 1);
        Assert.False(_server.Status.IsDesktopClosed);

        _server.Tick();
        Assert.True(_server.Status.IsDesktopClosed);

        // Unlocked, before the next tick has seen it, and then during the second of settling.
        _world.IsOpen = true;
        Assert.False(_server.Status.IsDesktopClosed);
        _server.Tick();
        Assert.False(_server.Status.IsDesktopClosed);
        _world.IsOpen = false;
        Assert.False(_server.Status.IsDesktopClosed);
    }

    [Fact]
    public void The_session_stays_and_is_answered()
    {
        BeginStroke();
        _client.Received.Clear();

        _world.IsOpen = false;
        _server.Tick();
        _client.Send(_server, seq => new Message.Ping(seq, 1));

        Assert.IsType<Message.Pong>(Assert.Single(_client.Messages()));
        Assert.Equal(KeyId, _server.Status.ConnectedKeyId);
    }

    [Theory]
    [InlineData(PairingStep.Code)]
    [InlineData(PairingStep.Question)]
    [InlineData(PairingStep.Saving)]
    public void No_step_of_a_pairing_survives_a_lock(object step)
    {
        var code = _server.ShowPairingCode();
        var device = Client(code);
        if ((PairingStep)step != PairingStep.Code)
        {
            device.Shake(_server);
            device.Send(_server, seq => new Message.DeviceName(seq, "new"));
        }

        if ((PairingStep)step == PairingStep.Saving)
            _server.AnswerPairing(_world.Question!, allow: true);
        Assert.Equal(step, _server.Status.Pairing);

        _server.SessionChanged();

        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        Assert.Null(_world.Question);
        var late = Client(code);
        _server.Receive(late.Init, late);
        Assert.Empty(late.Received);
    }

    [Fact]
    public void A_code_made_while_locked_ends_at_the_next_tick()
    {
        _world.IsOpen = false;
        _server.Tick();

        _server.ShowPairingCode();
        _server.Tick();

        Assert.Equal(PairingStep.None, _server.Status.Pairing);
    }

    [Fact]
    public void A_lift_that_fails_is_tried_again_and_nothing_else_reaches_the_pen()
    {
        BeginStroke();
        _server.ShowPairingCode();
        _pen.IsBroken = true;
        _world.IsOpen = false;

        Assert.Throws<InvalidOperationException>(_server.Tick);
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
        NothingDraws();

        _pen.IsBroken = false;
        _input.Tick();
        Assert.Equal(PenContact.OutOfRange, _pen.States[^1].Contact);
    }

    [Fact]
    public void A_pen_that_stays_broken_does_not_keep_a_silent_session_open()
    {
        BeginStroke();
        _pen.IsBroken = true;
        _world.IsOpen = false;
        Assert.Throws<InvalidOperationException>(_server.Tick);

        _world.NowMicros += 60_000 * World.Ms;
        Assert.Throws<InvalidOperationException>(_server.Tick);

        Assert.Null(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void The_users_pause_outlasts_a_lock()
    {
        _server.Pause();
        _world.IsOpen = false;
        _server.Tick();

        _world.IsOpen = true;
        Tick(SettleTurns);
        Assert.True(_server.Status.IsPaused);

        _world.IsOpen = false;
        _server.Tick();
        _server.Resume();
        Connect();
        Send(PenPhase.Down);
        Assert.Empty(_pen.States);
    }

    private SessionServer NewServer() => new(_world, _input, _world, _world, _world);

    private void Connect()
    {
        _world.Activate(_server, _client);
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 100));
        _client.Received.Clear();
    }

    private void BeginStroke()
    {
        Connect();
        Send(PenPhase.Down);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    private void NothingDraws()
    {
        var before = _pen.States.Count;
        Send(PenPhase.Move);
        Send(PenPhase.Up);
        Send(PenPhase.Hover);
        Send(PenPhase.Down, stroke: 2);
        Send(PenPhase.Move, stroke: 2);
        Assert.Equal(before, _pen.States.Count);
    }

    private void Tick(int turns)
    {
        for (var turn = 0; turn < turns; turn++)
            _server.Tick();
    }

    private void Send(PenPhase phase, ushort stroke = 1) => _client.Send(_server, seq =>
    {
        var now = (ulong)_world.NowMicros;
        var sample = new PenSample(now, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        return new Message.PenFrame(
            seq, stroke, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, _input.View?.Number ?? 0);
    });

    private TestClient Client(QrSecret code)
    {
        var client = new TestClient(code.KeyId, code.Secret);
        _others.Add(client);
        return client;
    }

    /// <summary>Remembers what it was told, and can fail as a missing device does.</summary>
    private sealed class Pen : IPenSink
    {
        public List<PenState> States { get; } = [];

        public bool IsBroken { get; set; }

        public bool Apply(in PenState state)
        {
            if (IsBroken)
                throw new InvalidOperationException("The pen broke");
            States.Add(state);
            return true;
        }

        public bool Lift() => Apply(default);

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
        }
    }
}
