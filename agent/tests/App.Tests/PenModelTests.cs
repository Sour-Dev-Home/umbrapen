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

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly string _path;
    private readonly List<PenSettings> _applied = [];
    private readonly Clock _clock = new() { NowMicros = 100 * SecondUs };
    private long? _lastPenInputUs;

    public PenModelTests() => _path = Path.Combine(_folder, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_saved_settings_are_shown_and_given_to_the_pen_at_the_start()
    {
        var saved = new PenSettings(PenFeel.Soft, ViewByOneFinger: true);
        Assert.True(SettingsFile.TryWrite(_path, saved));

        var pen = Model();

        Assert.Equal([saved], _applied);
        Assert.Equal((PenFeel.Soft, true, false), (pen.Feel, pen.IsOneFingerOn, pen.IsViewOn));
        Assert.Equal((true, false, false), (pen.IsSoft, pen.IsNormal, pen.IsFirm));
        Assert.False(pen.WasUnreadable);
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
    public void One_finger_moves_the_view_until_switched_off_apart_from_two_and_reset_switches_it_on()
    {
        var pen = Model();
        Assert.True(pen.IsOneFingerOn);
        var changed = Changes(pen);

        pen.IsOneFingerOn = false;

        Assert.Equal((false, true), (_applied[^1].ViewByOneFinger, _applied[^1].ViewFromIPad));
        Assert.False(SettingsFile.Read(_path, out _).ViewByOneFinger);
        Assert.Contains(nameof(PenModel.IsOneFingerOn), changed);
        Assert.False(Model().IsOneFingerOn);

        pen.Reset();

        Assert.True(pen.IsOneFingerOn);
        Assert.True(_applied[^1].ViewByOneFinger);
    }

    [Fact]
    public void The_pen_cannot_let_one_finger_move_the_view()
    {
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default with { ViewByOneFinger = false }));
        var pen = Model();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;

        pen.IsOneFingerOn = true;

        Assert.False(pen.IsOneFingerOn);
        Assert.False(_applied[^1].ViewByOneFinger);
        Assert.Contains(nameof(PenModel.IsOneFingerOn), changed);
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
        var pen = new PenModel(_path, apply: chosen =>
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
    public void Reset_brings_everything_back_as_it_came()
    {
        var pen = Model();
        pen.ChooseFeel(PenFeel.Soft);
        pen.IsViewOn = false;

        pen.Reset();

        Assert.Equal(PenSettings.Default, _applied[^1]);
        Assert.Equal((PenFeel.Normal, true), (pen.Feel, pen.IsViewOn));
        Assert.Equal(PenSettings.Default, SettingsFile.Read(_path, out _));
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
    [InlineData(false)]
    [InlineData(true)]
    public void Leaving_gives_up_a_drag_and_keeps_a_key_pressed_before_it(bool drags)
    {
        var pen = Model();
        pen.CurveKey(Key.Enter);
        pen.CurveKey(Key.Up);
        var moved = pen.Curve;
        Assert.NotEqual(moved, _applied[^1].Curve);
        if (drags)
        {
            pen.HoldPoint(0);
            pen.PullPoint(0, 0.2);
        }

        pen.Leave();

        Assert.Equal((moved, moved), (pen.Curve, _applied[^1].Curve));
        Assert.Equal(moved, SettingsFile.Read(_path, out _).Curve);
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
    public void The_normal_feel_is_drawn_as_one_straight_line() =>
        Assert.Equal(2, CurveDrawing.Points(PressureCurve.Normal, 288, 144).Count);

    [Fact]
    public void A_save_that_failed_is_tried_again_even_for_the_same_choice()
    {
        var pen = Model();
        Directory.CreateDirectory(_path + ".new");
        pen.ChooseFeel(PenFeel.Firm);
        Directory.Delete(_path + ".new");
        _applied.Clear();

        pen.ChooseFeel(PenFeel.Firm);

        Assert.Null(pen.Problem);
        Assert.Equal(PenFeel.Firm, SettingsFile.Read(_path, out _).Feel);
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
        using (BusyFile.WhenFree(() => new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None)))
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
    [InlineData("reset")]
    public void A_change_waits_until_the_pen_was_still_for_2_s(string how)
    {
        var start = new PenSettings(PenFeel.Firm);
        Assert.True(SettingsFile.TryWrite(_path, start));
        var pen = Model();
        _applied.Clear();
        var changed = Changes(pen);
        _lastPenInputUs = _clock.NowMicros;
        _clock.NowMicros += (2 * SecondUs) - 1;

        Change(pen, how);

        Assert.Equal(PenFeel.Firm, pen.Feel);
        Assert.Empty(_applied);
        Assert.Equal(start, SettingsFile.Read(_path, out _));
        Assert.Equal("The pen was just used. Put it down, wait two seconds, then try again.", pen.PenHint);
        Assert.Contains(nameof(PenModel.PenHint), changed);

        _clock.NowMicros += 1;
        Change(pen, how);

        Assert.Null(pen.PenHint);
        Assert.NotEmpty(_applied);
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

    [Fact]
    public void Leaving_works_while_the_pen_is_used_and_takes_the_hint_away()
    {
        var pen = Model();
        pen.HoldLine(0.5);
        pen.PullPoint(0, 0.2);
        _lastPenInputUs = _clock.NowMicros;
        pen.ChooseFeel(PenFeel.Firm);
        Assert.NotNull(pen.PenHint);

        pen.Leave();

        Assert.False(pen.IsDraggingCurve);
        Assert.Equal(PenFeel.Normal, pen.Feel);
        Assert.Null(pen.PenHint);
    }

    [Fact]
    public void The_hint_goes_by_itself_once_the_pen_was_still_for_2_s()
    {
        var pen = Model();
        _lastPenInputUs = _clock.NowMicros;
        pen.ChooseFeel(PenFeel.Firm);
        var changed = Changes(pen);

        _clock.NowMicros += (2 * SecondUs) - 1;
        pen.Refresh();
        Assert.NotNull(pen.PenHint);
        _clock.NowMicros += 1;
        pen.Refresh();

        Assert.Null(pen.PenHint);
        Assert.Equal([nameof(PenModel.PenHint)], changed);
    }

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
            default:
                pen.Reset();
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
        pen.IsOneFingerOn = false;
        disk.Answer();

        Assert.True(pen.FinishSaving(Patience));
        Assert.Equal(
            [
                PenSettings.Default with { Feel = PenFeel.Firm },
                PenSettings.Default with { Feel = PenFeel.Soft, ViewByOneFinger = false },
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
            _path, _applied.Add, Guard(), write: (_, _) => false, runSave: save => save());

        pen.ChooseFeel(PenFeel.Firm);

        Assert.False(pen.FinishSaving(TimeSpan.Zero));
    }

    [Fact]
    public void A_thread_that_cannot_start_counts_as_a_failed_save_and_the_next_one_works()
    {
        var starts = false;
        var pen = new PenModel(_path, _applied.Add, Guard(), runSave: save =>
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
        var pen = new PenModel(_path, _applied.Add, Guard());

        pen.ChooseFeel(PenFeel.Firm);

        Assert.True(pen.FinishSaving(Patience));
        Assert.Equal(PenFeel.Firm, SettingsFile.Read(_path, out _).Feel);
    }

    private PenModel Model(Func<string, PenSettings, bool> write) =>
        new(_path, _applied.Add, Guard(), write);

    private PenModel Model() =>
        new(_path, _applied.Add, Guard(), runSave: save => save());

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
