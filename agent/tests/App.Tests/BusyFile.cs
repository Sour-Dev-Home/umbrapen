using System.IO;

namespace Umbrapen.App.Tests;

/// <summary>A file that another program, such as a virus scanner, or another thread may still have open for a moment.</summary>
internal static class BusyFile
{
    /// <summary>Opens it as soon as it is free, and fails with Windows' own error after ten seconds.</summary>
    public static FileStream WhenFree(Func<FileStream> open)
    {
        FileStream? file = null;
        IOException? problem = null;
        _ = SpinWait.SpinUntil(TryOpen, TimeSpan.FromSeconds(10));
        return file ?? throw new IOException("Still in use after ten seconds.", problem);

        bool TryOpen()
        {
            try
            {
                file = open();
                return true;
            }
            catch (IOException e)
            {
                problem = e;
                return false;
            }
        }
    }
}

public sealed class BusyFileTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task A_picture_is_saved_once_a_scanner_lets_go_of_the_old_one()
    {
        var scanner = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Throws<IOException>(() => File.Create(_path));

        var saved = Task.Run(() => PageRenderer.Save([1, 2, 3], _path), TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await scanner.DisposeAsync();
        await saved;

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken));
    }
}
