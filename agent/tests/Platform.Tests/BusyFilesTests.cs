using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Tests;

public sealed class BusyFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("umbrapen-test-").FullName;
    private readonly string _path;
    private readonly List<int> _waits = [];
    private FileStream? _scanner;

    public BusyFilesTests()
    {
        _path = Path.Combine(_folder, "file");
        File.WriteAllText(_path, "old");
        File.WriteAllText(_path + ".next", "new");
        // As a scanner opens it: others may read it, and nobody may change it.
        _scanner = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    public void Dispose()
    {
        _scanner?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_file_is_replaced_once_a_scanner_lets_go_of_it(int waits)
    {
        BusyFiles.Replace(_path + ".next", _path, LetsGoAfter(waits));

        Assert.Equal("new", File.ReadAllText(_path));
        Assert.Equal(waits, _waits.Count);
    }

    [Fact]
    public void It_gives_up_after_a_tenth_of_a_second_and_leaves_the_old_file()
    {
        var problem = Record.Exception(() => BusyFiles.Replace(_path + ".next", _path, _waits.Add));

        Assert.True(problem is IOException or UnauthorizedAccessException);
        Assert.Equal(100, _waits.Sum());
        LetGo();
        Assert.Equal("old", File.ReadAllText(_path));
    }

    [Fact]
    public void A_free_file_is_changed_without_waiting()
    {
        LetGo();

        BusyFiles.Replace(_path + ".next", _path, _waits.Add);

        Assert.Empty(_waits);
    }

    [Fact]
    public void The_devices_are_saved_although_a_scanner_has_the_file_for_a_moment() =>
        Assert.True(DeviceFile.TryWrite(_path, [], LetsGoAfter(1)));

    [Fact]
    public void The_settings_are_saved_although_a_scanner_has_the_file_for_a_moment() =>
        Assert.True(SettingsFile.TryWrite(_path, PenSettings.Default, LetsGoAfter(1)));

    private Action<int> LetsGoAfter(int waits) => wait =>
    {
        _waits.Add(wait);
        if (_waits.Count == waits)
            LetGo();
    };

    private void LetGo()
    {
        _scanner?.Dispose();
        _scanner = null;
    }
}
