using System.Text.Json;
using System.Text.Json.Serialization;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform;

/// <summary>
/// What the user chose, as JSON that a person can read (spec-v0 §8). It holds no secret: pairing keys have a file of
/// their own (<see cref="DeviceStore"/>).
/// </summary>
public static class SettingsFile
{
    private const int Schema = 1;

    // What is written takes under 800 bytes. The rest is room for a person who edits it.
    private const int MaxBytes = 4096;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// The settings in the file, the defaults when there is none, or <see cref="PenSettings.Unknown"/> when it can't be
    /// used, or couldn't at an earlier start with nothing saved since. A file that was read but not
    /// understood, too large or out of range is kept as <c>.unreadable</c> beside the new one. Never throws for what is
    /// in the file.
    /// </summary>
    /// <param name="path">The settings file.</param>
    /// <param name="wasUnreadable">Whether there is a file that couldn't be used, so that the user can be told.</param>
    public static PenSettings Read(string path, out bool wasUnreadable)
    {
        wasUnreadable = false;
        var content = new byte[MaxBytes + 1];
        int length;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            length = file.ReadAtLeast(content, content.Length, throwOnEndOfStream: false);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // A file set aside at an earlier start, and nothing saved since: the choice is still unknown.
            return File.Exists(path + ".unreadable") ? PenSettings.Unknown : PenSettings.Default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left where it is: nothing says that the file is at fault.
            wasUnreadable = true;
            return PenSettings.Unknown;
        }

        if (length <= MaxBytes && TryParse(content.AsSpan(0, length), out var settings))
            return settings;
        wasUnreadable = true;
        SetAside(path);
        return PenSettings.Unknown;
    }

    /// <summary>
    /// Copies a file that <see cref="Read"/> couldn't use to <c>.unreadable</c> beside it, so that the next
    /// <see cref="TryWrite"/> loses nothing. True when there is a copy or no file, false when it couldn't be copied.
    /// </summary>
    public static bool TryKeep(string path)
    {
        try
        {
            File.Copy(path, path + ".unreadable", overwrite: true);
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes a new file and then puts it in the old one's place, as <see cref="DeviceFile.TryWrite"/> does. False
    /// when it couldn't, and the old file is as before.
    /// </summary>
    public static bool TryWrite(string path, PenSettings settings, Action<int>? wait = null)
    {
        var isCustom = settings.Feel == PenFeel.Custom;
        var content = new Content(
            // A version from before the curve refuses a feel it doesn't know, and would switch the taps off with it. So
            // would one that had a drawing area, without one.
            Schema, Name(isCustom ? PenFeel.Normal : settings.Feel), new AreaContent(0, 0, 1, 1), settings.TapsUndo,
            settings.ToolsFromIPad, settings.ViewFromIPad, settings.ViewByOneFinger,
            settings.Custom is { } curve ? Written(curve, isCustom) : null);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var next = path + ".new";
            using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, content, Json);
                // On the disk before the old file goes, or a power cut could leave neither.
                file.Flush(flushToDisk: true);
            }

            BusyFiles.Replace(next, path, wait);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryParse(ReadOnlySpan<byte> content, out PenSettings settings)
    {
        settings = PenSettings.Unknown;
        try
        {
            var read = JsonSerializer.Deserialize<Content>(content, Json);
            if (read is not { Schema: Schema, PenFeel: { } name })
                return false;

            var feels = Enum.GetValues<PenFeel>()
                .Where(feel => feel != PenFeel.Custom && Name(feel) == name).ToList();
            if (feels.Count != 1 || !TryCurve(read.CustomCurve, out var custom, out var isCustom))
                return false;
            // A file from before a switch has none. The taps are off then. The others are on: there was no version with
            // the buttons or the view that didn't save their switch, so nobody has chosen. But who switched two fingers
            // off before there was a switch for one doesn't get the view moved by one.
            settings = new PenSettings(
                isCustom ? PenFeel.Custom : feels[0], read.TapsUndo ?? false, read.ToolsFromIPad ?? true, custom,
                read.ViewFromIPad ?? true, read.ViewByOneFinger ?? read.ViewFromIPad ?? true);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // No curve at all is fine: the user made none, or the file is from before it.
    private static bool TryCurve(CurveContent? content, out PressureCurve? custom, out bool isInUse)
    {
        (custom, isInUse) = (null, false);
        if (content is null)
            return true;
        if (content is not { Start: { } start, End: { } end, Power: { } power, InUse: { } inUse })
            return false;
        var curve = new PressureCurve(start, end, power);
        if (content.Points is { } written)
        {
            // A missing number counts as none, which no curve allows.
            var points = Array.ConvertAll(
                written, p => new CurvePoint(p?.Along ?? float.NaN, p?.Up ?? float.NaN));
            curve = curve.WithPoints(points);
            // A list without points isn't one that this program writes.
            if (points.Length == 0)
                return false;
        }

        (custom, isInUse) = (curve, inUse);
        return curve.IsValid;
    }

    private static CurveContent Written(PressureCurve curve, bool isInUse) => new(
        curve.Start, curve.End, curve.Power, isInUse,
        curve.Points is { } points
            ? Array.ConvertAll(points.AsSpan().ToArray(), p => new PointContent(p.Along, p.Up))
            : null);

    private static string Name(PenFeel feel) => JsonNamingPolicy.CamelCase.ConvertName(feel.ToString());

    private static void SetAside(string path)
    {
        try
        {
            File.Move(path, path + ".unreadable", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The caller tries TryKeep before it saves. The user still hears that it couldn't be read.
        }
    }

    // The file can lack any of these, or hold null. The drawing area is only written, and what a file holds there is
    // ignored, whatever it is.
    private sealed record Content(int? Schema, string? PenFeel, object? DrawingArea, bool? TapsUndo,
        bool? ToolsFromIPad, bool? ViewFromIPad, bool? ViewByOneFinger,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CurveContent? CustomCurve);

    // The version before the points skips them, and wants the other four: without one it would give the file up, and the
    // user's switches with it.
    private sealed record CurveContent(float? Start, float? End, float? Power, bool? InUse,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PointContent?[]? Points = null);

    private sealed record PointContent(float? Along, float? Up);

    private sealed record AreaContent(int Left, int Top, int Width, int Height);
}
