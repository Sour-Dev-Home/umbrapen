using System.IO;

namespace Umbrapen.App.Tests;

/// <summary>A file that another program, such as a virus scanner, or another thread may still have open for a moment.</summary>
internal static class BusyFile
{
    /// <summary>Opens it as soon as it is free, and fails with Windows' own error after ten seconds.</summary>
    public static FileStream WhenFree(Func<FileStream> open)
    {
        FileStream? file = null;
        DoWhenFree(() => file = open());
        return file!;
    }

    /// <summary>
    /// The same for anything that may be done again after it failed. Windows calls a file in use "denied" when another one
    /// is to take its place.
    /// </summary>
    public static void DoWhenFree(Action use)
    {
        Exception? problem = null;
        if (!SpinWait.SpinUntil(TryUse, TimeSpan.FromSeconds(10)))
            throw new IOException("Still in use after ten seconds.", problem);

        bool TryUse()
        {
            try
            {
                use();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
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
    public void A_picture_is_saved_once_a_scanner_lets_go_of_the_old_one()
    {
        var scanner = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Throws<IOException>(() => File.Create(_path));

        // A thread of its own: on a busy PC the pool had none free to let go, for longer than the save waits.
        var letsGo = new Thread(() =>
        {
            Thread.Sleep(100);
            scanner.Dispose();
        });
        letsGo.Start();
        PageRenderer.Save([1, 2, 3], _path);
        letsGo.Join();

        Assert.Equal([1, 2, 3], File.ReadAllBytes(_path));
    }

    [Fact]
    public void Another_file_takes_its_place_once_a_scanner_lets_go()
    {
        var next = _path + ".new";
        File.WriteAllText(next, "new");
        var scanner = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Throws<UnauthorizedAccessException>(() => File.Move(next, _path, overwrite: true));

        var letsGo = new Thread(() =>
        {
            Thread.Sleep(100);
            scanner.Dispose();
        });
        letsGo.Start();
        BusyFile.DoWhenFree(() => File.Move(next, _path, overwrite: true));
        letsGo.Join();

        Assert.Equal("new", File.ReadAllText(_path));
    }
}
