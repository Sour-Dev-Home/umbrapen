using System.Diagnostics;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>A stroke's whole way, from the client's encrypted packets to the pen.</summary>
public sealed class PenInputTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] KeyId = new byte[16];

    private readonly World _world = new();
    private readonly RecordingSink _pen = new();
    private readonly TimerClock _timerClock;
    private readonly PenInput _input;
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]);

    public PenInputTests()
    {
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
        _timerClock = new TimerClock(_world);
        _input = new PenInput(_pen, new PenRegion(0, 0, 1000, 1000), _timerClock);
        _server = new SessionServer(_world, _input, _world, _world);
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

        Assert.Equal((0, 500), (_pen.States[0].X, _pen.States[0].Y));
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

    private void SayHello(float width = 100, float height = 100) =>
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, width, height));

    private void Send(PenPhase phase, float x) => _server.Receive(Seal(phase, x), _client);

    private byte[] Seal(PenPhase phase, float x, int samples = 1) => _client.Seal(seq =>
    {
        var now = (ulong)_world.NowMicros;
        var sample = new PenSample(now, x, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        var real = Enumerable.Repeat(sample, samples).ToArray();
        return new Message.PenFrame(seq, 1, now, real, ReadOnlyMemory<PenSample>.Empty);
    });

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

        public void Apply(in PenState state)
        {
            Overlapped |= Interlocked.Increment(ref _inside) != 1;
            Thread.SpinWait(200);
            States.Add(state);
            Interlocked.Decrement(ref _inside);
        }

        public void Lift() => Apply(default);

        public void Dispose()
        {
        }
    }
}
