using Umbrapen.Core.Pen;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// Minutes of drawing over a bad made-up network, by a made-up clock: the pen is never down for longer than its limit
/// without a frame, no line bridges a gap or joins two strokes, nothing old is drawn, and all is well once the network is.
/// </summary>
public sealed class BadNetworkTests : IDisposable
{
    private const long Ms = RoughAgent.Ms;
    private const long StepUs = 2 * Ms;

    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly Weather Fine = new(Delay: 3, Jitter: 2);

    // How many strokes of a hundred must be drawn whole, so that a test in which nothing arrives can't pass.
    private static readonly Dictionary<string, (Weather Weather, int WholePercent)> Weathers = new()
    {
        ["fine"] = (Fine, 95),
        ["slow"] = (new Weather(Delay: 90, Jitter: 30), 90),
        ["very slow"] = (new Weather(Delay: 150, Jitter: 40), 90),
        // With the error of the clock's estimate some frames are over the 250 ms that a frame may be old.
        ["as slow as may be"] = (new Weather(Delay: 180, Jitter: 60), 40),
        ["losing one in a hundred"] = (new Weather(Delay: 8, Jitter: 5, LossPercent: 1), 1),
        ["stuttering"] = (new Weather(Delay: 5, Jitter: 5, StallEvery: 700, LongestStall: 300), 10),
        ["with gaps of seconds"] = (new Weather(Delay: 5, Jitter: 5, StallEvery: 4_000, LongestStall: 7_000), 5),
        ["losing one in five and out of order"] =
            (new Weather(Delay: 5, Jitter: 40, LossPercent: 20, IsStream: false), 0),
        ["hardly there"] = (new Weather(
            Delay: 60, Jitter: 150, LossPercent: 50, IsStream: false, StallEvery: 3_000, LongestStall: 2_000), 0),
    };

    private RoughAgent _agent = null!;
    private MadeUpWifi _wifi = null!;
    private RoughIPad _iPad = null!;

    public static TheoryData<string, int> Cases
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var weather in Weathers.Keys)
            {
                foreach (var seed in LongRun.Seeds(3))
                    data.Add(weather, seed);
            }

            return data;
        }
    }

    public void Dispose()
    {
        _iPad.Dispose();
        _agent.Dispose();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_pen_keeps_its_limits_and_draws_whole_strokes_again_afterwards(string weather, int seed)
    {
        Begin(weather, seed);

        Pass(60 * RoughAgent.Second);

        var drawing = _iPad.Drawing;
        Assert.True(drawing.Drawn > 100, $"Only {drawing.Drawn} samples were drawn, so little was tested");
        var least = drawing.StrokesBegun * Weathers[weather].WholePercent / 100;
        Assert.True(drawing.Whole >= least, $"{drawing.Whole} of {drawing.StrokesBegun} strokes were drawn whole");
        // Where nothing arrives for longer than the limit now and then, the watchdog had something to do.
        if (Weathers[weather].Weather is { LongestStall: > 200 } or { LossPercent: > 0, IsStream: true })
            Assert.True(drawing.Gaps > 0, "The pen was never raised in a gap");
        AssertAllIsWellAgain();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void After_a_lock_or_a_pause_no_stroke_goes_on(string weather, int seed)
    {
        var random = Begin(weather, seed);

        var (pausedWhileDown, lockedWhileDown) = (0, 0);
        for (var i = 0; i < 25; i++)
        {
            Pass(random.Next(300, 3_000) * Ms);
            // Mostly in the middle of a stroke. On the worst network that takes a while.
            for (var waits = random.Next(5) == 0 ? 0 : 5_000; waits > 0 && !_agent.Paper.Touches; waits--)
                Pass(StepUs);
            var isDown = _agent.Paper.Touches;
            if (i % 3 == 0)
            {
                pausedWhileDown += isDown ? 1 : 0;
                _agent.Server.Pause();
                Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact);
                var calls = _agent.Paper.Calls;
                Pass(random.Next(1_000) * Ms);
                Assert.Equal(calls, _agent.Paper.Calls);
                _iPad.Drawing.SessionEnded();
                _agent.Server.Resume();
                continue;
            }

            lockedWhileDown += isDown ? 1 : 0;
            _agent.Server.SessionChanged();
            Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact);
            _iPad.Drawing.Interrupted();
            var before = _agent.Paper.Calls;
            // The desktop must stay open for a second first.
            Pass(890 * Ms);
            Assert.Equal(before, _agent.Paper.Calls);
        }

        Assert.True(
            pausedWhileDown > 0 && lockedWhileDown > 0,
            $"The pen was down at {pausedWhileDown} pauses and {lockedWhileDown} locks");
        AssertAllIsWellAgain();
    }

    private Random Begin(string weather, int seed)
    {
        var random = new Random(seed);
        _agent = new RoughAgent(new PenRegion(0, 0, RoughIPad.Numbers, RoughIPad.Numbers));
        _wifi = new MadeUpWifi(_agent, random) { Weather = Fine };
        // Its clock is days ahead, or began later than the PC's.
        _iPad = new RoughIPad(_agent, _wifi, random, Id, random.NextInt64(-900 * RoughAgent.Second, 1L << 50));
        Pass(RoughAgent.Second);
        Assert.True(_iPad.IsReady);
        _wifi.Weather = Weathers[weather].Weather;
        return random;
    }

    private void Pass(long us)
    {
        for (var left = us; left > 0; left -= StepUs)
        {
            _agent.Step(StepUs);
            _wifi.Deliver();
            _iPad.Step();
            _iPad.Drawing.Look();
        }

        Assert.Null(_iPad.Drawing.Mistake);
        Assert.Null(_agent.Paper.Mistake);
    }

    private void AssertAllIsWellAgain()
    {
        _wifi.Weather = Fine;
        _iPad.Draws = false;
        // The longest that a client needs to notice a lost connection and make another, and what was on its way.
        Pass(20 * RoughAgent.Second);
        Assert.True(_iPad.IsReady);
        Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact);

        // The first one may be lost: on it the PC finds that the iPad never heard of its view.
        for (var strokes = 0; strokes < 2; strokes++)
        {
            _iPad.Draws = true;
            while (!_iPad.IsStrokeUnderWay)
                Pass(StepUs);
            _iPad.Draws = false;
            while (_iPad.IsStrokeUnderWay)
                Pass(StepUs);
            Pass(20 * Ms);
        }

        Assert.Equal(_iPad.Drawing.NewestLength, _iPad.Drawing.DrawnOfNewest);
        Assert.False(_agent.Paper.Touches);
    }
}
