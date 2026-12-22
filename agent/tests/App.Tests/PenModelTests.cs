using System.IO;
using System.Windows.Input;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

/// <summary>The pen page's behaviour, with a real settings file.</summary>
public sealed class PenModelTests : IDisposable
{
    private static readonly PenRegion Monitor = new(0, 0, 1920, 1080);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly string _path;
    private readonly List<PenSettings> _applied = [];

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
        var pen = new PenModel(_path, new PenRegion(0, 0, width, height), _applied.Add);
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
        Assert.Equal([PenSettings.Default], _applied);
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
        Assert.Equal([new PenSettings(PenFeel.Firm, DrawingArea.Centred(0.5))], _applied);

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

    private PenModel Model() => new(_path, Monitor, _applied.Add);
}
