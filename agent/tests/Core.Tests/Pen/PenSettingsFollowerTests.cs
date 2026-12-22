using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using RecordingSink = Umbrapen.Core.Tests.Pen.StrokeFollowerTests.RecordingSink;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>What the user chose reaches the pen between strokes only.</summary>
public sealed class PenSettingsFollowerTests : IDisposable
{
    private const long Now = 50_000_000;

    private static readonly PenSettings Firm = new(PenFeel.Firm, new DrawingArea(0.5, 0.5, 0.5, 0.5));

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
        Assert.Equal(["touch 200 512", "touch 400 512", "hover 400", "touch 700 294"], _pen.Log);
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
    public void A_stroke_that_was_interrupted_takes_no_new_choice_halfway()
    {
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.Interrupt();
        _follower.Choose(Firm);
        Frame(1, PenPhase.Move, 0.4f, 0.5f);
        Frame(1, PenPhase.Hover, 0.4f, 0.5f);
        Frame(2, PenPhase.Down, 0.4f, 0.5f);

        Assert.Equal(["touch 200 512", "away", "hover 400", "touch 700 294"], _pen.Log);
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
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.Choose(Firm);
        _follower.Apply(Make(1, Sample(PenPhase.Up, 0.2f, 0.5f), Sample(PenPhase.Hover, 0.4f, 0.5f)), Now);

        Assert.Equal(["touch 200 512", "hover 200", "hover 700"], _pen.Log);
    }

    [Fact]
    public void A_choice_made_before_the_first_stroke_holds_after_a_new_session()
    {
        _follower.Choose(Firm);
        Frame(1, PenPhase.Down, 0.2f, 0.5f);
        _follower.End();
        _follower.SetSurface(1, 100, 100);
        Frame(1, PenPhase.Down, 0.2f, 0.5f);

        Assert.Equal(["touch 600 294", "away", "touch 600 294"], _pen.Log);
    }

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Normal)]
    [InlineData(PenFeel.Firm)]
    public void A_touching_pen_with_pressure_never_gets_none(PenFeel feel)
    {
        _follower.Choose(new PenSettings(feel, DrawingArea.Whole));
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

    private static PenSample Sample(PenPhase phase, float x, float pressure) =>
        new(0, x, 0.5f, pressure, MathF.PI / 2, 0, float.NaN, phase, SampleTraits.None, 0);

    private Message.PenFrame Make(ushort stroke, params PenSample[] samples) =>
        new(_seq++, stroke, 0, samples, ReadOnlyMemory<PenSample>.Empty);

    private void Frame(ushort stroke, PenPhase phase, float x, float pressure) =>
        _follower.Apply(Make(stroke, Sample(phase, x, pressure)), Now);
}
