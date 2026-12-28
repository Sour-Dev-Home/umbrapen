using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>
/// Random strokes against a follower without a clock, which never lets a touch wait: the same as before the wait came.
/// </summary>
public sealed class HeldTouchFollowerTests
{
    private const long Ms = 1_000;
    private const long LeadUs = 16 * Ms;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Quick_strokes_and_near_ones_are_exactly_as_before(int seed)
    {
        var random = new Random(seed);
        using var pair = new Pair();
        var (x, strokes) = (0.5f, 0);
        while (strokes < 300)
        {
            // Quick ones begin anywhere; after a longer pause the next begins beside the last.
            var isQuick = random.Next(2) == 0;
            pair.Pass(isQuick ? random.Next(0, 190) : random.Next(200, 950));
            x = isQuick ? random.NextSingle() : Math.Clamp(x + ((random.NextSingle() - 0.5f) * 0.09f), 0, 1);
            pair.Stroke((ushort)++strokes, x, random);
            Assert.Null(pair.Waiting.HeldUntilUs);
        }

        Assert.Equal(pair.Before.Log, pair.Now.Log);
        Assert.True(pair.Now.Log.Count > 600);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Wherever_strokes_begin_every_touch_and_lift_arrives_in_order_and_soon(int seed)
    {
        var random = new Random(seed);
        using var pair = new Pair();
        var waited = 0;
        for (ushort stroke = 1; stroke <= 300; stroke++)
        {
            pair.Pass(random.Next(0, 1_500));
            waited += pair.Stroke(stroke, random.NextSingle(), random);
        }

        // A touch may wait for 16 ms, and then its lift for as long.
        pair.Pass(40);

        Assert.Equal(Touches(pair.Before), Touches(pair.Now));
        // Or the test proves nothing.
        Assert.InRange(waited, 100, 299);
    }

    // Without what only hovers: the wait adds a hover before a touch, and nothing else.
    private static List<string> Touches(RecordingSink pen)
    {
        List<string> touches = [];
        var isDown = false;
        foreach (var line in pen.Log)
        {
            var touches1 = line.StartsWith("touch", StringComparison.Ordinal);
            if (touches1)
                touches.Add(line);
            else if (isDown)
                touches.Add("up");
            isDown = touches1;
        }

        return touches;
    }

    /// <summary>The same frames for both followers.</summary>
    private sealed class Pair : IClock, IDisposable
    {
        private readonly StrokeFollower _before;
        private uint _seq = 10;

        public Pair()
        {
            _before = new StrokeFollower(Before, new PenRegion(0, 0, 1000, 1000));
            Waiting = new StrokeFollower(Now, new PenRegion(0, 0, 1000, 1000), this);
            _before.SetSurface(1, 100, 100);
            Waiting.SetSurface(1, 100, 100);
        }

        public RecordingSink Before { get; } = new();

        public RecordingSink Now { get; } = new();

        public StrokeFollower Waiting { get; }

        public long NowMicros { get; private set; } = 50_000 * Ms;

        public void Dispose()
        {
            Before.Dispose();
            Now.Dispose();
        }

        /// <summary>Time passes, with a tick every 2 ms.</summary>
        public void Pass(int ms)
        {
            for (var left = ms; left > 0; left -= 2)
            {
                NowMicros += Math.Min(left, 2) * Ms;
                _before.Tick(NowMicros);
                Waiting.Tick(NowMicros);
                if (Waiting.HeldUntilUs is { } untilUs)
                    Assert.InRange(untilUs - NowMicros, 1, LeadUs);
            }
        }

        /// <returns>1 when its touch waited.</returns>
        public int Stroke(ushort stroke, float x, Random random)
        {
            Send(stroke, PenPhase.Down, x, random);
            var waited = Waiting.HeldUntilUs is null ? 0 : 1;
            for (var i = random.Next(0, 12); i > 0; i--)
            {
                Pass(random.Next(0, 12));
                Send(stroke, PenPhase.Move, x, random);
            }

            Pass(random.Next(0, 12));
            // The end comes three times.
            for (var i = 0; i < 3; i++)
                Send(stroke, PenPhase.Up, x, random);
            return waited;
        }

        private void Send(ushort stroke, PenPhase phase, float x, Random random)
        {
            var pressure01 = phase == PenPhase.Up ? 0 : 0.01f + (random.NextSingle() * 0.9f);
            var sample = new PenSample(
                (ulong)NowMicros, x, 0.5f, pressure01, 1, 1, float.NaN, phase, SampleTraits.None, 0);
            var frame = new Message.PenFrame(
                _seq++, stroke, 0, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, Waiting.View!.Number);
            _before.Apply(frame, NowMicros);
            Waiting.Apply(frame, NowMicros);
        }
    }
}
