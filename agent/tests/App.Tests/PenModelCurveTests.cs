using System.IO;
using System.Windows.Input;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

/// <summary>The pressure curve on the pen page, with a real settings file.</summary>
public sealed class PenModelCurveTests : IDisposable
{
    private const long SecondUs = 1_000_000;

    private static readonly PressureCurve Own = new(0.1f, 0.9f, 2);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly string _path;
    private readonly List<PenSettings> _applied = [];
    private readonly Clock _clock = new() { NowMicros = 100 * SecondUs };
    private long? _lastPenInputUs;
    private float? _pressing;

    public PenModelCurveTests() => _path = Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void A_drag_makes_the_curve_custom_and_counts_when_it_is_let_go()
    {
        var pen = Model();
        _applied.Clear();
        var changed = Changes(pen);

        pen.BeginCurveDrag(CurvePart.Bend, 0.5);
        Assert.True(pen.IsDraggingCurve);
        pen.PullCurve(0.1);
        // From where it was taken hold of, not from the last step.
        pen.PullCurve(0.2);

        Assert.Equal(0.7f, pen.Curve.Apply(0.5f), 0.001f);
        Assert.Equal((PenFeel.Custom, true, false), (pen.Feel, pen.IsCustom, pen.IsNormal));
        Assert.Equal(PenModel.CustomHelp, pen.FeelText);
        Assert.Contains(nameof(PenModel.Curve), changed);
        Assert.Contains(nameof(PenModel.CurveText), changed);
        Assert.Contains(nameof(PenModel.CustomPoints), changed);
        Assert.Contains(nameof(PenModel.IsCustom), changed);
        Assert.Empty(_applied);

        pen.EndCurveDrag(keep: true);

        Assert.False(pen.IsDraggingCurve);
        var chosen = PenSettings.Default with { Feel = PenFeel.Custom, Custom = pen.Curve };
        Assert.Equal([chosen], _applied);
        Assert.Equal(chosen, SettingsFile.Read(_path, out _));
        Assert.Equal(chosen.Curve, Model().Curve);
    }

    [Fact]
    public void Taking_hold_without_moving_changes_nothing()
    {
        var pen = Model();
        _applied.Clear();

        pen.BeginCurveDrag(CurvePart.Bend, 0.5);
        pen.PullCurve(0);
        pen.EndCurveDrag(keep: true);

        Assert.Equal(PenFeel.Normal, pen.Feel);
        Assert.Empty(_applied);
    }

    [Fact]
    public void A_drag_back_to_where_it_began_gives_the_same_curve_again()
    {
        var pen = Model();
        pen.ChooseFeel(PenFeel.Firm);

        pen.BeginCurveDrag(CurvePart.Bend, 0.4);
        pen.PullCurve(0.3);
        pen.PullCurve(0);

        Assert.Equal(PressureCurve.Firm, pen.Curve);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.99)]
    [InlineData(1)]
    public void The_line_can_be_taken_hold_of_near_its_ends_without_a_jump(double at)
    {
        var pen = Model();

        pen.BeginCurveDrag(CurvePart.Bend, at);
        pen.PullCurve(0.01);

        Assert.InRange(pen.Curve.Apply(0.5f), 0.501f, 0.53f);
    }

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Custom)]
    public void A_drag_that_is_given_up_puts_the_curve_back(PenFeel feel)
    {
        Save(new PenSettings(feel, DrawingArea.Whole, Custom: Own));
        var pen = Model();
        var before = pen.Curve;
        _applied.Clear();
        pen.BeginCurveDrag(CurvePart.Bend, 0.5);
        pen.PullCurve(-0.2);
        Assert.NotEqual(before, pen.Curve);
        // What the key and focus handlers call meanwhile.
        pen.Commit();

        pen.EndCurveDrag(keep: false);

        Assert.Equal((feel, before), (pen.Feel, pen.Curve));
        // The curve the user had before isn't lost either.
        pen.ChooseFeel(PenFeel.Custom);
        Assert.Equal(Own, pen.Curve);
        Assert.All(_applied, s => Assert.Equal(Own, s.Custom));
    }

    [Fact]
    public void Leaving_the_page_gives_a_drag_up_and_what_the_mouse_still_reports_does_nothing()
    {
        var pen = Model();
        pen.BeginCurveDrag(CurvePart.Bend, 0.5);
        pen.PullCurve(0.2);

        pen.Leave();
        pen.PullCurve(0.3);
        pen.EndCurveDrag(keep: true);

        Assert.Equal(PenFeel.Normal, pen.Feel);
        Assert.Equal(PenSettings.Default, _applied[^1]);
    }

    [Fact]
    public void The_two_ends_are_set_apart_and_keep_the_bend()
    {
        var pen = Model();
        pen.ChooseFeel(PenFeel.Firm);
        Assert.Equal((0, 100), (pen.StartPercent, pen.EndPercent));
        var changed = Changes(pen);

        pen.StartPercent = 7;
        pen.EndPercent = 83;

        Assert.Equal((7, 83), (pen.StartPercent, pen.EndPercent));
        Assert.Equal(new PressureCurve(0.07f, 0.83f, 1.8f), pen.Curve);
        Assert.Equal(pen.Curve, _applied[^1].Curve);
        Assert.Equal(pen.Curve, SettingsFile.Read(_path, out _).Curve);
        Assert.Contains(nameof(PenModel.StartPercent), changed);
        Assert.Contains(nameof(PenModel.StartText), changed);
        Assert.Contains(nameof(PenModel.EndText), changed);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(90, PenModel.MaxStartPercent)]
    [InlineData(double.NaN, 0)]
    public void An_end_stays_in_its_range(double asked, double given)
    {
        var pen = Model();

        pen.StartPercent = asked;
        pen.EndPercent = asked < 0 ? asked : double.NaN;

        Assert.Equal(given, pen.StartPercent);
        Assert.True(pen.Curve.IsValid);
        Assert.Equal(asked < 0 ? PenModel.MinEndPercent : 100, pen.EndPercent);
    }

    [Fact]
    public void An_end_that_is_dragged_counts_when_it_is_let_go()
    {
        var pen = Model();
        _applied.Clear();
        pen.BeginCurveDrag(CurvePart.Start);
        pen.StartPercent = 5;
        // The pen is used meanwhile: the drag may go on, but nothing else may change.
        _lastPenInputUs = _clock.NowMicros;
        pen.StartPercent = 10;
        pen.EndPercent = 50;

        Assert.Equal((10, 100), (pen.StartPercent, pen.EndPercent));
        Assert.Empty(_applied);
        pen.EndCurveDrag(keep: true);

        Assert.Equal(0.1f, Assert.Single(_applied).Curve.Start);
    }

    [Theory]
    [InlineData(Key.Up, 0.52f)]
    [InlineData(Key.Right, 0.52f)]
    [InlineData(Key.Down, 0.48f)]
    [InlineData(Key.Left, 0.48f)]
    public void The_arrow_keys_bend_the_curve(Key key, float middle)
    {
        var pen = Model();
        _applied.Clear();

        Assert.True(pen.NudgeCurve(key));

        Assert.Equal(middle, pen.Curve.Apply(0.5f), 0.001f);
        Assert.Empty(_applied);
        pen.Commit();
        Assert.Equal(pen.Curve, Assert.Single(_applied).Curve);
    }

    [Fact]
    public void The_arrow_keys_stop_at_the_strongest_bend_and_other_keys_are_left_to_the_window()
    {
        var pen = Model();
        for (var i = 0; i < 60; i++)
            Assert.True(pen.NudgeCurve(Key.Down));

        Assert.True(pen.Curve.IsValid);
        Assert.Equal(PressureCurve.MaxPower, pen.Curve.Power, 0.01f);
        Assert.False(pen.NudgeCurve(Key.Tab));
        Assert.False(pen.NudgeCurve(Key.Escape));
    }

    [Fact]
    public void An_own_curve_is_kept_while_another_feel_is_chosen_and_reset_forgets_it()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Own));
        var pen = Model();
        Assert.True(pen.IsCustom);

        pen.IsSoft = true;
        Assert.Equal(PressureCurve.Soft, pen.Curve);
        Assert.Equal(Own, SettingsFile.Read(_path, out _).Custom);
        pen.IsCustom = true;
        Assert.Equal(Own, pen.Curve);

        pen.Reset();

        Assert.Equal(PenSettings.Default, _applied[^1]);
        Assert.Equal(PressureCurve.Normal, pen.Curve);
        Assert.Equal(PenSettings.Default, SettingsFile.Read(_path, out _));
    }

    [Fact]
    public void Custom_without_an_own_curve_starts_from_the_one_in_use()
    {
        var pen = Model();
        pen.ChooseFeel(PenFeel.Firm);

        pen.IsCustom = true;

        Assert.Equal((PenFeel.Custom, PressureCurve.Firm), (pen.Feel, pen.Curve));
        Assert.Equal(PressureCurve.Firm, SettingsFile.Read(_path, out _).Custom);
    }

    [Fact]
    public void A_feel_chosen_during_a_drag_ends_it()
    {
        var pen = Model();
        pen.BeginCurveDrag(CurvePart.Bend, 0.5);
        pen.PullCurve(0.2);
        var own = pen.Curve;

        pen.ChooseFeel(PenFeel.Soft);
        pen.PullCurve(0.3);

        Assert.False(pen.IsDraggingCurve);
        Assert.Equal((PenFeel.Soft, own), (_applied[^1].Feel, _applied[^1].Custom));
        Assert.Equal(PressureCurve.Soft, pen.Curve);
    }

    [Theory]
    [InlineData("custom")]
    [InlineData("drag")]
    [InlineData("key")]
    [InlineData("start")]
    [InlineData("end")]
    public void The_iPads_pen_cannot_change_the_curve(string how)
    {
        Save(new PenSettings(PenFeel.Firm, DrawingArea.Whole, Custom: Own));
        var pen = Model();
        _applied.Clear();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;
        _clock.NowMicros += (2 * SecondUs) - 1;

        Change();

        Assert.Equal((PenFeel.Firm, PressureCurve.Firm), (pen.Feel, pen.Curve));
        Assert.False(pen.IsDraggingCurve);
        Assert.Empty(_applied);
        Assert.Equal(PenGuard.PutItDown, pen.PenHint);
        // The control that was used shows its own change, so it is read again.
        var control = how switch
        {
            "custom" => nameof(PenModel.IsCustom),
            "start" => nameof(PenModel.StartPercent),
            "end" => nameof(PenModel.EndPercent),
            _ => nameof(PenModel.PenHint),
        };
        Assert.Contains(control, changed);

        _clock.NowMicros += 1;
        Change();

        Assert.Null(pen.PenHint);
        Assert.Equal(PenFeel.Custom, _applied[^1].Feel);

        void Change()
        {
            switch (how)
            {
                case "custom":
                    pen.IsCustom = true;
                    break;
                case "drag":
                    pen.BeginCurveDrag(CurvePart.Bend, 0.5);
                    pen.PullCurve(0.1);
                    pen.EndCurveDrag(keep: true);
                    break;
                case "key":
                    Assert.True(pen.NudgeCurve(Key.Up));
                    pen.Commit();
                    break;
                case "start":
                    pen.StartPercent = 10;
                    break;
                default:
                    pen.EndPercent = 50;
                    break;
            }
        }
    }

    [Fact]
    public void The_curve_is_said_in_words()
    {
        var pen = Model();
        Assert.Equal("A press half as hard as the hardest gives 50% of the pressure.", pen.CurveText);
        Assert.Equal("Every touch draws.", pen.StartText);
        Assert.Equal("Full pressure at the hardest press.", pen.EndText);

        pen.ChooseFeel(PenFeel.Soft);
        pen.StartPercent = 5;
        pen.EndPercent = 80;

        Assert.Equal("A press half as hard as the hardest gives 76% of the pressure.", pen.CurveText);
        Assert.Equal("Draws when pressed harder than 5% of the hardest press.", pen.StartText);
        Assert.Equal("Full pressure from 80% of the hardest press.", pen.EndText);
    }

    [Fact]
    public void The_live_pressure_is_shown_also_while_the_iPads_pen_may_change_nothing_and_never_saved()
    {
        var pen = Model();
        var saved = _applied.Count;
        pen.RefreshPressing();
        Assert.Equal(double.NaN, pen.Pressing);
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;
        _pressing = 0.25f;

        pen.RefreshPressing();
        pen.RefreshPressing();

        Assert.Equal(0.25, pen.Pressing);
        Assert.Equal([nameof(PenModel.Pressing)], changed);
        _pressing = null;
        pen.RefreshPressing();
        pen.RefreshPressing();

        Assert.Equal(double.NaN, pen.Pressing);
        Assert.Equal(2, changed.Count);
        Assert.Equal(saved, _applied.Count);
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void The_line_shows_where_nothing_is_drawn_and_where_pressure_is_full()
    {
        var points = CurveDrawing.Points(new PressureCurve(0.2f, 0.6f, 2), 100, 50);

        Assert.Equal((0, 50), (points[0].X, points[0].Y));
        Assert.Equal((20, 50), (Math.Round(points[1].X, 3), points[1].Y));
        Assert.Equal((60, 0), (Math.Round(points[^2].X, 3), points[^2].Y));
        Assert.Equal((100, 0), (points[^1].X, points[^1].Y));
        Assert.Equal(points.Select(p => p.X).Order(), points.Select(p => p.X));
    }

    private void Save(PenSettings settings) => Assert.True(SettingsFile.TryWrite(_path, settings));

    private static List<string?> Changes(PenModel pen)
    {
        var changed = new List<string?>();
        pen.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        return changed;
    }

    private PenModel Model() => new(
        _path, new PenRegion(0, 0, 1920, 1080), _applied.Add, new PenGuard(_clock, () => _lastPenInputUs),
        runSave: save => save(), pressing: () => _pressing);

    private sealed class Clock : IClock
    {
        public long NowMicros { get; set; }
    }
}
