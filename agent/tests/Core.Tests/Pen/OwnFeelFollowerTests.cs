using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>
/// How hard the Pencil presses, as it reaches the pen. The PC changes nothing about it. An iPad that applies its own pen
/// feel says "too light to draw" with 0 (ADR 0017).
/// </summary>
public sealed class OwnFeelFollowerTests : IDisposable
{
    private const long Now = 50_000_000;

    // The least that the app sends for a touch that draws.
    private const float Lightest = 1f / 8192;

    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private uint _seq = 100;

    public OwnFeelFollowerTests()
    {
        _follower = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000));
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

        // The contact ends where it last drew.
        Assert.Equal(["hover 100", "touch 200 512", "hover 200", "hover 400", "touch 500 1", "hover 500"], _pen.Log);
        Assert.False(_follower.IsStrokeOpen(Now));
    }

    [Theory]
    [InlineData(PenPhase.Up)]
    [InlineData(PenPhase.Cancel)]
    public void A_stroke_that_never_pressed_hard_enough_ends_without_a_touch(PenPhase end)
    {
        Frame(1, PenPhase.Down, 0.1f, 0);
        Assert.True(_follower.IsStrokeOpen(Now));
        Frame(1, end, 0.1f, 0);

        Assert.False(_follower.IsStrokeOpen(Now));
        // Ended for good: what comes late for it doesn't draw.
        Frame(1, PenPhase.Move, 0.2f, 0.9f);
        Assert.Equal(["hover 100"], _pen.Log);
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
    public void The_sample_that_becomes_too_light_to_draw_is_still_a_touch()
    {
        Frame(1, PenPhase.Down, 0.1f, 0.6f);
        var before = _follower.LastContactUs;

        _follower.Apply(Make(1, Sample(PenPhase.Move, 0.1f, 0)), Now + 1_000);

        Assert.Equal(before + 1_000, _follower.LastContactUs);
    }

    [Fact]
    public void An_interrupted_light_touch_does_not_draw_when_it_is_pressed_harder()
    {
        Frame(1, PenPhase.Down, 0.1f, 0);

        _follower.Interrupt();
        Frame(1, PenPhase.Move, 0.2f, 0.9f);

        Assert.Equal(["hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void A_raise_for_a_light_touch_that_fails_is_made_good_and_no_contact_stays()
    {
        Frame(1, PenPhase.Down, 0.1f, 0.5f);
        _pen.FailsToHover = true;
        Assert.Throws<InvalidOperationException>(() => Frame(1, PenPhase.Move, 0.1f, 0));
        _pen.FailsToHover = false;

        _follower.Tick(Now + 10_000);

        Assert.Equal(["touch 100 512", "hover 100"], _pen.Log);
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
    public void The_next_session_without_its_own_feel_touches_also_without_pressure()
    {
        Frame(1, PenPhase.Down, 0.1f, 0);
        _follower.End();
        _follower.SetSurface(1, 100, 100);
        Frame(1, PenPhase.Down, 0.1f, 0);
        Frame(1, PenPhase.Move, 0.2f, float.Epsilon);
        Frame(1, PenPhase.Move, 0.3f, 0.5f);

        Assert.Equal(["hover 100", "away", "touch 100 0", "touch 200 1", "touch 300 512"], _pen.Log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_first_size_of_a_session_decides(bool hasOwnFeel)
    {
        _follower.End();
        _follower.SetSurface(5, 100, 100, hasOwnFeel);
        _follower.SetSurface(6, 50, 50, !hasOwnFeel);

        Frame(1, PenPhase.Down, 0.1f, 0);

        Assert.Equal([hasOwnFeel ? "hover 100" : "touch 100 0"], _pen.Log);
    }

    [Fact]
    public void How_hard_the_Pencil_presses_can_be_read_while_it_touches_only()
    {
        Assert.Null(_follower.Pressing01);

        // Also where it doesn't draw.
        Frame(1, PenPhase.Down, 0.1f, 0);
        Assert.Equal(0f, _follower.Pressing01);
        Frame(1, PenPhase.Move, 0.1f, 0.6f);
        Assert.Equal(0.6f, _follower.Pressing01);
        Frame(1, PenPhase.Move, 0.1f, 0.05f);
        Assert.Equal(0.05f, _follower.Pressing01);
    }

    [Theory]
    [InlineData("up", 0.6f)]
    [InlineData("up", 0f)]
    [InlineData("hover", 0.6f)]
    [InlineData("leave", 0.6f)]
    [InlineData("silence", 0.6f)]
    [InlineData("silence", 0f)]
    [InlineData("interrupt", 0.6f)]
    [InlineData("interrupted move", 0.6f)]
    [InlineData("end", 0.6f)]
    [InlineData("end", 0f)]
    public void Once_the_Pencil_is_gone_nothing_can_be_read(string how, float pressure)
    {
        Frame(1, PenPhase.Down, 0.1f, pressure);
        Assert.NotNull(_follower.Pressing01);

        switch (how)
        {
            case "up":
                Frame(1, PenPhase.Up, 0.1f, 0);
                break;
            case "hover":
                Frame(1, PenPhase.Hover, 0.1f, 0);
                break;
            case "leave":
                Frame(1, PenPhase.Leave, 0.1f, 0);
                break;
            case "silence":
                _follower.Tick(Now + 100_000);
                break;
            case "end":
                _follower.End();
                break;
            default:
                _follower.Interrupt();
                if (how == "interrupted move")
                    Frame(1, PenPhase.Move, 0.1f, pressure);
                break;
        }

        Assert.Null(_follower.Pressing01);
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

        // The frames were followed, so it is their way that allocates nothing.
        Assert.Equal(At(rounds - 1), quiet.LastContactUs);
    }

    private sealed class SilentSink : IPenSink
    {
        public bool Apply(in PenState state) => true;

        public bool Lift() => true;

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
        }
    }

    private static PenSample Sample(PenPhase phase, float x, float pressure) =>
        new(0, x, 0.5f, pressure, MathF.PI / 2, 0, float.NaN, phase, SampleTraits.None, 0);

    private Message.PenFrame Make(ushort stroke, params PenSample[] samples) =>
        new(_seq++, stroke, 0, samples, ReadOnlyMemory<PenSample>.Empty, _follower.View?.Number ?? 0);

    // The agent ticks far more often than frames arrive, so the page knows the view by then.
    private void Frame(ushort stroke, PenPhase phase, float x, float pressure)
    {
        _follower.Tick(Now);
        _follower.Apply(Make(stroke, Sample(phase, x, pressure)), Now);
    }
}
