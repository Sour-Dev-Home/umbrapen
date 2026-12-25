#if DEBUG
using System.IO;
using System.Text;

namespace Umbrapen.App;

/// <summary>A small text file that begins afresh when it is full.</summary>
internal sealed class StrokeFile(string path)
{
    public const int MaxBytes = 256 * 1024;

    /// <summary>
    /// Adds a line. The file is open only meanwhile, so that it can be read and deleted at any time. Nothing is written
    /// when a symbolic link stands in its place (<see cref="FileLinks"/> says what that leaves out).
    /// </summary>
    public void Add(string line)
    {
        if (FileLinks.IsLink(path))
            return;
        var bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);
        using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        if (file.Length + bytes.Length > MaxBytes)
            file.SetLength(0);
        file.Seek(0, SeekOrigin.End);
        file.Write(bytes);
    }
}
#endif
