using System.IO;
using System.Text;

namespace Umbrapen.App;

/// <summary>
/// The event log's file: the last 7 days, and never more than <see cref="MaxBytes"/>. It is open only while it is used.
/// Anyone may have changed it, so only lines that this program could have written count, and a link in the file's own
/// place isn't followed (<see cref="FileLinks"/> says what that leaves out). Its owner takes turns. Everything here may
/// throw.
/// </summary>
internal sealed class EventFile(string path)
{
    public const int MaxBytes = 256 * 1024;

    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    // What is left when it was full, so that it isn't written anew for every line after that.
    private const int BytesAfterFull = MaxBytes / 4 * 3;

    // The clock may be put back a little when Windows sets it. More than that, and the line would stay for too long.
    private static readonly TimeSpan MaxAhead = TimeSpan.FromMinutes(1);

    private readonly string _next = path + ".new";

    /// <summary>The events of the last 7 days, the oldest first.</summary>
    public IReadOnlyList<EventLine> Read(DateTime utcNow)
    {
        if (FileLinks.IsLink(path))
            throw new IOException("A link stands in the file's place.");
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            // Of a file that is larger than this program makes it, only the end.
            file.Seek(-Math.Min(file.Length, MaxBytes), SeekOrigin.End);
            var content = new byte[MaxBytes];
            var length = file.ReadAtLeast(content, content.Length, throwOnEndOfStream: false);
            var lines = new List<EventLine>();
            foreach (var text in Encoding.ASCII.GetString(content, 0, length).Split('\n'))
            {
                if (EventLine.TryRead(text, out var line) && line.At > utcNow - MaxAge && line.At <= utcNow + MaxAhead)
                    lines.Add(line);
            }

            return lines;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
    }

    public void Add(EventLine line, DateTime utcNow)
    {
        if (FileLinks.IsLink(path))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = Encoding.ASCII.GetBytes(line.Written() + "\n");
        if (new FileInfo(path) is { Exists: true } before && before.Length + bytes.Length + 1 > MaxBytes)
            Trim(utcNow);
        using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        // After a line that a power cut left unfinished, this one begins a new one.
        if (file.Length > 0)
        {
            file.Seek(-1, SeekOrigin.End);
            if (file.ReadByte() != '\n')
                file.WriteByte((byte)'\n');
        }

        file.Write(bytes);
    }

    /// <summary>Takes out what is older than 7 days, what can't be read, and the oldest when it is nearly full.</summary>
    public void Trim(DateTime utcNow)
    {
        if (FileLinks.IsLink(path) || new FileInfo(path) is not { Exists: true } before)
            return;
        var lines = Read(utcNow).Select(line => line.Written() + "\n").ToList();
        var length = lines.Sum(line => line.Length);
        // No room for one more line, and perhaps the end of a torn one.
        var isFull = length + EventLine.MaxLength + 2 > MaxBytes;
        if (length == before.Length && !isFull)
            return;
        var first = 0;
        for (; isFull && length > BytesAfterFull; first++)
            length -= lines[first].Length;
        // A link in its place goes, and not what it leads to.
        File.Delete(_next);
        using (var file = new FileStream(_next, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            file.Write(Encoding.ASCII.GetBytes(string.Concat(lines.Skip(first))));
        File.Move(_next, path, overwrite: true);
    }

    /// <summary>Deletes it. Of a link, only the link.</summary>
    public void Delete()
    {
        // Nothing to delete is fine, and so is no folder.
        if (!Directory.Exists(Path.GetDirectoryName(path)))
            return;
        File.Delete(_next);
        File.Delete(path);
    }
}
