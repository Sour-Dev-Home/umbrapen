using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>An iPad that applies its own pen feel: the PC's curve isn't put on top (ADR 0017).</summary>
public sealed class OwnFeelFollowerTests : IDisposable
{
    private const long Now = 50_000_000;

    // The least that the app sends for a touch that draws.
    private const float Lightest = 1f / 8192;

    // Hovers up to a fifth of the pressure, so it would show in every test here.
    private static readonly PenSettings FromAFifth = new(PenFeel.Custom, Custom: new PressureCurve(0.2f, 0.9f, 3));

    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private uint _seq = 100;

    public OwnFeelFollowerTests()
    {
        _follower = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000));
        _follower.Choose(FromAFifth);
        _follower.SetSurface(1, 100, 100, hasOwnFeel: true);
    }

    public void Dispose() => _pen.Dispose();

    [Fact]
    public void The_pressure_reaches_Windows_as_it_came()
    {
        foreach (var (x, pressure) in new[] { (0.1f, 0.125f), (0.2f, 0.25f), (0.3f, 0.5f), (0.4f, 1f) })
            Frame(1, x == 0.1f ? PenPhase.Down : PenPhase.Move, x, pressure);

        Assert.Equal(["touch 100 128", "touch 200 256", "touch 300 512", "touch 400 1024"], _pen.Log);
    }

    [Theory]
    [InlineData(float.Epsilon)]
    [InlineData(Lightest)]
    [InlineData(1f / 2048)]
    public void The_smallest_pressure_above_0_touches_with_one_of_1024(float pressure)
    {
        Frame(1, PenPhase.Down, 0.1f, pressure);

        Assert.Equal(["touch 100 1"], _pen.Log);
    }

    [Fact]
    public void Without_pressure_the_pen_hovers_and_touches_again_in_the_same_stroke()
    {
        foreach (var (x, pressure) in new[] { (0.1f, 0f), (0.2f, 0.5f), (0.3f, 0f), (0.4f, 0f), (0.5f, Lightest) })
            Frame(1, x == 0.1f ? PenPhase.Down : PenPhase.Move, x, pressure);
        Assert.True(_follower.IsStrokeOpen(Now));
        Frame(1, PenPhase.Up, 0.5f, 0);

        // As below the curve's start: the contact ends where it last drew.
        Assert.Equal(["hover 100", "touch 200 512", "hover 200", "hover 400", "touch 500 1", "hover 500"], _pen.Log);
        Assert.False(_follower.IsStrokeOpen(Now));
    }

    [Fact]
    public void A_first_sample_without_pressure_already_decides_the_tool()
    {
        _follower.Apply(
            Make(1, Sample(PenPhase.Down, 0.1f, 0) with { Traits = SampleTraits.Eraser }, Sample(PenPhase.Move, 0.2f, 0.5f)),
            Now);

        Assert.Equal(["hover 100", "touch 200 512"], _pen.Log);
        Assert.All(_pen.States, s => Assert.Equal(PenButtons.Eraser, s.Buttons));
    }

    [Fact]
    public void The_watchdog_treats_it_as_any_stroke()
    {
        Frame(1, PenPhase.Down, 0.1f, 0.5f);
        _follower.Tick(Now + 99_999);
        Assert.Equal(PenContact.Contact, _pen.Last.Contact);
        _follower.Tick(Now + 100_000);
        Assert.Equal(PenContact.Hover, _pen.Last.Contact);

        Frame(2, PenPhase.Down, 0.1f, 0);
        _follower.Tick(Now + 249_999);
        Assert.True(_follower.IsStrokeOpen(Now + 249_999));
        _follower.Tick(Now + 250_000);
        Assert.False(_follower.IsStrokeOpen(Now + 250_000));

        Assert.Equal(["touch 100 512", "hover 100", "hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void Too_light_to_draw_is_no_lost_stroke()
    {
        var lost = new List<StrokeLoss>();
        _follower.Watch = new StrokeWatch((why, _) => lost.Add(why), _ => { });

        Frame(1, PenPhase.Down, 0.1f, 0);
        Frame(1, PenPhase.Up, 0.1f, 0);
        // The pen refuses nothing that it wasn't given.
        Frame(2, PenPhase.Down, 0.1f, Lightest);
        Frame(2, PenPhase.Up, 0.1f, 0);
        _follower.Tick(Now + 1_000_000);

        Assert.Empty(lost);
        Assert.Equal(["hover 100", "touch 100 1", "hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void A_touch_that_Windows_refused_is_lost_also_where_the_curve_would_hover()
    {
        var lost = new List<StrokeLoss>();
        _follower.Watch = new StrokeWatch((why, _) => lost.Add(why), _ => { });
        _pen.Refuses = true;

        Frame(1, PenPhase.Down, 0.1f, 0.1f);
        Frame(1, PenPhase.Up, 0.1f, 0);

        Assert.Equal([StrokeLoss.WindowsRefused], lost);
    }

    [Fact]
    public void The_next_session_without_its_own_feel_gets_the_curve_again()
    {
        Frame(1, PenPhase.Down, 0.1f, 0.2f);
        _follower.End();
        _follower.SetSurface(1, 100, 100);
        Frame(1, PenPhase.Down, 0.1f, 0.2f);
        Frame(1, PenPhase.Move, 0.2f, 0.9f);

        Assert.Equal(["touch 100 205", "away", "hover 100", "touch 200 1024"], _pen.Log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_first_size_of_a_session_decides(bool hasOwnFeel)
    {
        _follower.End();
        _follower.SetSurface(5, 100, 100, hasOwnFeel);
        _follower.SetSurface(6, 50, 50, !hasOwnFeel);

        Frame(1, PenPhase.Down, 0.1f, 0.2f);

        Assert.Equal([hasOwnFeel ? "touch 100 205" : "hover 100"], _pen.Log);
    }

    [Fact]
    public void The_users_curve_is_there_for_such_an_iPad_only()
    {
        Assert.Equal(FromAFifth.Curve, _follower.CurveForClient);
        // Also one that no stroke has taken up yet.
        _follower.Choose(new PenSettings(PenFeel.Firm));
        Assert.Equal(PressureCurve.Firm, _follower.CurveForClient);

        _follower.End();
        Assert.Null(_follower.CurveForClient);
        _follower.SetSurface(1, 100, 100);
        Assert.Null(_follower.CurveForClient);
    }

    [Fact]
    public void A_sample_allocates_nothing()
    {
        // Far enough apart for the rate limit, which would drop the frames of a later round.
        static long At(int round) => Now + (round * 1_000_000L);
        var quiet = new StrokeFollower(new SilentSink(), new PenRegion(0, 0, 1000, 1000));
        quiet.SetSurface(1, 100, 100, hasOwnFeel: true);

        var rounds = Allocations.AssertNone(round =>
        {
            Message.PenFrame[] frames =
            [
                .. Enumerable.Range(0, 200).Select(i => Make((ushort)round, Sample(
                    i == 0 ? PenPhase.Down : PenPhase.Move, 0.1f, i % 2 == 0 ? 0 : 0.6f))),
            ];
            return () =>
            {
                foreach (var frame in frames)
                    quiet.Apply(frame, At(round));
            };
        });

        Assert.Equal(At(rounds - 1), quiet.LastContactUs);
    }

    private sealed class SilentSink : IPenSink
    {
        public bool Apply(in PenState state) => true;

        public bool Lift() => true;

        public void Dispose()
        {
        }
    }

    private static PenSample Sample(PenPhase phase, float x, float pressure) =>
        new(0, x, 0.5f, pressure, MathF.PI / 2, 0, float.NaN, phase, SampleTraits.None, 0);

    private Message.PenFrame Make(ushort stroke, params PenSample[] samples) =>
        new(_seq++, stroke, 0, samples, ReadOnlyMemory<PenSample>.Empty, _follower.View?.Number ?? 0);

    private void Frame(ushort stroke, PenPhase phase, float x, float pressure)
    {
        _follower.Tick(Now);
        _follower.Apply(Make(stroke, Sample(phase, x, pressure)), Now);
    }
}
