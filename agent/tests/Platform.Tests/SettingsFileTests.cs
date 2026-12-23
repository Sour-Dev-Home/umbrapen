using System.Text;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Tests;

public sealed class SettingsFileTests : IDisposable
{
    private const string Area = """{"left":0.25,"top":0.5,"width":0.5,"height":0.25}""";

    // What is written for versions that had a drawing area: they refuse a file without one.
    private const string Whole = """{"left":0,"top":0,"width":1,"height":1}""";

    private static readonly PenSettings Chosen = new(PenFeel.Firm);

    private static readonly PenSettings AllOff = PenSettings.Default with
    {
        TapsUndo = false,
        ToolsFromIPad = false,
        ViewFromIPad = false,
        ViewByOneFinger = false,
    };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly string _path;

    public SettingsFileTests() => _path = Path.Combine(_folder, "settings", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Without_a_file_everything_is_as_it_came()
    {
        var read = SettingsFile.Read(_path, out var wasUnreadable);

        Assert.Equal(PenSettings.Default, read);
        Assert.Equal(
            (true, true, true, true), (read.TapsUndo, read.ToolsFromIPad, read.ViewFromIPad, read.ViewByOneFinger));
        Assert.False(wasUnreadable);
    }

    [Theory]
    [InlineData(PenFeel.Soft)]
    [InlineData(PenFeel.Normal)]
    [InlineData(PenFeel.Firm)]
    public void What_was_saved_is_read_back(PenFeel feel)
    {
        var settings = Chosen with { Feel = feel };

        Assert.True(SettingsFile.TryWrite(_path, settings));

        Assert.Equal(settings, SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Fact]
    public void The_file_is_json_with_a_schema_and_is_replaced_as_a_whole()
    {
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default));
        Assert.True(SettingsFile.TryWrite(_path, Chosen));

        Assert.Equal(
            $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Whole}},"tapsUndo":false,"toolsFromIPad":false"""
                + ""","viewFromIPad":false,"viewByOneFinger":false}""",
            File.ReadAllText(_path));
        Assert.Equal([_path], Directory.GetFiles(Path.GetDirectoryName(_path)!));
    }

    [Theory]
    [InlineData(Area)]
    [InlineData("null")]
    [InlineData("""{"left":0.9,"top":-1,"width":"a","height":1e999}""")]
    [InlineData("7")]
    [InlineData(null)]
    public void An_old_drawing_area_is_ignored_and_costs_no_other_setting(string? area)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var written = area is null ? "" : $"\"drawingArea\":{area},";
        File.WriteAllText(
            _path,
            $$"""{"schema":1,"penFeel":"firm",{{written}}"tapsUndo":true,"toolsFromIPad":false,"viewFromIPad":false}""");

        Assert.Equal(Chosen with { TapsUndo = true }, SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
        Assert.False(File.Exists(_path + ".unreadable"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_finger_follows_the_choice_for_two_in_a_file_from_before_its_switch(bool isOn)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var written = isOn ? "true" : "false";
        File.WriteAllText(
            _path, $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}},"viewFromIPad":{{written}}}""");

        var read = SettingsFile.Read(_path, out _);

        // Who said no to moving the view by finger has said no to this too.
        Assert.Equal((isOn, isOn), (read.ViewFromIPad, read.ViewByOneFinger));
    }

    [Fact]
    public void The_tap_switch_is_saved_and_is_off_in_a_file_without_it()
    {
        Assert.True(SettingsFile.TryWrite(_path, Chosen with { TapsUndo = true }));
        Assert.True(SettingsFile.Read(_path, out _).TapsUndo);

        File.WriteAllText(_path, $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}}}""");

        // No switch for the taps: off. None for the buttons and the view: on, as nobody ever chose.
        Assert.Equal(
            Chosen with { ToolsFromIPad = true, ViewFromIPad = true, ViewByOneFinger = true },
            SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_switch_for_one_finger_is_saved_apart_and_a_saved_choice_stays(bool isOn)
    {
        var settings = Chosen with { ViewFromIPad = !isOn, ViewByOneFinger = isOn };

        Assert.True(SettingsFile.TryWrite(_path, settings));

        Assert.Equal(settings, SettingsFile.Read(_path, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_switch_for_the_view_is_saved_apart_and_a_saved_choice_stays(bool isOn)
    {
        var settings = Chosen with { ToolsFromIPad = !isOn, ViewFromIPad = isOn };

        Assert.True(SettingsFile.TryWrite(_path, settings));

        Assert.Equal(settings, SettingsFile.Read(_path, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_switch_for_the_iPads_buttons_is_saved_apart_and_a_saved_choice_stays(bool isOn)
    {
        var settings = Chosen with { TapsUndo = !isOn, ToolsFromIPad = isOn };

        Assert.True(SettingsFile.TryWrite(_path, settings));

        Assert.Equal(settings, SettingsFile.Read(_path, out _));
    }

    [Fact]
    public void A_file_from_before_the_iPads_buttons_has_them_on()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // A file of the version that had the taps' switch only.
        File.WriteAllText(
            _path, $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}},"tapsUndo":true}""");

        Assert.Equal(
            Chosen with { TapsUndo = true, ToolsFromIPad = true, ViewFromIPad = true, ViewByOneFinger = true },
            SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Theory]
    [InlineData(PenFeel.Custom)]
    [InlineData(PenFeel.Soft)]
    public void The_users_own_curve_is_read_back_also_while_another_feel_is_chosen(PenFeel feel)
    {
        var settings = Chosen with { Feel = feel, Custom = new PressureCurve(0.07f, 0.83f, 1.2345678f) };

        Assert.True(SettingsFile.TryWrite(_path, settings));

        Assert.Equal(settings, SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Fact]
    public void An_older_version_reads_a_file_with_an_own_curve_as_the_normal_feel()
    {
        Assert.True(SettingsFile.TryWrite(
            _path, Chosen with { Feel = PenFeel.Custom, Custom = new PressureCurve(0.05f, 0.9f, 1.5f) }));

        // The three names are all that older versions take. They skip properties they don't know.
        Assert.Equal(
            $$"""{"schema":1,"penFeel":"normal","drawingArea":{{Whole}},"tapsUndo":false,"toolsFromIPad":false"""
                + ""","viewFromIPad":false,"viewByOneFinger":false"""
                + ""","customCurve":{"start":0.05,"end":0.9,"power":1.5,"inUse":true}}""",
            File.ReadAllText(_path));
    }

    [Theory]
    [InlineData(PenFeel.Custom)]
    [InlineData(PenFeel.Firm)]
    public void The_users_points_are_read_back_exactly(PenFeel feel)
    {
        var curve = new PressureCurve(0.07f, 0.83f, 1.8f).WithPoints(
            [new(0.1f, 0.05f), new(0.2f, 1 / 3f), new(0.3f, 0.4f), new(0.4f, 0.5f), new(0.5f, 0.6f), new(2 / 3f, 0.7f)]);
        var settings = Chosen with { Feel = feel, TapsUndo = true, Custom = curve };

        Assert.True(SettingsFile.TryWrite(_path, settings));

        var read = SettingsFile.Read(_path, out var wasUnreadable);
        Assert.Equal(settings, read);
        Assert.Equal(6, read.Custom?.Points?.Count);
        Assert.False(wasUnreadable);
        // Far under the most that is read.
        Assert.InRange(new FileInfo(_path).Length, 1, 1024);
    }

    [Fact]
    public void An_older_version_finds_every_number_it_needs_beside_the_points()
    {
        Assert.True(SettingsFile.TryWrite(
            _path,
            Chosen with
            {
                Feel = PenFeel.Custom,
                Custom = new PressureCurve(0.05f, 0.9f, 1.5f).WithPoints([new(0.25f, 0.125f), new(0.5f, 0.75f)]),
            }));

        // The version before the points wants these four, and skips "points" as it skips any name it doesn't know.
        Assert.Equal(
            $$"""{"schema":1,"penFeel":"normal","drawingArea":{{Whole}},"tapsUndo":false,"toolsFromIPad":false"""
                + ""","viewFromIPad":false,"viewByOneFinger":false"""
                + ""","customCurve":{"start":0.05,"end":0.9,"power":1.5,"inUse":true"""
                + ""","points":[{"along":0.25,"up":0.125},{"along":0.5,"up":0.75}]}}""",
            File.ReadAllText(_path));
    }

    [Fact]
    public void A_curve_from_before_the_points_is_read_as_the_same_curve()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(
            _path,
            $$"""{"schema":1,"penFeel":"normal","drawingArea":{{Area}},"tapsUndo":true,"toolsFromIPad":true"""
                + ""","customCurve":{"start":0.05,"end":0.9,"power":1.5,"inUse":true}}""");

        var curve = SettingsFile.Read(_path, out _).Curve;

        Assert.Equal(new PressureCurve(0.05f, 0.9f, 1.5f), curve);
        Assert.Null(curve.Points);
        // What that version worked out.
        for (var pressure = 0.06f; pressure < 0.9f; pressure += 0.01f)
            Assert.Equal(MathF.Pow((pressure - 0.05f) / (0.9f - 0.05f), 1.5f), curve.Apply(pressure));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("1")]
    [InlineData("[null]")]
    [InlineData("[{}]")]
    [InlineData("""[{"along":0.5}]""")]
    [InlineData("""[{"up":0.5}]""")]
    [InlineData("""[{"along":0.5,"up":null}]""")]
    [InlineData("""[{"along":"0.5","up":0.5}]""")]
    [InlineData("""[{"along":NaN,"up":0.5}]""")]
    [InlineData("""[{"along":0.5,"up":1e999}]""")]
    [InlineData("""[{"along":0.5,"up":-1e999}]""")]
    [InlineData("""[{"along":0.5,"up":1.2}]""")]
    [InlineData("""[{"along":-0.5,"up":0.5}]""")]
    [InlineData("""[{"along":0.01,"up":0.5}]""")]
    [InlineData("""[{"along":0.6,"up":0.5},{"along":0.5,"up":0.6}]""")]
    [InlineData("""[{"along":0.5,"up":0.6},{"along":0.6,"up":0.5}]""")]
    [InlineData("""[{"along":0.5,"up":0.5},{"along":0.51,"up":0.6}]""")]
    [InlineData("""
        [{"along":0.1,"up":0.1},{"along":0.2,"up":0.2},{"along":0.3,"up":0.3},{"along":0.4,"up":0.4},
        {"along":0.5,"up":0.5},{"along":0.6,"up":0.6},{"along":0.7,"up":0.7}]
        """)]
    public void Points_that_are_no_curve_break_the_file(string points) => AssertSetAside(Encoding.UTF8.GetBytes(
        $$"""{"schema":1,"penFeel":"normal","drawingArea":{{Area}},"tapsUndo":true,"toolsFromIPad":true"""
            + $$$""","customCurve":{"start":0,"end":1,"power":1,"inUse":false,"points":{{{points}}}}}"""));

    [Theory]
    [InlineData("soft", PenFeel.Soft)]
    [InlineData("normal", PenFeel.Normal)]
    [InlineData("firm", PenFeel.Firm)]
    public void A_file_from_before_the_curve_keeps_its_feel(string name, PenFeel feel)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(
            _path,
            $$"""{"schema":1,"penFeel":"{{name}}","drawingArea":{{Area}},"tapsUndo":true,"toolsFromIPad":false}""");

        Assert.Equal(
            Chosen with { Feel = feel, TapsUndo = true, Custom = null, ViewFromIPad = true, ViewByOneFinger = true },
            SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Theory]
    [InlineData("""{"start":0.26,"end":1,"power":1,"inUse":true}""")]
    [InlineData("""{"start":-0.1,"end":1,"power":1,"inUse":true}""")]
    [InlineData("""{"start":0,"end":0.3,"power":1,"inUse":true}""")]
    [InlineData("""{"start":0,"end":1.1,"power":1,"inUse":true}""")]
    [InlineData("""{"start":0,"end":1,"power":0,"inUse":true}""")]
    [InlineData("""{"start":0,"end":1,"power":5,"inUse":true}""")]
    [InlineData("""{"start":0,"end":1,"power":1e999,"inUse":true}""")]
    [InlineData("""{"start":NaN,"end":1,"power":1,"inUse":true}""")]
    [InlineData("""{"start":"0","end":1,"power":1,"inUse":true}""")]
    [InlineData("""{"start":0,"end":1,"power":1}""")]
    [InlineData("""{"start":0,"end":1,"inUse":true}""")]
    [InlineData("""{"end":1,"power":1,"inUse":true}""")]
    [InlineData("""{"start":0,"power":1,"inUse":true}""")]
    [InlineData("""{"start":0,"end":1,"power":9,"inUse":false}""")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("1")]
    public void A_curve_that_is_no_curve_breaks_the_file(string curve) => AssertSetAside(Encoding.UTF8.GetBytes(
        $$"""{"schema":1,"penFeel":"normal","drawingArea":{{Area}},"tapsUndo":true,"customCurve":{{curve}}}"""));

    [Fact]
    public void The_name_custom_is_no_feel_in_the_file() => AssertSetAside(Encoding.UTF8.GetBytes(
        $$"""{"schema":1,"penFeel":"custom","drawingArea":{{Area}},"tapsUndo":true}"""));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"schema":1,"drawingArea":AREA}""")]
    [InlineData("""{"penFeel":"firm","drawingArea":AREA}""")]
    [InlineData("""{"schema":2,"penFeel":"firm","drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":"hard","drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":2,"drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":null,"drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":NaN,"top":0,"width":1,"height":1}}""")]
    public void A_broken_file_means_the_defaults_and_is_kept(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content.Replace("AREA", Area, StringComparison.Ordinal));

        AssertSetAside(bytes);
    }

    [Fact]
    public void Bytes_that_are_no_text_are_broken_too() =>
        AssertSetAside([.. """{"schema":1,"penFeel":" """u8, 0xFF, 0xFE, .. "\"}"u8]);

    [Fact]
    public void An_oversized_file_is_broken_even_when_it_reads_well()
    {
        var padded = $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}}}""" + new string(' ', 5_000);

        AssertSetAside(Encoding.UTF8.GetBytes(padded));
    }

    [Fact]
    public void A_file_that_cannot_be_opened_means_the_defaults()
    {
        Assert.True(SettingsFile.TryWrite(_path, Chosen));
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // The user may have switched them off, so all are off when nobody can tell.
            Assert.Equal(AllOff, SettingsFile.Read(_path, out var wasUnreadable));
            Assert.True(wasUnreadable);
        }

        Assert.Equal(Chosen, SettingsFile.Read(_path, out _));
    }

    [Fact]
    public void A_save_that_fails_says_so_and_leaves_the_old_file()
    {
        Assert.True(SettingsFile.TryWrite(_path, Chosen));
        Directory.CreateDirectory(_path + ".new");

        Assert.False(SettingsFile.TryWrite(_path, PenSettings.Default));
        Assert.Equal(Chosen, SettingsFile.Read(_path, out _));
    }

    private void AssertSetAside(byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllBytes(_path, content);

        // The user may have switched them off, so all are off when nobody can tell.
        Assert.Equal(AllOff, SettingsFile.Read(_path, out var wasUnreadable));

        Assert.True(wasUnreadable);
        Assert.False(File.Exists(_path));
        Assert.Equal(content, File.ReadAllBytes(_path + ".unreadable"));
        // Still off at the next start, when nothing was saved meanwhile.
        var again = SettingsFile.Read(_path, out var isUnreadableAgain);
        Assert.Equal((false, false), (again.TapsUndo, again.ToolsFromIPad));
        Assert.False(isUnreadableAgain);
        // A new file takes its place, and the broken one stays.
        Assert.True(SettingsFile.TryWrite(_path, Chosen));
        Assert.Equal(Chosen, SettingsFile.Read(_path, out _));
        Assert.True(File.Exists(_path + ".unreadable"));
    }
}
