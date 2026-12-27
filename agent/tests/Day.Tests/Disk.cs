using System.IO;
using System.Runtime.InteropServices;
using Umbrapen.App;

namespace Umbrapen.Day.Tests;

/// <summary>Where Umbrapen was when it was killed while it saved a file.</summary>
internal enum KillPoint
{
    /// <summary>The new file is only half written.</summary>
    WhileWriting,

    /// <summary>The new file is whole, and the old one still has its name.</summary>
    BeforeReplacing,

    /// <summary>The new file is in place, and nobody has heard of it yet.</summary>
    AfterReplacing,
}

/// <summary>
/// The day's folder, on the real disk and with the program's real files, but apart from the user's. It can put the
/// files as a kill in the middle of a save leaves them.
/// </summary>
internal sealed partial class Disk : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("umbrapen-day-").FullName;

    public string Devices => Path.Combine(_folder, "devices.dat");

    public string Settings => Path.Combine(_folder, "settings.json");

    public string Events => Path.Combine(_folder, EventLog.FileName);

    public string Delay => Path.Combine(_folder, "delay");

    /// <summary>
    /// Runs a save and then leaves the disk as a kill at that point would have. A save that changes the old file itself
    /// instead of replacing it is found by a second name of that file, and is then cut off halfway, as a kill would.
    /// </summary>
    /// <param name="path">The file that is saved.</param>
    /// <param name="save">Saves it once.</param>
    /// <param name="point">Where the kill comes.</param>
    /// <returns>Whether there was a save.</returns>
    public static bool CutOff(string path, Action save, KillPoint point)
    {
        var (other, half) = (path + ".link", path + ".new");
        var before = File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (before is not null && !CreateHardLink(other, path, 0))
            throw new IOException("No second name for the file.", Marshal.GetLastPInvokeError());
        try
        {
            save();
            var after = File.Exists(path) ? File.ReadAllBytes(path) : [];
            if (before is not null && after.AsSpan().SequenceEqual(before))
                return false;
            if (before is not null && !File.ReadAllBytes(other).AsSpan().SequenceEqual(before))
                File.WriteAllBytes(path, after[..(after.Length / 2)]);
            else if (point != KillPoint.AfterReplacing)
                PutBack(path, before, half, point == KillPoint.WhileWriting ? after[..(after.Length / 2)] : after);
            return true;
        }
        finally
        {
            File.Delete(other);
        }
    }

    /// <summary>Another program has the file open, so that it can be read but not replaced.</summary>
    public static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    /// <summary>
    /// The same for a moment: it lets go as soon as the program has written its new file, which it then can't put in
    /// place at once.
    /// </summary>
    public static void HoldForAMoment(string path, Action save)
    {
        using var hold = Hold(path);
        using var isOver = new ManualResetEventSlim();
        var next = path + ".new";
        File.Delete(next);
        var scanner = new Thread(() =>
        {
            while (!File.Exists(next) && !isOver.Wait(1))
            {
            }

            hold.Dispose();
        });
        scanner.Start();
        save();
        isOver.Set();
        scanner.Join();
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static void PutBack(string path, byte[]? before, string half, byte[] written)
    {
        File.WriteAllBytes(half, written);
        if (before is null)
            File.Delete(path);
        else
            File.WriteAllBytes(path, before);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLink(string name, string existing, nint security);
}
