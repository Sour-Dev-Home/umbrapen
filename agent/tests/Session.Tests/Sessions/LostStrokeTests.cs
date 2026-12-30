#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>The strokes that are lost before the pen, or by a pen that breaks (<c>--log-lost-strokes</c>).</summary>
public sealed class LostStrokeTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] KeyId = new byte[16];

    private readonly List<string> _told = [];
    private readonly World _world = new();
    private readonly BrokenPen _pen = new();
    private readonly PenInput _input;
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]);
    private readonly StrokeWatch _watch;

    public LostStrokeTests()
    {
        _watch = new StrokeWatch((loss, part) => _told.Add($"{loss} {part}"), count => _told.Add($"fine {count}"));
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
        _input = new PenInput(_pen, new PenRegion(0, 0, 1000, 1000), _world) { Watch = _watch };
        _server = new SessionServer(_world, _input, _world, _world, _world) { Watch = _watch };
    }

    public void Dispose()
    {
        _pen.IsBroken = false;
        _server.Dispose();
        _client.Dispose();
    }

    [Fact]
    public void A_fine_stroke_writes_nothing_until_the_session_ends()
    {
        Connect();
        Stroke(1);
        Assert.Empty(_told);

        _server.Pause();

        Assert.Equal(["fine 1"], _told);
    }

    [Theory]
    [InlineData(251, "TooOld All")]
    [InlineData(-251, "ClockWrong All")]
    public void A_stroke_of_another_time_is_lost(long ageMs, string told)
    {
        Connect();

        Stroke(1, ageMs);

        Assert.Equal([told], _told);
    }

    [Fact]
    public void A_stroke_before_the_iPads_clock_is_known_is_lost()
    {
        _client.Shake(_server);
        _client.Send(_server, seq => new Message.Ping(seq, 1));
        SayHello();

        Stroke(1);

        Assert.Equal(["ClockUnknown All"], _told);
    }

    [Fact]
    public void A_stroke_while_the_pen_waits_is_lost()
    {
        Connect();
        _world.IsOpen = false;
        _server.Tick();

        Stroke(1);

        Assert.Equal(["PenWaits All"], _told);
    }

    [Fact]
    public void A_stroke_while_mirroring_is_paused_is_lost()
    {
        using var iPad = new MirroredIPad();
        iPad.Pen.Watch = iPad.Server.Watch = _watch;
        iPad.Reach(MirrorState.Paused);

        iPad.Stroke();

        Assert.Equal(["MirroringWaits All"], _told);
    }

    [Fact]
    public void A_stroke_that_the_pen_broke_on_is_lost()
    {
        Connect();
        _pen.IsBroken = true;
        Assert.Throws<InvalidOperationException>(() => Send(1, PenPhase.Down));
        _pen.IsBroken = false;
        Send(1, PenPhase.Up);

        Assert.Equal(["WindowsRefused All"], _told);
    }

    private void Connect()
    {
        _world.Activate(_server, _client);
        SayHello();
    }

    private void SayHello() =>
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 100));

    private void Stroke(ushort stroke, long ageMs = 0)
    {
        Send(stroke, PenPhase.Down, ageMs);
        Send(stroke, PenPhase.Move, ageMs);
        Send(stroke, PenPhase.Up, ageMs);
    }

    private void Send(ushort stroke, PenPhase phase, long ageMs = 0) => _client.Send(_server, seq =>
    {
        var at = (ulong)(_world.NowMicros - (ageMs * Ms));
        var sample = new PenSample(at, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        return new Message.PenFrame(
            seq, stroke, at, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, _input.View?.Number ?? 0);
    });

    private sealed class BrokenPen : IPenSink
    {
        public bool IsBroken { get; set; }

        public bool Apply(in PenState state) =>
            IsBroken ? throw new InvalidOperationException("The pen broke") : true;

        public bool Lift() => Apply(default);

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
        }
    }
}
#endif
