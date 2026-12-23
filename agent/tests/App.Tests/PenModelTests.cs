using System.IO;
using System.Windows.Input;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

/// <summary>The pen page's behaviour, with a real settings file.</summary>
public sealed class PenModelTests : IDisposable
{
    private const long SecondUs = 1_000_000;

    private const string NotSaved =
        "The last change to the pen settings couldn't be saved, so it only lasts until Umbrapen closes.";

    // Only reached when something is broken: no test waits this long.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static readonly PenRegion Monitor = new(0, 0, 1920, 1080);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly string _path;
    private readonly List<PenSettings> _applied = [];
    private readonly Clock _clock = new() { NowMicros = 100 * SecondUs };
    private long? _lastPenInputUs;
    private (float Width, float Height)? _surface;

    public PenModelTests() => _path = Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_saved_settings_are_shown_and_given_to_the_pen_at_the_start()
    {
        var saved = new PenSettings(PenFeel.Soft, new DrawingArea(0.25, 0, 0.5, 0.5));
        Assert.True(SettingsFile.TryWrite(_path, saved));

        var pen = Model();

        Assert.Equal([saved], _applied);
        Assert.Equal((PenFeel.Soft, saved.Area), (pen.Feel, pen.Area));
        Assert.Equal((true, false, false), (pen.IsSoft, pen.IsNormal, pen.IsFirm));
        Assert.False(pen.WasUnreadable);
    }

    [Fact]
    public void Filling_the_iPad_needs_one_that_is_connected_and_says_so()
    {
        var pen = Model();
        Assert.Equal((false, "Connect the iPad first."), (pen.CanFillIPad, pen.FillText));
        pen.FillIPad();
        Assert.Equal(DrawingArea.Whole, pen.Area);
        Assert.Single(_applied);
        var changed = Changes(pen);

        _surface = (1024, 768);
        pen.Refresh();

        Assert.Equal((true, null), (pen.CanFillIPad, pen.FillText));
        Assert.Equal([nameof(PenModel.CanFillIPad), nameof(PenModel.FillText)], changed);
        pen.Refresh();
        Assert.Equal(2, changed.Count);

        _surface = null;
        pen.Refresh();
        Assert.False(pen.CanFillIPad);
    }

    [Fact]
    public void Filling_the_iPad_applies_and_saves_an_area_that_stays_when_the_iPad_changes()
    {
        var pen = Model();
        _surface = (1024, 768);

        // What is connected at the click counts, also before the page caught up with it.
        pen.FillIPad();

        var filled = new DrawingArea(0.125, 0, 0.75, 1);
        Assert.Equal(filled, pen.Area);
        Assert.Equal(filled, _applied[^1].Area);
        Assert.Equal(filled, SettingsFile.Read(_path, out _).Area);

        _surface = (768, 1024);
        pen.Refresh();
        Assert.Equal((filled, 2), (pen.Area, _applied.Count));
    }

    [Fact]
    public void The_pen_cannot_fill_the_iPad()
    {
        var pen = Model();
        _surface = (1024, 768);
        _lastPenInputUs = _clock.NowMicros;

        pen.FillIPad();

        Assert.Equal(DrawingArea.Whole, pen.Area);
        Assert.Single(_applied);
        Assert.NotNull(pen.PenHint);
    }

    [Fact]
    public void Filling_the_iPad_gives_up_a_drag_under_way()
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        pen.BeginDrag();
        pen.Move(0.1, 0.1);
        _surface = (1024, 768);

        pen.FillIPad();

        Assert.False(pen.IsDragging);
        Assert.Equal(new DrawingArea(0.125, 0, 0.75, 1), pen.Area);
    }

    [Fact]
    public void A_feel_is_applied_and_saved_at_once()
    {
        var pen = Model();
        var changed = Changes(pen);

        pen.IsFirm = true;

        var firm = PenSettings.Default with { Feel = PenFeel.Firm };
        Assert.Equal([PenSettings.Default, firm], _applied);
        Assert.Equal(firm, SettingsFile.Read(_path, out _));
        Assert.Contains(nameof(PenModel.IsFirm), changed);
        Assert.Contains(nameof(PenModel.IsNormal), changed);

        // The button that another one replaced says that it is off.
        pen.IsFirm = false;
        Assert.Equal(PenFeel.Firm, pen.Feel);
    }

    [Fact]
    public void Finger_taps_are_on_until_switched_off_and_reset_switches_them_on()
    {
        var pen = Model();
        Assert.True(pen.IsTapsOn);
        var changed = Changes(pen);

        pen.IsTapsOn = false;

        Assert.False(_applied[^1].TapsUndo);
        Assert.False(SettingsFile.Read(_path, out _).TapsUndo);
        Assert.Contains(nameof(PenModel.IsTapsOn), changed);
        Assert.False(Model().IsTapsOn);

        pen.Reset();

        Assert.True(pen.IsTapsOn);
        Assert.True(_applied[^1].TapsUndo);
    }

    [Fact]
    public void The_iPads_buttons_are_on_until_switched_off_apart_from_taps_and_reset_switches_them_on()
    {
        var pen = Model();
        Assert.True(pen.IsToolsOn);
        var changed = Changes(pen);

        pen.IsToolsOn = false;

        Assert.False(_applied[^1].ToolsFromIPad);
        Assert.True(_applied[^1].TapsUndo);
        Assert.False(SettingsFile.Read(_path, out _).ToolsFromIPad);
        Assert.Contains(nameof(PenModel.IsToolsOn), changed);
        Assert.False(Model().IsToolsOn);

        pen.Reset();

        Assert.True(pen.IsToolsOn);
        Assert.True(_applied[^1].ToolsFromIPad);
    }

    [Fact]
    public void Two_fingers_move_the_view_until_switched_off_and_reset_switches_it_on()
    {
        var pen = Model();
        Assert.True(pen.IsViewOn);
        var changed = Changes(pen);

        pen.IsViewOn = false;

        Assert.Equal((false, true), (_applied[^1].ViewFromIPad, _applied[^1].ToolsFromIPad));
        Assert.False(SettingsFile.Read(_path, out _).ViewFromIPad);
        Assert.Contains(nameof(PenModel.IsViewOn), changed);
        Assert.False(Model().IsViewOn);

        pen.Reset();

        Assert.True(pen.IsViewOn);
        Assert.True(_applied[^1].ViewFromIPad);
    }

    [Fact]
    public void The_pen_cannot_let_two_fingers_move_the_view()
    {
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default with { ViewFromIPad = false }));
        var pen = Model();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;

        pen.IsViewOn = true;

        Assert.False(pen.IsViewOn);
        Assert.False(_applied[^1].ViewFromIPad);
        Assert.Contains(nameof(PenModel.IsViewOn), changed);
    }

    [Fact]
    public void The_pen_cannot_switch_the_iPads_buttons_on()
    {
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default with { ToolsFromIPad = false }));
        var pen = Model();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;

        pen.IsToolsOn = true;

        Assert.False(pen.IsToolsOn);
        Assert.False(_applied[^1].ToolsFromIPad);
        Assert.NotNull(pen.PenHint);
        Assert.Contains(nameof(PenModel.IsToolsOn), changed);
    }

    [Fact]
    public void The_pen_cannot_switch_finger_taps_on()
    {
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default with { TapsUndo = false }));
        var pen = Model();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;

        pen.IsTapsOn = true;

        Assert.False(pen.IsTapsOn);
        Assert.False(_applied[^1].TapsUndo);
        Assert.NotNull(pen.PenHint);
        // The box ticked itself, so it has to be read again.
        Assert.Contains(nameof(PenModel.IsTapsOn), changed);
    }

    [Fact]
    public void A_click_that_waited_for_a_slow_save_counts_as_made_back_then()
    {
        var guard = new PenGuard(_clock, () => _lastPenInputUs);
        var pen = new PenModel(_path, Monitor, apply: chosen =>
        {
            if (chosen.Feel != PenFeel.Firm)
                return;
            // It takes 5 s, and the pen is used after the first.
            _lastPenInputUs = _clock.NowMicros + SecondUs;
            _clock.NowMicros += 5 * SecondUs;
        }, guard, runSave: save => save());

        pen.ChooseFeel(PenFeel.Firm);

        Assert.Equal(PenFeel.Firm, pen.Feel);
        Assert.True(guard.IsPenInUse());
        // A quick save afterwards doesn't make it forget the slow one.
        guard.WasBusy(_clock.NowMicros);
        Assert.True(guard.IsPenInUse());
        _clock.NowMicros += 5 * SecondUs;
        Assert.False(guard.IsPenInUse());
    }

    [Fact]
    public void A_frame_under_way_is_shown_but_only_applied_when_let_go()
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        _applied.Clear();
        var changed = Changes(pen);

        pen.Move(0.1, -0.1);
        pen.PullCorner(isLeft: false, isTop: false, 0.1, 0.1);

        Assert.Equal(new DrawingArea(0.35, 0.15, 0.6, 0.6), pen.Area);
        Assert.Contains(nameof(PenModel.FrameLeft), changed);
        Assert.Contains(nameof(PenModel.FrameWidth), changed);
        Assert.Contains(nameof(PenModel.AreaText), changed);
        Assert.Empty(_applied);

        pen.Commit();
        pen.Commit();

        Assert.Equal([PenSettings.Default with { Area = pen.Area }], _applied);
        Assert.Equal(pen.Area, SettingsFile.Read(_path, out _).Area);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0.5, 0.25)]
    [InlineData(0.25, 0.375)]
    public void A_size_button_puts_the_area_in_the_middle_and_applies_it(double size, double from)
    {
        var pen = Model();
        pen.ChooseSize(0.3);
        pen.Move(0.2, 0.2);

        pen.ChooseSize(size);

        Assert.Equal(new DrawingArea(from, from, size, size), pen.Area);
        Assert.Equal(pen.Area, _applied[^1].Area);
    }

    [Fact]
    public void Reset_brings_back_both_as_they_came()
    {
        var pen = Model();
        pen.ChooseFeel(PenFeel.Soft);
        pen.ChooseSize(0.25);

        pen.Reset();

        Assert.Equal(PenSettings.Default, _applied[^1]);
        Assert.Equal((PenFeel.Normal, DrawingArea.Whole), (pen.Feel, pen.Area));
        Assert.Equal(PenSettings.Default, SettingsFile.Read(_path, out _));
    }

    [Theory]
    [InlineData(1920, 1080, 288, 162)]
    [InlineData(1080, 1920, 91.125, 162)]
    public void The_picture_has_the_monitors_proportions(int width, int height, double pictureWidth, double pictureHeight)
    {
        var pen = new PenModel(
            _path, new PenRegion(0, 0, width, height), _applied.Add, Guard(), runSave: save => save());
        pen.ChooseSize(0.5);

        Assert.Equal((pictureWidth, pictureHeight), (pen.PictureWidth, pen.PictureHeight));
        Assert.Equal((pictureWidth / 4, pictureHeight / 4), (pen.FrameLeft, pen.FrameTop));
        Assert.Equal((pictureWidth / 2, pictureHeight / 2), (pen.FrameWidth, pen.FrameHeight));
    }

    [Fact]
    public void The_area_is_said_in_words()
    {
        var pen = Model();
        Assert.Equal("The iPad covers the whole screen.", pen.AreaText);

        pen.ChooseSize(0.5);

        Assert.Equal(
            "The iPad covers 50% of the screen's width and 50% of its height, 25% from the left and 25% from the top.",
            pen.AreaText);
    }

    [Fact]
    public void A_file_that_cannot_be_saved_is_said_and_the_choice_still_holds()
    {
        var pen = Model();
        Directory.CreateDirectory(_path + ".new");

        pen.ChooseFeel(PenFeel.Firm);

        Assert.Equal(PenFeel.Firm, _applied[^1].Feel);
        Assert.NotNull(pen.Problem);
        Directory.Delete(_path + ".new");
        pen.ChooseFeel(PenFeel.Soft);
        Assert.Null(pen.Problem);
    }

    [Fact]
    public void A_broken_file_gives_the_defaults_and_is_said()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_path, "{");

        var pen = Model();

        Assert.True(pen.WasUnreadable);
        Assert.False(pen.IsTapsOn);
        Assert.Equal([PenSettings.Unknown], _applied);
    }

    [Theory]
    [InlineData(Key.Left, false, 0.24, 0.25, 0.5, 0.5)]
    [InlineData(Key.Right, false, 0.26, 0.25, 0.5, 0.5)]
    [InlineData(Key.Up, false, 0.25, 0.24, 0.5, 0.5)]
    [InlineData(Key.Down, false, 0.25, 0.26, 0.5, 0.5)]
    [InlineData(Key.Left, true, 0.25, 0.25, 0.49, 0.49)]
    [InlineData(Key.Right, true, 0.25, 0.25, 0.51, 0.51)]
    [InlineData(Key.Up, true, 0.25, 0.25, 0.49, 0.49)]
    [InlineData(Key.Down, true, 0.25, 0.25, 0.51, 0.51)]
    public void The_arrow_keys_move_and_resize_the_frame(
        Key key, bool resizes, double left, double top, double width, double height)
    {
        var pen = Model();
        pen.ChooseSize(0.5);

        Assert.True(pen.Nudge(key, resizes));

        Assert.Equal(new DrawingArea(left, top, width, height), pen.Area);
    }

    [Fact]
    public void Other_keys_are_left_to_the_window()
    {
        var pen = Model();

        Assert.False(pen.Nudge(Key.Tab, resizes: false));
        Assert.False(pen.Nudge(Key.Escape, resizes: true));
    }

    [Fact]
    public void A_drag_that_is_given_up_changes_nothing()
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        _applied.Clear();
        pen.BeginDrag();
        pen.Move(0.2, 0.2);

        pen.EndDrag(keep: false);

        Assert.False(pen.IsDragging);
        Assert.Equal(DrawingArea.Centred(0.5), pen.Area);
        pen.Commit();
        Assert.Empty(_applied);
    }

    [Fact]
    public void A_key_let_go_or_focus_lost_during_a_drag_applies_nothing_of_the_drag()
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        _applied.Clear();
        pen.BeginDrag();
        pen.Move(0.2, 0.2);

        // What the key and focus handlers call.
        pen.Commit();
        Assert.Empty(_applied);

        // A feel chosen with the keyboard meanwhile does count.
        pen.ChooseFeel(PenFeel.Firm);
        Assert.Equal(
            [PenSettings.Default with { Feel = PenFeel.Firm, Area = DrawingArea.Centred(0.5) }], _applied);

        pen.EndDrag(keep: true);
        Assert.Equal(pen.Area, _applied[^1].Area);
        Assert.Equal(new DrawingArea(0.45, 0.45, 0.5, 0.5), pen.Area);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Leaving_gives_up_a_drag_and_keeps_a_nudge_made_before_it(bool drags)
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        pen.Nudge(Key.Right, resizes: false);
        if (drags)
        {
            pen.BeginDrag();
            pen.Move(0.2, 0);
        }

        pen.Leave();

        Assert.Equal(new DrawingArea(0.26, 0.25, 0.5, 0.5), pen.Area);
        Assert.Equal(pen.Area, _applied[^1].Area);
        Assert.Equal(pen.Area, SettingsFile.Read(_path, out _).Area);
    }

    [Theory]
    [InlineData(Key.Right, 0.51, 0.3825)]
    [InlineData(Key.Down, 0.513333, 0.385)]
    public void Shift_and_an_arrow_key_keep_the_frames_proportions(Key key, double width, double height)
    {
        Assert.True(SettingsFile.TryWrite(
            _path, PenSettings.Default with { Area = new DrawingArea(0, 0, 0.5, 0.375) }));
        var pen = Model();

        pen.Nudge(key, resizes: true);

        Assert.Equal(new DrawingArea(0, 0, width, height), pen.Area);
    }

    [Theory]
    [InlineData(PenFeel.Soft, PenModel.SoftHelp)]
    [InlineData(PenFeel.Normal, PenModel.NormalHelp)]
    [InlineData(PenFeel.Firm, PenModel.FirmHelp)]
    public void The_chosen_feel_is_described(PenFeel feel, string text)
    {
        var pen = Model();

        pen.ChooseFeel(feel);

        Assert.Equal(text, pen.FeelText);
    }

    [Fact]
    public void The_normal_feel_is_drawn_as_one_straight_line() => Assert.Equal(2, CurveDrawing.Normal.Count);

    [Fact]
    public void A_save_that_failed_is_tried_again_even_for_the_same_choice()
    {
        var pen = Model();
        Directory.CreateDirectory(_path + ".new");
        pen.ChooseSize(0.5);
        Directory.Delete(_path + ".new");
        _applied.Clear();

        pen.ChooseSize(0.5);

        Assert.Null(pen.Problem);
        Assert.Equal(DrawingArea.Centred(0.5), SettingsFile.Read(_path, out _).Area);
        Assert.Empty(_applied);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_that_was_locked_at_the_start_is_not_lost_at_the_first_save(bool cannotBeKept)
    {
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default with { Feel = PenFeel.Soft }));
        var old = File.ReadAllText(_path);
        PenModel pen;
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
            pen = Model();
        if (cannotBeKept)
            Directory.CreateDirectory(_path + ".unreadable");

        pen.ChooseFeel(PenFeel.Firm);

        Assert.Equal(PenFeel.Firm, _applied[^1].Feel);
        if (cannotBeKept)
        {
            Assert.Equal(old, File.ReadAllText(_path));
            Assert.NotNull(pen.Problem);
            Directory.Delete(_path + ".unreadable");
            pen.ChooseFeel(PenFeel.Firm);
        }

        Assert.Null(pen.Problem);
        Assert.Equal(old, File.ReadAllText(_path + ".unreadable"));
        Assert.Equal(PenFeel.Firm, SettingsFile.Read(_path, out _).Feel);

        // Only the file that couldn't be read is kept, not every one after it.
        pen.ChooseFeel(PenFeel.Normal);
        Assert.Equal(old, File.ReadAllText(_path + ".unreadable"));
    }

    private static List<string?> Changes(PenModel pen)
    {
        var changed = new List<string?>();
        pen.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        return changed;
    }

    [Theory]
    [InlineData("soft")]
    [InlineData("button")]
    [InlineData("choose")]
    [InlineData("size")]
    [InlineData("reset")]
    [InlineData("drag")]
    [InlineData("key")]
    [InlineData("shift-key")]
    public void A_change_waits_until_the_pen_was_still_for_2_s(string how)
    {
        var start = new PenSettings(PenFeel.Firm, DrawingArea.Centred(0.5));
        Assert.True(SettingsFile.TryWrite(_path, start));
        var pen = Model();
        _applied.Clear();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;
        _clock.NowMicros += (2 * SecondUs) - 1;

        Change(pen, how);

        Assert.Equal(start, new PenSettings(pen.Feel, pen.Area));
        Assert.False(pen.IsDragging);
        Assert.Empty(_applied);
        Assert.Equal(start, SettingsFile.Read(_path, out _));
        Assert.Equal("The pen was just used. Put it down, wait two seconds, then try again.", pen.PenHint);
        Assert.Contains(nameof(PenModel.PenHint), changed);

        _clock.NowMicros += 1;
        Change(pen, how);

        Assert.Null(pen.PenHint);
        Assert.True(pen.IsDragging || _applied.Count > 0 || pen.Area != start.Area);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_refused_button_says_again_which_feel_is_in_use(bool isSoft)
    {
        var pen = Model();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;

        if (isSoft)
            pen.IsSoft = true;
        else
            pen.IsFirm = true;

        Assert.Equal((false, true, false), (pen.IsSoft, pen.IsNormal, pen.IsFirm));
        Assert.Contains(nameof(PenModel.IsSoft), changed);
        Assert.Contains(nameof(PenModel.IsNormal), changed);
        Assert.Contains(nameof(PenModel.IsFirm), changed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_drag_begun_before_the_pen_was_used_may_finish_or_be_given_up(bool keep)
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        pen.BeginDrag();
        _lastPenInputUs = _clock.NowMicros;
        pen.Move(0.1, 0);
        // A size button pressed by the pen meanwhile must not end the drag either.
        pen.ChooseSize(0.25);
        pen.Reset();
        Assert.True(pen.IsDragging);

        pen.EndDrag(keep);

        var expected = keep ? new DrawingArea(0.35, 0.25, 0.5, 0.5) : DrawingArea.Centred(0.5);
        Assert.Equal(expected, pen.Area);
        Assert.Equal(expected, _applied[^1].Area);
    }

    [Fact]
    public void Leaving_works_while_the_pen_is_used_and_takes_the_hint_away()
    {
        var pen = Model();
        pen.ChooseSize(0.5);
        pen.BeginDrag();
        pen.Move(0.2, 0);
        _lastPenInputUs = _clock.NowMicros;
        pen.ChooseSize(0.25);

        pen.Leave();

        Assert.False(pen.IsDragging);
        Assert.Equal(DrawingArea.Centred(0.5), pen.Area);
        Assert.Null(pen.PenHint);
    }

    [Fact]
    public void The_hint_goes_by_itself_once_the_pen_was_still_for_2_s()
    {
        var pen = Model();
        _lastPenInputUs = _clock.NowMicros;
        pen.ChooseSize(0.5);
        var changed = Changes(pen);

        _clock.NowMicros += (2 * SecondUs) - 1;
        pen.Refresh();
        Assert.NotNull(pen.PenHint);
        _clock.NowMicros += 1;
        pen.Refresh();

        Assert.Null(pen.PenHint);
        Assert.Equal([nameof(PenModel.PenHint)], changed);
    }

    // A refused arrow key is still taken, so that it doesn't scroll the page.
    private static void Change(PenModel pen, string how)
    {
        switch (how)
        {
            case "soft":
                pen.IsSoft = true;
                break;
            case "button":
                pen.IsNormal = true;
                break;
            case "choose":
                pen.ChooseFeel(PenFeel.Soft);
                break;
            case "size":
                pen.ChooseSize(0.25);
                break;
            case "reset":
                pen.Reset();
                break;
            case "drag":
                pen.BeginDrag();
                break;
            default:
                Assert.True(pen.Nudge(Key.Right, resizes: how == "shift-key"));
                pen.Commit();
                break;
        }
    }

    private PenGuard Guard() => new(_clock, () => _lastPenInputUs);

    [Fact]
    public void A_disk_that_hangs_holds_up_neither_the_choice_nor_the_pen()
    {
        using var disk = new HangingDisk();
        var pen = Model(disk.Write);

        pen.ChooseFeel(PenFeel.Firm);

        Assert.False(disk.GaveUp, "The choice waited for the disk.");
        Assert.Equal(PenFeel.Firm, _applied[^1].Feel);
        Assert.False(pen.FinishSaving(TimeSpan.Zero));

        disk.Answer();
        Assert.True(pen.FinishSaving(Patience));
    }

    [Fact]
    public void Saves_go_one_at_a_time_and_the_latest_choice_wins()
    {
        using var disk = new HangingDisk();
        var pen = Model(disk.Write);
        pen.ChooseFeel(PenFeel.Firm);
        disk.WaitUntilAsked();

        pen.ChooseFeel(PenFeel.Soft);
        pen.ChooseSize(0.5);
        disk.Answer();

        Assert.True(pen.FinishSaving(Patience));
        Assert.Equal(
            [
                PenSettings.Default with { Feel = PenFeel.Firm },
                PenSettings.Default with { Feel = PenFeel.Soft, Area = DrawingArea.Centred(0.5) },
            ],
            disk.Written);
        Assert.Equal(1, disk.MostAtOnce);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_save_that_fails_later_is_shown_at_the_next_look(bool throws)
    {
        using var disk = new HangingDisk { Fails = !throws, Throws = throws };
        var pen = Model(disk.Write);
        pen.ChooseFeel(PenFeel.Firm);
        Assert.Null(pen.Problem);
        var changed = Changes(pen);

        disk.Answer();
        Assert.False(pen.FinishSaving(Patience));
        pen.Refresh();

        Assert.Equal(NotSaved, pen.Problem);
        Assert.Equal([nameof(PenModel.Problem)], changed);

        (disk.Fails, disk.Throws) = (false, false);
        pen.Leave();
        Assert.True(pen.FinishSaving(Patience));
        pen.Refresh();
        Assert.Null(pen.Problem);
    }

    [Fact]
    public void A_save_that_takes_long_is_said_until_it_succeeds()
    {
        using var disk = new HangingDisk();
        var pen = Model(disk.Write);
        pen.ChooseFeel(PenFeel.Firm);
        disk.WaitUntilAsked();

        _clock.NowMicros += 2 * SecondUs;
        pen.Refresh();
        Assert.Null(pen.Problem);

        _clock.NowMicros += 1;
        pen.Refresh();
        Assert.Equal(
            "Still saving the last change to the pen settings. If Umbrapen closes now, it may be lost.", pen.Problem);

        disk.Answer();
        Assert.True(pen.FinishSaving(Patience));
        pen.Refresh();
        Assert.Null(pen.Problem);
    }

    [Fact]
    public void A_last_save_that_failed_is_not_finished()
    {
        var pen = new PenModel(
            _path, Monitor, _applied.Add, Guard(), write: (_, _) => false, runSave: save => save());

        pen.ChooseFeel(PenFeel.Firm);

        Assert.False(pen.FinishSaving(TimeSpan.Zero));
    }

    [Fact]
    public void A_thread_that_cannot_start_counts_as_a_failed_save_and_the_next_one_works()
    {
        var starts = false;
        var pen = new PenModel(_path, Monitor, _applied.Add, Guard(), runSave: save =>
        {
            if (!starts)
                throw new InvalidOperationException("No thread");
            save();
        });

        pen.ChooseFeel(PenFeel.Firm);

        Assert.Equal(NotSaved, pen.Problem);
        Assert.False(pen.FinishSaving(TimeSpan.Zero));

        starts = true;
        pen.ChooseFeel(PenFeel.Soft);

        Assert.Null(pen.Problem);
        Assert.True(pen.FinishSaving(TimeSpan.Zero));
        Assert.Equal(PenFeel.Soft, SettingsFile.Read(_path, out _).Feel);
    }

    [Fact]
    public void Without_a_stand_in_the_real_file_is_written()
    {
        var pen = new PenModel(_path, Monitor, _applied.Add, Guard());

        pen.ChooseFeel(PenFeel.Firm);

        Assert.True(pen.FinishSaving(Patience));
        Assert.Equal(PenFeel.Firm, SettingsFile.Read(_path, out _).Feel);
    }

    private PenModel Model(Func<string, PenSettings, bool> write) =>
        new(_path, Monitor, _applied.Add, Guard(), write);

    private PenModel Model() =>
        new(_path, Monitor, _applied.Add, Guard(), runSave: save => save(), surface: () => _surface);

    /// <summary>A disk that answers only when told to.</summary>
    private sealed class HangingDisk : IDisposable
    {
        private readonly ManualResetEventSlim _answer = new();
        private readonly ManualResetEventSlim _asked = new();
        private int _atOnce;

        public List<PenSettings> Written { get; } = [];

        public int MostAtOnce { get; private set; }

        public bool Fails { get; set; }

        public bool Throws { get; set; }

        /// <summary>Whether a write stopped waiting for its answer.</summary>
        public bool GaveUp { get; private set; }

        public bool Write(string path, PenSettings settings)
        {
            MostAtOnce = Math.Max(MostAtOnce, Interlocked.Increment(ref _atOnce));
            _asked.Set();
            GaveUp |= !_answer.Wait(Patience);
            Written.Add(settings);
            Interlocked.Decrement(ref _atOnce);
            return Throws ? throw new InvalidOperationException("The disk broke") : !Fails;
        }

        public void WaitUntilAsked() => Assert.True(_asked.Wait(Patience));

        public void Answer() => _answer.Set();

        // The events stay: a write may still be waiting on them after a failed test.
        public void Dispose() => _answer.Set();
    }

    private sealed class Clock : IClock
    {
        public long NowMicros { get; set; }
    }
}
