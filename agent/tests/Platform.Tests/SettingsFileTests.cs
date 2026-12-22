using System.Text;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Tests;

public sealed class SettingsFileTests : IDisposable
{
    private const string Area = """{"left":0.25,"top":0.5,"width":0.5,"height":0.25}""";

    private static readonly PenSettings Chosen = new(PenFeel.Firm, new DrawingArea(0.25, 0.5, 0.5, 0.25));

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
        Assert.Equal((true, false), (read.TapsUndo, read.ToolsFromIPad));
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
            $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}},"tapsUndo":false,"toolsFromIPad":false}""",
            File.ReadAllText(_path));
        Assert.Equal([_path], Directory.GetFiles(Path.GetDirectoryName(_path)!));
    }

    [Fact]
    public void The_tap_switch_is_saved_and_is_off_in_a_file_without_it()
    {
        Assert.True(SettingsFile.TryWrite(_path, Chosen with { TapsUndo = true }));
        Assert.True(SettingsFile.Read(_path, out _).TapsUndo);

        File.WriteAllText(_path, $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}}}""");

        Assert.Equal(Chosen, SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Fact]
    public void The_switch_for_the_iPads_buttons_is_saved_apart_and_is_off_in_a_file_without_it()
    {
        Assert.True(SettingsFile.TryWrite(_path, Chosen with { ToolsFromIPad = true }));
        Assert.Equal(Chosen with { ToolsFromIPad = true }, SettingsFile.Read(_path, out _));

        // A file of the version that had the taps' switch only.
        File.WriteAllText(
            _path, $$"""{"schema":1,"penFeel":"firm","drawingArea":{{Area}},"tapsUndo":true}""");

        Assert.Equal(Chosen with { TapsUndo = true }, SettingsFile.Read(_path, out var wasUnreadable));
        Assert.False(wasUnreadable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"schema":1,"penFeel":"firm"}""")]
    [InlineData("""{"schema":1,"drawingArea":AREA}""")]
    [InlineData("""{"penFeel":"firm","drawingArea":AREA}""")]
    [InlineData("""{"schema":2,"penFeel":"firm","drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":"hard","drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":2,"drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":null,"drawingArea":AREA}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":null}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":0,"top":0,"width":1}}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":"0","top":0,"width":1,"height":1}}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":0,"top":0,"width":0.1,"height":1}}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":0.9,"top":0,"width":0.5,"height":1}}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":-1,"top":0,"width":0.5,"height":1}}""")]
    [InlineData("""{"schema":1,"penFeel":"firm","drawingArea":{"left":0,"top":0,"width":1e999,"height":1}}""")]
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
            // The user may have switched the taps off, so they are off when nobody can tell.
            Assert.Equal(
                PenSettings.Default with { TapsUndo = false }, SettingsFile.Read(_path, out var wasUnreadable));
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

        // The user may have switched the taps off, so they are off when nobody can tell.
        Assert.Equal(PenSettings.Default with { TapsUndo = false }, SettingsFile.Read(_path, out var wasUnreadable));

        Assert.True(wasUnreadable);
        Assert.False(File.Exists(_path));
        Assert.Equal(content, File.ReadAllBytes(_path + ".unreadable"));
        // Still off at the next start, when nothing was saved meanwhile.
        Assert.False(SettingsFile.Read(_path, out var isUnreadableAgain).TapsUndo);
        Assert.False(isUnreadableAgain);
        // A new file takes its place, and the broken one stays.
        Assert.True(SettingsFile.TryWrite(_path, Chosen));
        Assert.Equal(Chosen, SettingsFile.Read(_path, out _));
        Assert.True(File.Exists(_path + ".unreadable"));
    }
}
