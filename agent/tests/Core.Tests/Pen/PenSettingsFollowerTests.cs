using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>What the user chose reaches the pen between strokes only.</summary>
public sealed class PenSettingsFollowerTests : IDisposable
{
    private const long Now = 50_000_000;

    private static readonly PenSettings Firm = new(PenFeel.Firm);

    // Draws from a fifth of the pressure on, and is straight: 0.6 gives half.
    private static readonly PenSettings FromAFifth = new(PenFeel.Custom, Custom: new PressureCurve(0.2f, 1, 1));

    private readonly RecordingSink _pen = new();
    private readonly StrokeFollower _follower;
    private uint _seq = 100;

    public PenSettingsFollowerTests()
    {
        _follower = new StrokeFollower(_pen, new PenRegion(0, 0, 1000, 1000));
        _follower.SetSurface(1, 100, 100);
    }

    public void Dispose() => _pen.Dispose();

    [Fact]
    public void A_change_in_the_middle_of_a_stroke_waits_for_the_next_one()
    {
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.Choose(Firm);
        Frame(1, PenPhase.Move, 0.4f, 0.5f);
        Frame(1, PenPhase.Up, 0.4f, 0.5f);
        Frame(2, PenPhase.Down, 0.4f, 0.5f);

        // 512 is half the pressure, and 294 is half the pressure on the firm curve.
        Assert.Equal(["touch 200 512", "touch 400 512", "hover 400", "touch 400 294"], _pen.Log);
    }

    [Fact]
    public void A_stroke_that_the_watchdog_raised_goes_on_as_it_began()
    {
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.Choose(Firm);
        _follower.Tick(Now + 100_000);
        Frame(1, PenPhase.Move, 0.4f, 0.5f);

        Assert.Equal(["touch 200 512", "hover 200", "touch 400 512"], _pen.Log);
    }

    [Fact]
    public void The_rest_of_an_interrupted_stroke_draws_nothing_with_the_new_choice()
    {
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.Interrupt();
        _follower.Choose(Firm);
        Frame(1, PenPhase.Move, 0.4f, 0.5f);
        Frame(1, PenPhase.Hover, 0.4f, 0.5f);
        Frame(2, PenPhase.Down, 0.4f, 0.5f);

        Assert.Equal(["touch 200 512", "away", "hover 400", "touch 400 294"], _pen.Log);
    }

    [Fact]
    public void A_new_surface_in_the_middle_of_a_stroke_keeps_the_old_choice()
    {
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.Choose(Firm);
        _follower.SetSurface(2, 200, 200);
        Frame(1, PenPhase.Move, 0.4f, 0.5f);

        Assert.Equal("touch 400 512", _pen.Log[^1]);
    }

    [Fact]
    public void Hovering_after_a_stroke_has_the_new_choice()
    {
        _follower.ShowView(new Message.WantedView(1, 0, 0.5f, 0.5f, 0.5f), Now);
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        // Without a finger that may move it, the view is the start: all of the monitor here.
        _follower.Choose(Firm);
        // In the same frame it is still the old view, which the page showed when it sent that.
        _follower.Apply(Make(1, Sample(PenPhase.Up, 0.2f, 0.5f), Sample(PenPhase.Hover, 0.4f, 0.5f)), Now);
        Frame(1, PenPhase.Hover, 0.4f, 0.5f);

        Assert.Equal(["touch 600 512", "hover 600", "hover 700", "hover 400"], _pen.Log);
    }

    [Fact]
    public void A_choice_made_before_the_first_stroke_holds_after_a_new_session()
    {
        _follower.Choose(Firm);
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.End();
        _follower.SetSurface(1, 100, 100);
        Frame(1, PenPhase.Down, 0.2f, 0.5f);

        Assert.Equal(["touch 200 294", "away", "touch 200 294"], _pen.Log);
    }

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Normal)]
    [InlineData(PenFeel.Firm)]
    public void A_touching_pen_with_pressure_never_gets_none(PenFeel feel)
    {
        _follower.Choose(new PenSettings(feel));
        ushort stroke = 1;
        foreach (var pressure in new[] { float.Epsilon, 0.0001f, 0.001f, 0.01f })
            _follower.Apply(Make(stroke++, Sample(PenPhase.Down, 0.2f, pressure)), Now);

        var touches = _pen.Log.Where(l => l.StartsWith("touch", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, touches.Count);
        Assert.DoesNotContain(touches, l => l.EndsWith(" 0", StringComparison.Ordinal));
    }

    [Fact]
    public void A_touching_pen_without_pressure_still_has_none()
    {
        Frame(1, PenPhase.Down, 0.2f, 0);

        Assert.Equal(["touch 200 0"], _pen.Log);
    }

    [Fact]
    public void Below_the_start_the_pen_hovers_and_it_draws_only_while_pressed_harder()
    {
        _follower.Choose(FromAFifth);

        foreach (var (x, pressure) in new[] { (0.1f, 0.1f), (0.2f, 0.2f), (0.3f, 0.6f), (0.4f, 0.1f), (0.5f, 0.1f), (0.6f, 0.6f) })
            Frame(1, x == 0.1f ? PenPhase.Down : PenPhase.Move, x, pressure);
        Frame(1, PenPhase.Up, 0.6f, 0);

        // The contact ends where it last drew, and the pen follows from the next sample on.
        Assert.Equal(
            ["hover 100", "hover 200", "touch 300 512", "hover 300", "hover 500", "touch 600 512", "hover 600"],
            _pen.Log);
        Assert.All(_pen.States.Where(s => s.Contact == PenContact.Hover), s => Assert.Equal(0u, s.Pressure));
    }

    [Fact]
    public void Just_above_the_start_a_touch_never_has_no_pressure()
    {
        _follower.Choose(FromAFifth with { Custom = new PressureCurve(0.2f, 1, PressureCurve.MaxPower) });

        Frame(1, PenPhase.Down, 0.1f, MathF.BitIncrement(0.2f));
        Frame(2, PenPhase.Down, 0.1f, 0.21f);

        Assert.Equal(["touch 100 1", "hover 100", "touch 100 1"], _pen.Log);
    }

    [Theory]
    [InlineData(PenPhase.Up)]
    [InlineData(PenPhase.Cancel)]
    public void A_stroke_that_never_pressed_hard_enough_ends_without_a_touch(PenPhase end)
    {
        _follower.Choose(FromAFifth);

        Frame(1, PenPhase.Down, 0.1f, 0.1f);
        Assert.True(_follower.IsStrokeOpen(Now));
        Frame(1, end, 0.1f, 0);

        Assert.False(_follower.IsStrokeOpen(Now));
        // Ended for good: what comes late for it doesn't draw.
        Frame(1, PenPhase.Move, 0.2f, 0.9f);
        Assert.Equal(["hover 100"], _pen.Log);
    }

    [Fact]
    public void A_light_touch_counts_as_an_open_stroke_for_taps_and_leaves_with_the_watchdog()
    {
        _follower.Choose(FromAFifth);
        Frame(1, PenPhase.Down, 0.1f, 0.6f);
        Frame(1, PenPhase.Move, 0.1f, 0.1f);
        Assert.Equal(PenContact.Hover, _pen.Last.Contact);

        _follower.Tick(Now + 249_999);
        Assert.True(_follower.IsStrokeOpen(Now + 249_999));
        _follower.Tick(Now + 250_000);

        Assert.False(_follower.IsStrokeOpen(Now + 250_000));
        Assert.Equal(["touch 100 512", "hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void The_sample_that_becomes_too_light_to_draw_is_still_a_touch()
    {
        _follower.Choose(FromAFifth);
        Frame(1, PenPhase.Down, 0.1f, 0.6f);
        var before = _follower.LastContactUs;

        _follower.Apply(Make(1, Sample(PenPhase.Move, 0.1f, 0.1f)), Now + 1_000);

        Assert.Equal(before + 1_000, _follower.LastContactUs);
    }

    [Fact]
    public void An_interrupted_light_touch_does_not_draw_when_it_is_pressed_harder()
    {
        _follower.Choose(FromAFifth);
        Frame(1, PenPhase.Down, 0.1f, 0.1f);

        _follower.Interrupt();
        Frame(1, PenPhase.Move, 0.2f, 0.9f);

        Assert.Equal(["hover 100", "away"], _pen.Log);
    }

    [Fact]
    public void A_raise_at_the_start_that_fails_is_made_good_and_no_contact_stays()
    {
        _follower.Choose(FromAFifth);
        Frame(1, PenPhase.Down, 0.1f, 0.6f);
        _pen.FailsToHover = true;
        Assert.Throws<InvalidOperationException>(() => Frame(1, PenPhase.Move, 0.1f, 0.1f));
        _pen.FailsToHover = false;

        _follower.Tick(Now + 10_000);

        Assert.Equal(["touch 100 512", "hover 100"], _pen.Log);
    }

    [Fact]
    public void A_light_start_already_decides_the_tool()
    {
        _follower.Choose(FromAFifth);
        _follower.Apply(
            Make(1, Sample(PenPhase.Down, 0.1f, 0.1f) with { Traits = SampleTraits.Eraser }, Sample(PenPhase.Move, 0.2f, 0.6f)),
            Now);

        Assert.Equal(["hover 100", "touch 200 512"], _pen.Log);
        Assert.All(_pen.States, s => Assert.Equal(PenButtons.Eraser, s.Buttons));
    }

    [Fact]
    public void How_hard_the_Pencil_presses_can_be_read_while_it_touches_only()
    {
        _follower.Choose(FromAFifth);
        Assert.Null(_follower.Pressing01);

        // The Pencil's own pressure, also where it doesn't draw.
        Frame(1, PenPhase.Down, 0.1f, 0.1f);
        Assert.Equal(0.1f, _follower.Pressing01);
        Frame(1, PenPhase.Move, 0.1f, 0.6f);
        Assert.Equal(0.6f, _follower.Pressing01);
        Frame(1, PenPhase.Move, 0.1f, 0.05f);
        Assert.Equal(0.05f, _follower.Pressing01);
    }

    [Theory]
    [InlineData("up", 0.6f)]
    [InlineData("up", 0.1f)]
    [InlineData("hover", 0.6f)]
    [InlineData("leave", 0.6f)]
    [InlineData("silence", 0.6f)]
    [InlineData("silence", 0.1f)]
    [InlineData("interrupt", 0.6f)]
    [InlineData("interrupted move", 0.6f)]
    [InlineData("end", 0.6f)]
    [InlineData("end", 0.1f)]
    public void Once_the_Pencil_is_gone_nothing_can_be_read(string how, float pressure)
    {
        _follower.Choose(FromAFifth);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_sample_allocates_nothing_whatever_the_curve(bool hasPoints)
    {
        var chosen = hasPoints
            ? FromAFifth with { Custom = FromAFifth.Curve.WithPoints([new(0.2f, 0.4f), new(0.5f, 0.5f), new(0.8f, 0.6f)]) }
            : FromAFifth;
        var quiet = new StrokeFollower(new SilentSink(), new PenRegion(0, 0, 1000, 1000));
        quiet.SetSurface(1, 100, 100);
        quiet.Choose(chosen);
        // Far enough apart for the rate limit, which would drop the frames of a later round.
        static long At(int round) => Now + (round * 1_000_000L);

        var rounds = Allocations.AssertNone(round =>
        {
            Message.PenFrame[] frames =
            [
                .. Enumerable.Range(0, 200).Select(i => Make((ushort)round, Sample(
                    i == 0 ? PenPhase.Down : PenPhase.Move, 0.1f, i % 2 == 0 ? 0.1f : 0.6f))),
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

    [Fact]
    public void The_users_points_reach_the_pen_and_a_touch_below_the_start_still_hovers()
    {
        // Half of the way from the start to the end gives 0.75, which is 768 of 1024.
        _follower.Choose(FromAFifth with { Custom = FromAFifth.Curve.WithPoints([new(0.5f, 0.75f)]) });

        Frame(1, PenPhase.Down, 0.1f, 0.6f);
        Assert.Equal((PenContact.Contact, 768u), (_pen.States[^1].Contact, _pen.States[^1].Pressure));
        Frame(1, PenPhase.Move, 0.2f, 0.15f);
        Assert.Equal(PenContact.Hover, _pen.States[^1].Contact);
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

    // The agent ticks far more often than frames arrive, so the page knows the view by then.
    private void Frame(ushort stroke, PenPhase phase, float x, float pressure)
    {
        _follower.Tick(Now);
        _follower.Apply(Make(stroke, Sample(phase, x, pressure)), Now);
    }
}
