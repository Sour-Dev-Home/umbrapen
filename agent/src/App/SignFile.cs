#if DEBUG
using System.IO;
using System.Text.Json;

namespace Umbrapen.App;

/// <summary>
/// Remembers where the user put the sign, in a small file in Umbrapen's folder. The place is worth no question
/// and no message: a file that can't be used means the middle, and one that can't be written is tried at the next move.
/// </summary>
internal sealed class SignFile
{
    private const int Schema = 1;
    private const string Top = "top";
    private const string Bottom = "bottom";

    // What is written takes under 100 bytes.
    private const int MaxBytes = 1024;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _path;
    private readonly Action<Action> _run;
    private readonly Lock _writes = new();
    private readonly Lock _gate = new();
    private SignPlace _place;

    /// <param name="path">The file. It is read here, once.</param>
    /// <param name="run">Runs the writing. Null means another thread, so that a disk that hangs doesn't hold up "Stop".</param>
    public SignFile(string path, Action<Action>? run = null)
    {
        (_path, _run) = (path, run ?? (work => _ = Task.Run(work)));
        _place = Read(path) ?? SignPlace.Middle;
    }

    /// <summary>Where the sign goes.</summary>
    public SignPlace Place
    {
        get
        {
            lock (_gate)
                return _place;
        }
    }

    /// <summary>Returns at once.</summary>
    public void Keep(SignPlace place)
    {
        lock (_gate)
            _place = place;
        _run(Write);
    }

    private static SignPlace? Read(string path)
    {
        var bytes = new byte[MaxBytes + 1];
        try
        {
            int length;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                length = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            return length <= MaxBytes
                && JsonSerializer.Deserialize<Content>(bytes.AsSpan(0, length), Json)
                    is { Schema: Schema, Edge: Top or Bottom, Along: >= 0 and <= 1 } read
                ? new SignPlace(read.Edge == Bottom, read.Along.Value)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    // One at a time, and each writes the latest place.
    private void Write()
    {
        lock (_writes)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                var place = Place;
                var next = _path + ".new";
                File.WriteAllBytes(next, JsonSerializer.SerializeToUtf8Bytes(
                    new Content(Schema, place.IsAtBottom ? Bottom : Top, place.Along), Json));
                File.Move(next, _path, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The sign stands where it was put, and only the next start puts it back.
            }
        }
    }

    // The file can lack any of these, or hold null.
    private sealed record Content(int? Schema, string? Edge, double? Along);
}
#endif
