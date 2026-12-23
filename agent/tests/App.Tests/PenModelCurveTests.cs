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

    private static readonly PressureCurve Pointed =
        new PressureCurve(0.1f, 0.9f, 1).WithPoints([new(0.25f, 0.1f), new(0.5f, 0.5f), new(0.75f, 0.9f)]);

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

        pen.HoldLine(0.5);
        Assert.True(pen.IsDraggingCurve);
        pen.PullPoint(0, 0.1);
        // From where it was taken hold of, not from the last step.
        pen.PullPoint(-0.1, 0.2);

        Assert.Equal(0.7f, pen.Curve.Apply(0.4f), 0.001f);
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
    public void Holding_a_point_without_moving_it_changes_nothing()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        _applied.Clear();

        pen.HoldPoint(1);
        pen.PullPoint(0.1, 0.1);
        Assert.NotEqual(Pointed, pen.Curve);
        pen.PullPoint(0, 0);
        pen.EndCurveDrag(keep: true);

        Assert.Equal((PenFeel.Custom, Pointed), (pen.Feel, pen.Curve));
        Assert.Empty(_applied);
    }

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Normal)]
    [InlineData(PenFeel.Firm)]
    [InlineData(PenFeel.Custom)]
    public void A_click_on_any_line_adds_a_point_and_leaves_the_line_where_it_is(PenFeel feel)
    {
        Save(new PenSettings(feel, DrawingArea.Whole, Custom: Own));
        var pen = Model();
        var before = pen.Curve;

        pen.HoldLine(0.4);
        pen.EndCurveDrag(keep: true);

        Assert.Equal((PenFeel.Custom, 1), (pen.Feel, pen.Curve.Points?.Count));
        Assert.Equal((before.Start, before.End), (pen.Curve.Start, pen.Curve.End));
        for (var step = 0; step <= 200; step++)
            Assert.Equal(before.Apply(step / 200f), pen.Curve.Apply(step / 200f), 0.00001f);
        Assert.Equal(pen.Curve, _applied[^1].Curve);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_line_can_be_taken_hold_of_at_its_very_ends(double at)
    {
        var pen = Model();

        pen.HoldLine(at);
        pen.PullPoint(0, 0.01);

        Assert.True(pen.Curve.IsValid);
        Assert.InRange(pen.Curve.Apply(0.5f), 0.45f, 0.55f);
    }

    [Fact]
    public void Several_points_are_dragged_one_by_one()
    {
        var pen = Model();
        Drag(pen, () => pen.HoldLine(0.25), 0, -0.15);
        var right = pen.Curve.Apply(0.75f) + 0.15f;
        Drag(pen, () => pen.HoldLine(0.75), 0, 0.15);
        Assert.Equal(2, pen.Handles.Count);

        // From where the point is now, as the point's own thumb reports it.
        pen.HoldPoint(0);
        pen.PullPointOn(0.05, 0);
        pen.PullPointOn(0.05, 0.1);
        // The Tab key selects another point, and the mouse still holds this one.
        pen.SelectPoint(1);
        pen.PullPointOn(0, 0.05);
        pen.EndCurveDrag(keep: true);

        var points = pen.Curve.Points!;
        Assert.Equal((0.35f, 0.25f), (MathF.Round(points[0].Along, 4), MathF.Round(points[0].Up, 4)));
        Assert.Equal((0.75f, right), (points[1].Along, points[1].Up));
        Assert.Equal(pen.Curve, _applied[^1].Curve);
        Assert.Equal(pen.Curve, SettingsFile.Read(_path, out _).Curve);
    }

    [Fact]
    public void A_dragged_point_stops_at_its_neighbours()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();

        pen.HoldPoint(0);
        pen.PullPoint(1, 1);

        Assert.True(pen.Curve.IsValid);
        var points = pen.Curve.Points!;
        Assert.Equal(points[1].Along - PressureCurve.MinAlong, points[0].Along, 0.0001f);
        Assert.Equal(points[1].Up - PressureCurve.MinUp, points[0].Up, 0.0001f);
        Assert.Equal((Pointed.Points![1], Pointed.Points[2]), (points[1], points[2]));
    }

    [Fact]
    public void With_six_points_the_line_takes_hold_of_the_nearest_one()
    {
        var pen = Model();
        for (var i = 1; i <= 6; i++)
        {
            Assert.StartsWith("Drag the line to add a point.", pen.PointHint, StringComparison.Ordinal);
            Drag(pen, () => pen.HoldLine(i / 7.0), 0, 0);
        }

        Assert.StartsWith("All 6 points are in use.", pen.PointHint, StringComparison.Ordinal);
        var before = pen.Curve.Points!;

        pen.HoldLine(0.41);
        Assert.Equal(2, pen.SelectedPoint);
        pen.PullPoint(0.01, 0.02);

        var points = pen.Curve.Points!;
        Assert.Equal(6, points.Count);
        Assert.Equal((before[1], before[3]), (points[1], points[3]));
        Assert.Equal(before[2].Up + 0.02f, points[2].Up, 0.0001f);
    }

    [Fact]
    public void On_a_steep_line_the_nearest_point_is_the_one_nearest_along_it()
    {
        // No room between the two for a third. At 0.43 the line is near the second one's height.
        var steep = PressureCurve.Normal.WithPoints([new(0.40f, 0.1f), new(0.47f, 0.9f)]);
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: steep));
        var pen = Model();
        Assert.True(steep.Apply(0.434f) < 0.5f);
        Assert.True(steep.Apply(0.45f) > 0.6f);

        pen.HoldLine(0.434);
        Assert.Equal(0, pen.SelectedPoint);
        pen.EndCurveDrag(keep: false);
        pen.HoldLine(0.45);

        Assert.Equal(1, pen.SelectedPoint);
    }

    // Otherwise Delete, right after Escape, would take away a point that the user never chose.
    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Giving_up_a_new_point_selects_what_was_selected_before(int before)
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        pen.SelectPoint(before);

        pen.HoldLine(0.15);
        Assert.Equal((4, 0), (pen.Handles.Count, pen.SelectedPoint));
        pen.EndCurveDrag(keep: false);

        Assert.Equal((before, Pointed), (pen.SelectedPoint, pen.Curve));
        Assert.Equal(before, pen.Handles.Where(h => h.IsSelected).Select(h => h.Index).DefaultIfEmpty(-1).Single());
    }

    [Fact]
    public void A_point_is_removed_and_the_next_one_is_selected()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();

        pen.RemovePoint(1);

        Assert.Equal([Pointed.Points![0], Pointed.Points[2]], pen.Curve.Points!.AsSpan().ToArray());
        Assert.Equal((1, pen.Curve), (pen.SelectedPoint, _applied[^1].Curve));
        pen.RemovePoint(1);
        Assert.Equal(0, pen.SelectedPoint);
        pen.RemovePoint(0);
        Assert.Equal((-1, PenFeel.Custom, new PressureCurve(0.1f, 0.9f, 1)), (pen.SelectedPoint, pen.Feel, pen.Curve));
        Assert.Empty(pen.Handles);
        Assert.Equal(pen.Curve, SettingsFile.Read(_path, out _).Curve);
    }

    [Fact]
    public void Nothing_is_added_or_removed_during_a_drag()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        pen.HoldPoint(1);

        pen.RemovePoint(0);
        Assert.True(pen.CurveKey(Key.Delete));
        Assert.True(pen.CurveKey(Key.Enter));
        Assert.True(pen.CurveKey(Key.Up));

        Assert.True(pen.IsDraggingCurve);
        Assert.Equal(Pointed, pen.Curve);
    }

    [Fact]
    public void Each_point_says_where_it_is_and_keeps_its_handle()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        var handle = pen.Handles[1];
        Assert.Equal([0, 1, 2], pen.Handles.Select(h => h.Index));
        // Half of the way from 10% to 90%.
        Assert.Equal((0.5, 0.5), (Math.Round(handle.Right, 4), handle.Up));
        Assert.Equal("Point 2 of 3: a press of 50% gives 50% pressure", handle.Text);

        pen.HoldPoint(1);
        pen.PullPoint(0.08, 0.1);

        Assert.Same(handle, pen.Handles[1]);
        Assert.Equal((0.58, 0.6), (Math.Round(handle.Right, 4), Math.Round(handle.Up, 4)));
        Assert.Equal([false, true, false], pen.Handles.Select(h => h.IsSelected));
        Assert.Equal("Point 2 of 3: a press of 58% gives 60% pressure", handle.Text);
    }

    [Fact]
    public void The_line_glides_to_another_feel_and_follows_the_users_own_steps_at_once()
    {
        var pen = Model();
        var held = new List<bool>();
        pen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PenModel.Curve))
                held.Add(pen.IsCurveHeld);
        };

        pen.IsSoft = true;
        Assert.True(pen.CurveKey(Key.Enter));
        Assert.True(pen.CurveKey(Key.Up));
        pen.StartPercent = 5;
        pen.IsNormal = true;

        Assert.Equal([false, true, true, true, false], held);
        Assert.False(pen.IsCurveHeld);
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
        pen.HoldLine(0.5);
        pen.PullPoint(0, -0.2);
        Assert.NotEqual(before, pen.Curve);
        Assert.Single(pen.Handles);
        // What the key and focus handlers call meanwhile.
        pen.Commit();

        pen.EndCurveDrag(keep: false);

        Assert.Equal((feel, before), (pen.Feel, pen.Curve));
        // The point that the drag added is gone too.
        Assert.Empty(pen.Handles);
        // The curve the user had before isn't lost either.
        pen.ChooseFeel(PenFeel.Custom);
        Assert.Equal(Own, pen.Curve);
        Assert.All(_applied, s => Assert.Equal(Own, s.Custom));
    }

    [Fact]
    public void Leaving_the_page_gives_a_drag_up_and_what_the_mouse_still_reports_does_nothing()
    {
        var pen = Model();
        pen.HoldLine(0.5);
        pen.PullPoint(0, 0.2);

        pen.Leave();
        pen.PullPoint(0, 0.3);
        pen.PullPointOn(0, 0.3);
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
    [InlineData(Key.Up, 0.5f, 0.52f)]
    [InlineData(Key.Right, 0.52f, 0.5f)]
    [InlineData(Key.Down, 0.5f, 0.48f)]
    [InlineData(Key.Left, 0.48f, 0.5f)]
    public void The_arrow_keys_move_the_selected_point(Key key, float along, float up)
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        _applied.Clear();
        pen.SelectPoint(1);

        Assert.True(pen.CurveKey(key));

        Assert.Equal(along, pen.Curve.Points![1].Along, 0.0001f);
        Assert.Equal(up, pen.Curve.Points[1].Up, 0.0001f);
        Assert.Empty(_applied);
        pen.Commit();
        Assert.Equal(pen.Curve, Assert.Single(_applied).Curve);
    }

    [Fact]
    public void The_arrow_keys_stop_at_a_neighbour_and_other_keys_are_left_to_the_window()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        // Nothing is selected yet, so there is nothing to move or remove.
        Assert.False(pen.CurveKey(Key.Down));
        Assert.False(pen.CurveKey(Key.Delete));
        pen.SelectPoint(1);
        for (var i = 0; i < 60; i++)
            Assert.True(pen.CurveKey(Key.Down));

        Assert.True(pen.Curve.IsValid);
        Assert.Equal(Pointed.Points![0].Up + PressureCurve.MinUp, pen.Curve.Points![1].Up, 0.0001f);
        Assert.False(pen.CurveKey(Key.Tab));
        Assert.False(pen.CurveKey(Key.Escape));
        Assert.False(pen.CurveKey(Key.Back));
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Insert)]
    public void The_keyboard_adds_points_in_the_widest_gap_up_to_six_and_removes_them(Key adds)
    {
        var pen = Model();

        Assert.True(pen.CurveKey(adds));
        Assert.Equal((0, 0.5f), (pen.SelectedPoint, pen.Curve.Points![0].Along));
        Assert.Equal(pen.Curve, _applied[^1].Curve);
        Assert.True(pen.CurveKey(adds));
        Assert.Equal(0.25f, pen.Curve.Points![0].Along, 0.0001f);
        for (var i = 0; i < 6; i++)
            Assert.True(pen.CurveKey(adds));

        Assert.Equal(6, pen.Handles.Count);
        Assert.True(pen.Curve.IsValid);
        for (var i = 0; i < 6; i++)
            Assert.True(pen.CurveKey(Key.Delete));
        Assert.Empty(pen.Handles);
        Assert.Equal(PressureCurve.Normal, _applied[^1].Curve);
    }

    [Fact]
    public void The_ends_take_the_points_along()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();

        pen.StartPercent = 20;
        pen.EndPercent = 60;

        Assert.Equal(Pointed.Points, pen.Curve.Points);
        Assert.Equal(0.4, pen.Handles[1].Right, 0.0001);
        Assert.Equal(0.5f, pen.Curve.Apply(0.4f), 0.0001f);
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
        pen.HoldLine(0.5);
        pen.PullPoint(0, 0.2);
        var own = pen.Curve;

        pen.ChooseFeel(PenFeel.Soft);
        pen.PullPoint(0, 0.3);

        Assert.False(pen.IsDraggingCurve);
        Assert.Equal((PenFeel.Soft, own), (_applied[^1].Feel, _applied[^1].Custom));
        Assert.Equal(PressureCurve.Soft, pen.Curve);
    }

    [Theory]
    [InlineData("custom")]
    [InlineData("line")]
    [InlineData("add key")]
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
                case "line":
                    Drag(pen, () => pen.HoldLine(0.5), 0, 0.1);
                    break;
                case "add key":
                    Assert.True(pen.CurveKey(Key.Enter));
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

    [Theory]
    [InlineData("line")]
    [InlineData("drag")]
    [InlineData("drag on")]
    [InlineData("right click")]
    [InlineData("Enter")]
    [InlineData("Insert")]
    [InlineData("Delete")]
    [InlineData("Up")]
    [InlineData("Left")]
    public void The_iPads_pen_cannot_add_move_or_remove_a_point(string how)
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        pen.SelectPoint(1);
        _applied.Clear();
        _lastPenInputUs = _clock.NowMicros;
        _clock.NowMicros += (2 * SecondUs) - 1;

        Change();

        Assert.Equal(Pointed, pen.Curve);
        Assert.False(pen.IsDraggingCurve);
        Assert.Empty(_applied);
        Assert.Equal(PenGuard.PutItDown, pen.PenHint);

        _clock.NowMicros += 1;
        Change();

        Assert.Null(pen.PenHint);
        Assert.NotEqual(Pointed, Assert.Single(_applied).Curve);

        void Change()
        {
            switch (how)
            {
                case "line":
                    Drag(pen, () => pen.HoldLine(0.35), 0, 0.01);
                    break;
                case "drag":
                    Drag(pen, () => pen.HoldPoint(1), 0.05, 0.05);
                    break;
                case "drag on":
                    pen.HoldPoint(1);
                    pen.PullPointOn(0.05, 0.05);
                    pen.EndCurveDrag(keep: true);
                    break;
                case "right click":
                    pen.RemovePoint(1);
                    break;
                default:
                    Assert.True(pen.CurveKey(Enum.Parse<Key>(how)));
                    pen.Commit();
                    break;
            }
        }
    }

    [Fact]
    public void A_drag_of_a_point_that_has_begun_may_finish_while_the_pen_is_used()
    {
        Save(new PenSettings(PenFeel.Custom, DrawingArea.Whole, Custom: Pointed));
        var pen = Model();
        _applied.Clear();
        pen.HoldPoint(1);
        _lastPenInputUs = _clock.NowMicros;

        pen.PullPoint(0, 0.1);
        pen.EndCurveDrag(keep: true);

        Assert.Equal(0.6f, Assert.Single(_applied).Curve.Points![1].Up, 0.0001f);
        // The next one is a start again.
        pen.HoldPoint(1);
        Assert.False(pen.IsDraggingCurve);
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

    [Fact]
    public void The_line_is_drawn_through_its_points()
    {
        var points = CurveDrawing.Points(Pointed, 100, 50);

        foreach (var point in Pointed.Points!.AsSpan())
        {
            var (x, y) = (10 + (point.Along * 80), (1 - point.Up) * 50);
            Assert.InRange(points.Min(p => Math.Abs(p.X - x) + Math.Abs(p.Y - y)), 0, 3);
        }

        Assert.Equal(CurveDrawing.Line(Pointed).Length, CurveDrawing.Line(PressureCurve.Normal).Length);
    }

    private static void Drag(PenModel pen, Action hold, double right, double up)
    {
        hold();
        pen.PullPoint(right, up);
        pen.EndCurveDrag(keep: true);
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
