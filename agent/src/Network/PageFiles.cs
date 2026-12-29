#if DEBUG
using System.Collections.Frozen;

namespace Umbrapen.Network;

/// <summary>
/// The built page, in development builds only: a fixed list of files, read once. A request's path is only ever looked up in the list, so it can't
/// reach anything else on the disk.
/// </summary>
internal static class PageFiles
{
    // What the page's build produces; anything else in the folder, such as a source map, isn't served.
    private static readonly FrozenDictionary<string, string> ContentTypes = new Dictionary<string, string>
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Path of a request to the file behind it. "/" is the index page.</summary>
    /// <exception cref="FileNotFoundException">The folder has no index.html.</exception>
    public static FrozenDictionary<string, (byte[] Bytes, string ContentType)> Read(string folder)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
        };
        var files = new Dictionary<string, (byte[], string)>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(folder, "*", options))
        {
            if (ContentTypes.TryGetValue(Path.GetExtension(file), out var type))
                files["/" + Path.GetRelativePath(folder, file).Replace('\\', '/')] = (File.ReadAllBytes(file), type);
        }

        if (!files.TryGetValue("/index.html", out var index))
            throw new FileNotFoundException("The page folder has no index.html.");
        files["/"] = index;
        return files.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
#endif
