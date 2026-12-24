#if DEBUG
using System.IO;
using System.Text;

namespace Umbrapen.App;

/// <summary>A small text file that begins afresh when it is full.</summary>
internal sealed class StrokeFile(string path)
{
    public const int MaxBytes = 256 * 1024;

    /// <summary>Whether a link or another reparse point stands there. False for an ordinary file, and for none.</summary>
    public static bool IsLink(string path)
    {
        // Of the link itself, not of what it leads to. All bits are set when nothing is there.
        var attributes = new FileInfo(path).Attributes;
        return attributes != (FileAttributes)(-1) && (attributes & FileAttributes.ReparsePoint) != 0;
    }

    /// <summary>
    /// Adds a line. The file is open only meanwhile, so that it can be read and deleted at any time. Nothing is written
    /// through a link, which could lead to any other file of the user's.
    /// </summary>
    public void Add(string line)
    {
        if (IsLink(path))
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
