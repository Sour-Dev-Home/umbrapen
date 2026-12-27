using System.Diagnostics;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>A stroke's whole way, from the client's encrypted packets to the pen.</summary>
public sealed class PenInputTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] KeyId = new byte[16];

    private readonly World _world = new();
    private readonly RecordingSink _pen = new();
    private readonly DelayStats _delay = new();
    private readonly TimerClock _timerClock;
    private float _pressure01 = 0.5f;
    private readonly PenInput _input;
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]);

    public PenInputTests()
    {
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
        _timerClock = new TimerClock(_world);
        _input = new PenInput(_pen, new PenRegion(0, 0, 1000, 1000), _timerClock, _delay);
        _server = new SessionServer(_world, _input, _world, _world, _world, _delay);
        _world.Activate(_server, _client);
    }

    public void Dispose()
    {
        _server.Dispose();
        _client.Dispose();
        _pen.Dispose();
    }

    [Fact]
    public void A_stroke_reaches_the_pen_once_the_surface_is_known()
    {
        Send(PenPhase.Down, 0.25f);
        Assert.Empty(_pen.States);

        SayHello();
        Send(PenPhase.Move, 0.5f);

        var state = Assert.Single(_pen.States);
        Assert.Equal((500, 500, 512u, PenContact.Contact), (state.X, state.Y, state.Pressure, state.Contact));
    }

    [Fact]
    public void The_surface_decides_the_scale()
    {
        SayHello(width: 200, height: 100);

        Send(PenPhase.Down, 0.25f);

        // The iPad covers the middle of the square monitor, all of its width and half of its height.
        Assert.Equal((250, 500), (_pen.States[0].X, _pen.States[0].Y));
    }

    [Fact]
    public void The_pressure_can_be_read_while_the_pen_is_stuck_and_is_gone_after_a_pause()
    {
        float? read = null;
        var wasRead = false;
        _pen.OnApply = () =>
        {
            _pen.OnApply = null;
            // From another thread, as the window's, while this one holds the pen.
            var window = new Thread(() => read = _input.Pressing01);
            window.Start();
            wasRead = window.Join(TimeSpan.FromSeconds(5));
        };
        SayHello();

        Send(PenPhase.Down, 0.5f);

        Assert.True(wasRead);
        Assert.Equal(0.5f, read);
        _server.Pause();
        Assert.Null(_input.Pressing01);
    }

    [Fact]
    public void A_choice_never_waits_for_the_pen_and_counts_from_the_next_stroke()
    {
        var firm = new PenSettings(PenFeel.Firm);
        var wasTaken = false;
        _pen.OnApply = () =>
        {
            _pen.OnApply = null;
            // From another thread, as the window's, while this one holds the pen.
            var window = new Thread(() => _input.Choose(firm));
            window.Start();
            wasTaken = window.Join(TimeSpan.FromSeconds(5));
        };
        SayHello();

        Send(PenPhase.Down, 0.5f);
        Send(PenPhase.Move, 0.5f);
        Send(PenPhase.Up, 0.5f);
        _server.Receive(Seal(PenPhase.Down, 0.5f, stroke: 2), _client);

        Assert.True(wasTaken);
        // Half the pressure as it came, then on the firm curve.
        Assert.Equal([512u, 512u, 0u, 294u], _pen.States.Select(s => s.Pressure));
    }

    [Fact]
    public void The_pen_rises_without_the_servers_help()
    {
        SayHello();
        Send(PenPhase.Down, 0.5f);

        _world.NowMicros += 100 * Ms;
        _input.Tick();

        Assert.Equal(PenContact.Hover, _pen.States[^1].Contact);
    }

    [Fact]
    public void The_pen_is_lifted_when_the_session_ends()
    {
        SayHello();
        Send(PenPhase.Down, 0.5f);

        _server.Disconnect(ByeReason.Paused);

        Assert.Equal(PenContact.OutOfRange, _pen.States[^1].Contact);
    }

    [Fact]
    public async Task The_timer_and_the_server_take_turns()
    {
        SayHello();
        var done = false;
        // Ahead of the server's clock, so that every tick finds a pen to lift.
        _timerClock.AheadUs = 1_000 * Ms;

        var ticks = 0;
        var timer = Task.Run(
            () =>
            {
                while (!Volatile.Read(ref done))
                {
                    _input.Tick();
                    Interlocked.Increment(ref ticks);
                }
            },
            TestContext.Current.CancellationToken);
        // Until both had many turns: on a busy machine 200 frames could be over before the first tick.
        var started = Stopwatch.StartNew();
        for (var i = 0; (i < 200 || Volatile.Read(ref ticks) < 200) && started.Elapsed.TotalSeconds < 20; i++)
        {
            // As fast as the limit on samples allows.
            _world.NowMicros += 8 * Ms;
            _server.Receive(Seal(PenPhase.Move, 0.5f, samples: 8), _client);
        }

        Volatile.Write(ref done, true);
        await timer;

        Assert.False(_pen.Overlapped);
        Assert.Contains(_pen.States, s => s.Contact == PenContact.OutOfRange);
    }

    [Fact]
    public void The_delay_is_measured_from_the_touch_to_the_return_of_the_injection_call()
    {
        SayHello();
        // Sent 4 ms after the touch, 7 ms on the way, and Windows takes 2 ms to take it.
        var frame = Seal(PenPhase.Down, 0.5f, ageUs: 4 * Ms);
        _world.NowMicros += 7 * Ms;
        _pen.OnApply = () => _world.NowMicros += 2 * Ms;

        _server.Receive(frame, _client);

        var summary = _delay.Summarise();
        Assert.Equal(1, summary.Injected);
        Assert.Equal(7 * Ms, summary.Network.MaxUs);
        Assert.Equal(2 * Ms, summary.Inject.MaxUs);
        Assert.Equal(13 * Ms, summary.Total.MaxUs);
    }

    [Fact]
    public void The_time_from_the_socket_read_to_the_pen_is_not_counted_as_network()
    {
        SayHello();
        var frame = Seal(PenPhase.Down, 0.5f, ageUs: 4 * Ms);
        _world.NowMicros += 7 * Ms;

        _server.Receive(frame, _client, readUs: _world.NowMicros - 300);

        var summary = _delay.Summarise();
        Assert.Equal(300, summary.Checks.MaxUs);
        Assert.Equal(0, summary.Lock.MaxUs);
        Assert.Equal((7 * Ms) - 300, summary.Network.MaxUs);
        Assert.Equal(11 * Ms, summary.Total.MaxUs);
    }

    [Fact]
    public void The_wait_for_the_servers_lock_is_its_own_stage()
    {
        SayHello();
        var first = Seal(PenPhase.Down, 0.25f);
        var second = Seal(PenPhase.Move, 0.5f);
        Thread? waiting = null;
        _pen.OnApply = () =>
        {
            _pen.OnApply = null;
            waiting = new Thread(() => _server.Receive(second, _client)) { IsBackground = true };
            waiting.Start();
            Assert.True(SpinWait.SpinUntil(
                () => (waiting.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0,
                TimeSpan.FromSeconds(30)));
            _world.NowMicros += 5 * Ms;
        };

        _server.Receive(first, _client);
        Assert.True(waiting!.Join(TimeSpan.FromSeconds(30)));

        var summary = _delay.Summarise();
        Assert.Equal((2L, 5 * Ms), (summary.Lock.Count, summary.Lock.MaxUs));
        Assert.Equal(0, summary.Checks.MaxUs);
    }

    [Fact]
    public void The_clock_estimate_says_how_far_it_may_be_off()
    {
        // A new session, whose ping is answered 6 ms after it was sent.
        using var late = new TestClient(KeyId, new byte[32]);
        late.Shake(_server);
        late.Send(_server, seq => new Message.Ping(seq, 1));
        var ping = late.Messages().OfType<Message.Ping>().Single();
        _world.NowMicros += 6 * Ms;
        _world.Answer(_server, late, ping);
        late.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 100));
        late.Send(_server, seq => new Message.PenFrame(
            seq, 1, (ulong)_world.NowMicros, new[] { Sample(PenPhase.Down, 0.5f, (ulong)_world.NowMicros) },
            ReadOnlyMemory<PenSample>.Empty, View));

        Assert.Equal(3 * Ms, _delay.Summarise().ClockErrorUs);
    }

    [Fact]
    public void A_report_of_the_page_reaches_the_figures_and_not_the_pen()
    {
        SayHello();

        _client.Send(_server, Report);

        Assert.Equal(1, _delay.Summarise().Event.Count);
        Assert.Empty(_pen.States);
    }

    [Fact]
    public void A_report_of_the_page_does_not_keep_the_pen_down()
    {
        SayHello();
        Send(PenPhase.Down, 0.5f);
        _world.NowMicros += 90 * Ms;
        _client.Send(_server, Report);
        _world.NowMicros += 20 * Ms;

        _input.Tick();

        Assert.Equal(PenContact.Hover, _pen.States[^1].Contact);
    }

    [Fact]
    public void A_report_is_ignored_where_nothing_is_measured()
    {
        var pen = new RecordingSink();
        var input = new PenInput(pen, new PenRegion(0, 0, 1000, 1000), _timerClock);
        using var server = new SessionServer(_world, input, _world, _world, _world);
        using var client = new TestClient(KeyId, new byte[32]);
        _world.Activate(server, client);

        client.Send(server, Report);

        Assert.Empty(pen.States);
        Assert.Equal((0, 0), (server.UnreadableMessages, server.DroppedPackets));
    }

    [Fact]
    public void A_report_from_a_session_that_is_not_open_counts_for_nothing()
    {
        SayHello();
        using var pairing = AskToPair();

        pairing.Send(_server, Report);

        Assert.Equal(0, _delay.Summarise().Event.Count);
    }

    [Fact]
    public void A_report_sent_while_the_pen_is_withheld_counts_for_nothing()
    {
        SayHello();
        _server.SessionChanged();

        _client.Send(_server, Report);
        Assert.Equal(0, _delay.Summarise().Event.Count);

        // The control: the same report counts once the desktop has been open for a second.
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        _client.Send(_server, Report);
        Assert.Equal(1, _delay.Summarise().Event.Count);
    }

    private static Message.Diagnostics Report(uint seq)
    {
        var counts = new ushort[StageCounts.BucketCount];
        counts[4] = 1;
        var stage = new StageCounts(1_000, counts);
        var none = new StageCounts(0, new ushort[StageCounts.BucketCount]);
        return new Message.Diagnostics(seq, 0, 0, 0, 0, 0, 0, stage, none, none, none);
    }

    [Fact]
    public void A_later_sample_of_a_frame_waits_for_the_injection_of_the_one_before()
    {
        SayHello();
        _pen.OnApply = () => _world.NowMicros += 2 * Ms;

        _client.Send(_server, seq =>
        {
            var now = (ulong)_world.NowMicros;
            var first = Sample(PenPhase.Down, 0.25f, now - (4 * Ms));
            return new Message.PenFrame(
                seq, 1, now, new[] { first, Sample(PenPhase.Move, 0.5f, now - (1 * Ms)) },
                ReadOnlyMemory<PenSample>.Empty, View);
        });

        var summary = _delay.Summarise();
        // Each call's own 2 ms. The second sample's wait for the first is in its total: 1 + 4 ms, under 4 + 2.
        Assert.Equal((2L, 2 * Ms), (summary.Inject.Count, summary.Inject.MaxUs));
        Assert.Equal(6 * Ms, summary.Total.MaxUs);
        // Of the two only the second is the frame's newest.
        Assert.Equal((1L, 5 * Ms), (summary.Newest.Count, summary.Newest.MaxUs));
    }

    [Fact]
    public void An_older_sample_does_not_count_as_the_newest_when_Windows_refuses_that_one()
    {
        SayHello();
        var calls = 0;
        _pen.OnApply = () => _pen.Refuses = ++calls > 1;

        _client.Send(_server, seq =>
        {
            var now = (ulong)_world.NowMicros;
            return new Message.PenFrame(
                seq, 1, now,
                new[] { Sample(PenPhase.Down, 0.25f, now - (4 * Ms)), Sample(PenPhase.Move, 0.5f, now - (1 * Ms)) },
                ReadOnlyMemory<PenSample>.Empty, View);
        });

        var summary = _delay.Summarise();
        Assert.Equal((1L, 0L), (summary.Injected, summary.Newest.Count));
    }

    [Fact]
    public void A_sample_that_Windows_refuses_is_not_counted_as_injected()
    {
        SayHello();
        _pen.Refuses = true;

        Send(PenPhase.Down, 0.5f);

        var summary = _delay.Summarise();
        Assert.Equal((0L, 1L), (summary.Injected, summary.NotInjected));
    }

    [Fact]
    public void A_keepalive_of_a_still_pen_is_injected_and_counted_as_a_repeat()
    {
        SayHello();
        Send(PenPhase.Down, 0.5f);
        Send(PenPhase.Move, 0.5f);
        var states = _pen.States.Count;
        var summary = _delay.Summarise();

        Assert.Equal((2, 1L, 1L, 0L), (states, summary.Injected, summary.Repeats, summary.NotInjected));
    }

    [Theory]
    // A still pen whose event is older than its frame, a pen that moved, and two samples at once.
    [InlineData(0.5f, 1_000, 1)]
    [InlineData(0.6f, 0, 1)]
    [InlineData(0.5f, 0, 2)]
    public void Anything_else_is_not_a_repeat(float x, long ageUs, int samples)
    {
        SayHello();
        Send(PenPhase.Down, 0.5f);

        _server.Receive(Seal(PenPhase.Move, x, samples, ageUs), _client);

        Assert.Equal((0L, 1L + samples), (_delay.Summarise().Repeats, _delay.Summarise().Injected));
    }

    [Fact]
    public void Measuring_a_frame_allocates_nothing()
    {
        _input.Handle(new Message.Hello(1, 0, 0, ClientKind.Web, 0, 100, 100), _world.NowMicros);
        _pen.IsSilent = true;
        var now = _world.NowMicros;

        var rounds = Allocations.AssertNone(round =>
        {
            Message[] frames = [.. Enumerable.Range(round * 100, 100).Select(i => new Message.PenFrame(
                (uint)i + 2, 1, (ulong)now, new[] { Sample(PenPhase.Move, i % 2 * 0.5f, (ulong)now) },
                ReadOnlyMemory<PenSample>.Empty, View))];
            return () =>
            {
                for (var i = 0; i < frames.Length; i++)
                    _input.Handle(frames[i], now + (((round * 100) + i) * 10 * Ms), 0);
            };
        });

        Assert.Equal(rounds * 100, _delay.Summarise().Injected);
    }

    [Fact]
    public void Samples_that_do_not_reach_the_pen_are_not_counted_as_injected()
    {
        // No surface yet.
        _server.Receive(Seal(PenPhase.Down, 0.5f, samples: 2), _client);
        SayHello();
        var late = Seal(PenPhase.Down, 0.5f, samples: 3);
        _world.NowMicros += 251 * Ms;
        _server.Receive(late, _client);

        var summary = _delay.Summarise();
        Assert.Equal((0L, 2L, 3L), (summary.Injected, summary.NotInjected, summary.TooOld));
    }

    [Fact]
    public void A_new_session_starts_the_figures_again()
    {
        SayHello();
        Send(PenPhase.Down, 0.5f);

        _server.Disconnect(ByeReason.Finished);
        // Kept after the session, so that they can still be read.
        Assert.Equal(1, _delay.Summarise().Injected);
        _input.Handle(new Message.Hello(1, 0, 0, ClientKind.Web, 0, 100, 100), _world.NowMicros);

        Assert.Equal(0, _delay.Summarise().Injected);
    }

    [Fact]
    public void The_last_input_is_when_the_pen_last_did_anything_even_by_itself()
    {
        SayHello();
        Assert.Null(_server.Status.LastPenInputUs);

        Send(PenPhase.Down, 0.5f);
        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);

        // Raised by the watchdog, which finishes a click.
        _world.NowMicros += 100 * Ms;
        _input.Tick();
        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);
        _world.NowMicros += 150 * Ms;
        _input.Tick();
        var awayUs = _world.NowMicros;
        Assert.Equal(awayUs, _server.Status.LastPenInputUs);

        // A pen that is away already does nothing more.
        _world.NowMicros += 100 * Ms;
        _input.Tick();
        Send(PenPhase.Leave, 0.5f);
        _server.Disconnect(ByeReason.Finished);
        Assert.Equal(awayUs, _server.Status.LastPenInputUs);
    }

    [Fact]
    public void A_pen_that_hangs_in_Windows_counts_as_input_all_along()
    {
        SayHello();
        long? seenUs = null;
        _pen.OnApply = () =>
        {
            // A click can still come out of it, however long ago the call began.
            _world.NowMicros += 3_000 * Ms;
            seenUs = _server.Status.LastPenInputUs;
        };

        Send(PenPhase.Down, 0.5f);
        _pen.OnApply = null;

        Assert.Equal(_world.NowMicros, seenUs);
        _world.NowMicros += 5 * Ms;
        Assert.Equal(_world.NowMicros - (5 * Ms), _server.Status.LastPenInputUs);
    }

    [Fact]
    public void A_hovering_pen_and_a_failing_one_count_as_input()
    {
        SayHello();
        Send(PenPhase.Hover, 0.5f);
        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);

        _world.NowMicros += 10 * Ms;
        _pen.OnApply = () => throw new InvalidOperationException("The pen broke");
        Assert.Throws<InvalidOperationException>(() => Send(PenPhase.Hover, 0.6f));
        _pen.OnApply = null;

        Assert.Equal(_world.NowMicros, _server.Status.LastPenInputUs);
    }

    [Fact]
    public void The_question_finds_the_pen_away_and_the_stroke_does_not_go_on_after_it()
    {
        SayHello();
        Send(PenPhase.Down, 0.2f);
        PenContact? atTheQuestion = null;
        _world.OnAsk = () => atTheQuestion = _pen.States[^1].Contact;

        using var device = AskToPair();
        Assert.Equal(PenContact.OutOfRange, atTheQuestion);
        var before = _pen.States.Count;
        Send(PenPhase.Move, 0.3f);
        // A new size moves nothing either.
        SayHello(width: 50);
        Assert.Equal(before, _pen.States.Count);

        _server.AnswerPairing(_world.Question!, allow: false);
        Send(PenPhase.Move, 0.4f);
        Assert.Equal(before, _pen.States.Count);
        Send(PenPhase.Up, 0.4f);
        Send(PenPhase.Down, 0.5f, stroke: 2);
        Assert.Equal(PenContact.Contact, _pen.States[^1].Contact);
    }

    private TestClient AskToPair()
    {
        var code = _server.ShowPairingCode();
        var device = new TestClient(code.KeyId, code.Secret);
        device.Shake(_server);
        device.Send(_server, seq => new Message.DeviceName(seq, "new"));
        return device;
    }

    private void SayHello(float width = 100, float height = 100) =>
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, width, height));

    // Every known bit but the one asked about, as an app says it.
    private Message.HelloAck SayHelloAsApp(TestClient client, bool hasOwnFeel, float width = 100)
    {
        var caps = (ushort)(0x7F | (hasOwnFeel ? Message.Hello.OwnPenFeel : 0));
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, caps, width, 100));
        return client.Messages().OfType<Message.HelloAck>().Single();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void An_iPad_with_its_own_feel_is_told_the_curve_and_draws_without_it(int points)
    {
        var curve = new PressureCurve(0.2f, 0.9f, 3).WithPoints(
            [.. Enumerable.Range(1, points).Select(i => new CurvePoint(i / 8f, i / 16f))]);
        _input.Choose(new PenSettings(PenFeel.Custom, Custom: curve));

        Assert.Equal(curve, SayHelloAsApp(_client, hasOwnFeel: true).Curve);
        _pressure01 = 0.125f;
        Send(PenPhase.Down, 0.1f);
        _pressure01 = 0;
        Send(PenPhase.Move, 0.1f);

        Assert.Equal(
            [(PenContact.Contact, 128u), (PenContact.Hover, 0u)], _pen.States.Select(s => (s.Contact, s.Pressure)));
        // Again for another size, with what is chosen by then.
        _input.Choose(PenSettings.Default);
        Assert.Equal(PressureCurve.Normal, SayHelloAsApp(_client, hasOwnFeel: true, width: 50).Curve);
    }

    [Theory]
    [InlineData(PenFeel.Soft, 0f, 1f, 0.55f, 0)]
    [InlineData(PenFeel.Normal, 0f, 1f, 1f, 0)]
    [InlineData(PenFeel.Firm, 0f, 1f, 1.8f, 0)]
    [InlineData(PenFeel.Custom, 0.05f, 0.9f, 1.5f, 2)]
    public void The_curve_that_is_told_is_the_one_in_use(PenFeel feel, float start, float end, float power, int points)
    {
        // Also there, but not in use, for the first three.
        CurvePoint[] own = [new(0.06f, 0.41f), new(0.65f, 0.79f)];
        _input.Choose(new PenSettings(feel, Custom: new PressureCurve(0.05f, 0.9f, 1.5f).WithPoints(own)));

        var told = SayHelloAsApp(_client, hasOwnFeel: true).Curve!.Value;

        Assert.Equal((start, end, power), (told.Start, told.End, told.Power));
        Assert.Equal(own[..points], told.Points?.AsSpan().ToArray() ?? []);
    }

    [Fact]
    public void The_same_iPad_without_its_own_feel_comes_back_to_the_curve()
    {
        _input.Choose(new PenSettings(PenFeel.Custom, Custom: new PressureCurve(0.2f, 1, 1)));
        _ = SayHelloAsApp(_client, hasOwnFeel: true);
        using var older = new TestClient(KeyId, new byte[32]);
        _world.Activate(_server, older);

        Assert.Null(SayHelloAsApp(older, hasOwnFeel: false).Curve);

        _pressure01 = 0.125f;
        var frame = older.Seal(seq => new Message.PenFrame(
            seq, 1, (ulong)_world.NowMicros, new[] { Sample(PenPhase.Down, 0.1f, (ulong)_world.NowMicros) },
            ReadOnlyMemory<PenSample>.Empty, View));
        _server.Receive(frame, older);
        Assert.Equal(PenContact.Hover, Assert.Single(_pen.States).Contact);
    }

    private void Send(PenPhase phase, float x, ushort stroke = 1) =>
        _server.Receive(Seal(phase, x, stroke: stroke), _client);

    private PenSample Sample(PenPhase phase, float x, ulong timeUs) =>
        new(timeUs, x, 0.5f, _pressure01, float.NaN, float.NaN, float.NaN, phase, default, 0);

    private byte[] Seal(
        PenPhase phase, float x, int samples = 1, long ageUs = 0, ushort stroke = 1, byte? view = null) => _client.Seal(seq =>
    {
        var now = (ulong)_world.NowMicros;
        var real = Enumerable.Repeat(Sample(phase, x, now - (ulong)ageUs), samples).ToArray();
        return new Message.PenFrame(seq, stroke, now, real, ReadOnlyMemory<PenSample>.Empty, view ?? View);
    });

    // As the page would have been told.
    private byte View => _input.View?.Number ?? 0;

#if DEBUG
    // ADR 0016: a Pencil that lies on the glass must not keep the pictures going, whenever it was put down: only putting
    // it down is a touch. The pen doesn't follow one that Windows refuses. One that is too light to draw is a touch.
    [Theory]
    [InlineData("resting", true)]
    [InlineData("left lying", true)]
    [InlineData("refused", true)]
    [InlineData("a new stroke", false)]
    [InlineData("too light to draw", false)]
    [InlineData("two fingers on the view", true)]
    [InlineData("on another view", true)]
    public void Only_a_touch_that_the_pen_follows_keeps_mirroring_on(string touch, bool isPaused)
    {
        if (touch == "too light to draw")
        {
            _input.Choose(PenSettings.Default with { Feel = PenFeel.Custom, Custom = new PressureCurve(0.2f, 1, 1) });
            _pressure01 = 0.1f;
        }
        _server.EnableMirroring<NoPictures>(
            _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);
        // Past the first second, during which the pen is withheld.
        for (var i = 0; i < 20; i++)
            _server.Tick();
        SayHello();
        Send(PenPhase.Down, 0.1f);
        Assert.True(_server.AnswerMirroring(_server.AskToMirror()!, show: true));
        var mirroring = _server.CurrentMirroring!;
        // The iPad opens the picture connection.
        var offer = _client.Messages().OfType<Message.MirrorOffer>().Single();
        using var iPad = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
        var packet = new byte[2_000];
        Assert.True(iPad.TrySeal(
            shown[..Codec.Encode(new Message.PictureShown(0, 0), shown)], packet, out var length));
        Assert.True(mirroring.TryReceive(packet.AsSpan(0, length), this));
        _pen.Refuses = touch == "refused";
        if (touch == "left lying")
            Send(PenPhase.Down, 0.1f, stroke: 2);
        const int PauseAfter = 10 * 60;
        for (var second = 1; second <= PauseAfter; second++)
        {
            _world.NowMicros += 1_000 * Ms;
            var now = (ulong)_world.NowMicros;
            _client.Send(_server, seq => new Message.Pong(seq, now, now, now));
            _server.Tick();
            _server.SignSeen();
            Assert.Equal(
                (second, second == PauseAfter && isPaused), (second, _server.MirrorState == MirrorState.Paused));
            if (touch == "resting")
                Send(PenPhase.Move, 0.1f);
            else if (touch == "left lying")
                Send(PenPhase.Move, 0.1f, stroke: 2);
            else if (touch == "two fingers on the view")
                _client.Send(_server, seq => new Message.WantedView(seq, now, second % 2 * 0.5f, 0, 0.5f));
            else if (touch == "on another view")
                _server.Receive(Seal(PenPhase.Down, 0.1f, stroke: 2, view: (byte)(View + 1)), _client);
            else
                Send(PenPhase.Down, 0.1f, stroke: 2);
        }
    }
#endif

    private sealed class TimerClock(World world) : IClock
    {
        public long AheadUs { get; set; }

        public long NowMicros => world.NowMicros + AheadUs;
    }

    private sealed class RecordingSink : IPenSink
    {
        private int _inside;

        public List<PenState> States { get; } = [];

        public bool Overlapped { get; private set; }

        /// <summary>Runs while the pen takes a state.</summary>
        public Action? OnApply { get; set; }

        /// <summary>Takes states and says no, as Windows does.</summary>
        public bool Refuses { get; set; }

        /// <summary>Writes nothing down, so that it allocates nothing.</summary>
        public bool IsSilent { get; set; }

        public bool Apply(in PenState state)
        {
            if (IsSilent)
                return true;
            Overlapped |= Interlocked.Increment(ref _inside) != 1;
            Thread.SpinWait(200);
            States.Add(state);
            OnApply?.Invoke();
            Interlocked.Decrement(ref _inside);
            return !Refuses;
        }

        public bool Lift() => Apply(default);

        public void Dispose()
        {
        }
    }
}
