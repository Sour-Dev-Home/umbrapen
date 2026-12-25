using System.IO;

namespace Umbrapen.App;

/// <summary>
/// Finds a symbolic link, or another reparse point, in the place of the program's own file: at the last part of its
/// path only. A hard link looks like any other file and isn't found, and neither is a folder on the way that leads
/// somewhere else. Who can make those here can already change the user's files.
/// </summary>
internal static class FileLinks
{
    /// <summary>
    /// Whether a reparse point stands there now. False for an ordinary file, for a hard link, and for nothing.
    /// </summary>
    public static bool IsLink(string path)
    {
        // Of the link itself, not of what it leads to. All bits are set when nothing is there.
        var attributes = new FileInfo(path).Attributes;
        return attributes != (FileAttributes)(-1) && (attributes & FileAttributes.ReparsePoint) != 0;
    }
}
