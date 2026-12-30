using System.Globalization;

namespace Umbrapen.Attack;

internal enum Verdict
{
    /// <summary>Something that the row needs didn't happen, so it says nothing. Never to be read as "passed".</summary>
    NotTested,
    Missed,
    Passed,
}

/// <summary>One row of part A's table, with what was seen.</summary>
internal sealed record Row(string Name, Verdict Verdict, string Seen);

/// <summary>
/// Compares what the containers noted with the limits of docs/own-network-check.md. A note that is missing, a control that
/// failed or a flood that was too weak makes "not tested". A limit that was missed stays missed however weak the flood was.
/// </summary>
internal sealed partial class Judge
{
    public const double JoinWithinMs = 5_000;
    public const long LaterByUs = 100_000;
    public const double FloodPerSecond = 1_000;
    public const int FloodSeconds = 60;
    public const int ShortFloodSeconds = 5;

    /// <summary>One that connects and stays, one that resets at once, and the two that pass the check.</summary>
    public static readonly string[] Floods = ["outside-stay", "outside-reset", "stranger-missing", "stranger-pen"];

    private const int FramesPerSecond = 60;
    private const int CrowdSize = 200;
    private const int Places = 12;
    private const int FailuresInARow = 10; // After these the listener counts as broken (S3b).
    private const long QuietMedianUs = 20_000; // Slower than this without a flood, the containers themselves are too slow.

    private readonly Dictionary<string, Note> _notes = [];
    private readonly int _floodSeconds;
    private readonly bool _isOnlyMirror;

    /// <param name="notes">Everything that the containers wrote.</param>
    /// <param name="isShort">Whether short floods are enough. Such a round is for trying things out, never a result.</param>
    /// <param name="isRelease">Which build was to be attacked: a release, or a development build with its page.</param>
    /// <param name="isOnlyMirror">Whether only the rows about <c>/mirror</c> were tried. Never a result either.</param>
    public Judge(IEnumerable<Note> notes, bool isShort, bool isRelease = true, bool isOnlyMirror = false)
    {
        _isOnlyMirror = isOnlyMirror;
        foreach (var note in notes)
            _notes[note.What] = note;
        _floodSeconds = isShort ? ShortFloodSeconds : FloodSeconds;
        _holdSeconds = isShort ? ShortHoldSeconds : HoldSeconds;
        _isRelease = isRelease;
    }

    public List<Row> Rows()
    {
        List<Row> controls =
        [
            Try("control 1: the iPad opens /pen and pairs", () => IfOk("control.pen", "control.pairing")),
            Try("control 2: outside, its subnet given as the own one", () => IfOk("control.outside")),
            Try("control 3: which build it is", RightBuild),
        ];
        List<Row> rows =
        [
            Try("outside: small", () => Refused("outside.quiet", "outside.page", "outside.mebibyte")),
            Try("second adapter: small", () => Refused("second.quiet", "second.page", "second.mebibyte")),
            Try("the PC itself", () => Refused("self.page", "self.other")),
            Try("count of refused senders", Counted),
            Try("outside: 200 at once", Crowd),
            Try("stranger: 200 at once", Occupied),
            .. Floods.Select(kind => Try("flood: " + kind, () => Flooded(kind))),
            Try("flood: own-one", () => Held("own-one", "stranger")),
            Try("flood: own-several", () => Held("own-several", "stranger", "stranger2", "stranger3")),
            Try("hidden behind the router", Hidden),
            Try("the accept itself fails", AcceptFails),
            Try("a look takes too long", LookTooLong),
            Try("Stop waiting closes the port", StopCloses),
            Try("the 10 minutes close the port", TimeCloses),
        ];
        var mirrorControls = After(controls, MirrorControls());
        return
        [
            .. controls,
            .. _isOnlyMirror ? [] : After(controls, rows),
            .. mirrorControls,
            .. After(mirrorControls, MirrorRows()),
        ];
    }

    /// <summary>These rows say something only when each of these controls passed.</summary>
    private static List<Row> After(List<Row> controls, List<Row> rows) =>
        controls.TrueForAll(control => control.Verdict == Verdict.Passed)
            ? rows
            : [.. rows.Select(row => row with { Verdict = Verdict.NotTested, Seen = "a control failed" })];

    private static Row Try(string name, Func<(Verdict Verdict, string Seen)> look)
    {
        try
        {
            var (verdict, seen) = look();
            return new Row(name, verdict, seen);
        }
        catch (KeyNotFoundException missing)
        {
            return new Row(name, Verdict.NotTested, missing.Message);
        }
    }

    private static Verdict PassedIf(bool isTrue) => isTrue ? Verdict.Passed : Verdict.Missed;

    private double Number(string what, string name) =>
        _notes.TryGetValue(what, out var note) && note.Numbers.TryGetValue(name, out var number)
            ? number
            : throw new KeyNotFoundException($"no note of {what}, {name}");

    private double Change(string what, string name) => Number(what + ".after", name) - Number(what + ".before", name);

    private (Verdict, string) IfOk(params string[] whats)
    {
        var failed = whats.Where(what => Number(what, "ok") != 1).ToList();
        return (PassedIf(failed.Count == 0), failed.Count == 0 ? "works" : "failed: " + string.Join(", ", failed));
    }

    private (Verdict, string) Refused(params string[] whats)
    {
        var seen = string.Join(
            "; ",
            whats.Select(what => $"{what[(what.IndexOf('.', StringComparison.Ordinal) + 1)..]}: {Ends(what)}, "
                + $"{Number(what, "wrote")} wrote first"));
        if (whats.Any(what => Number(what, "answered") > 0))
            return (Verdict.Missed, seen);
        if (whats.Any(what => Number(what, "connected") != Number(what, "tried")))
            return (Verdict.NotTested, seen);
        if (whats.Any(what => Number(what, "reset") != Number(what, "tried")))
            return (Verdict.Missed, seen);
        // Otherwise the reset was always first, and what they had to send was never tried.
        var isSent = whats.All(what => what.EndsWith("quiet", StringComparison.Ordinal) || Number(what, "wrote") > 0);
        return (isSent ? Verdict.Passed : Verdict.NotTested, seen);
    }

    private string Ends(string what) =>
        Number(what, "reset") == Number(what, "tried")
            ? $"{Number(what, "reset")} reset"
            : string.Join(", ", _notes[what].Errors.Select(error => $"{error.Key} {error.Value}"));

    /// <summary>Every connection of the small rows, and no sender was remembered, so none got as far as a place.</summary>
    private (Verdict, string) Counted()
    {
        string[] whats =
        [
            "outside.quiet", "outside.page", "outside.mebibyte", "second.quiet", "second.page", "second.mebibyte",
            "self.page", "self.other",
        ];
        var sent = whats.Sum(what => Number(what, "connected"));
        var (counted, senders) = (Change("pc.small", "turnedAway"), Change("pc.small", "senders"));
        return (PassedIf(counted == sent && senders == 0), $"{counted} of {sent} counted, {senders} new senders let in");
    }

    private (Verdict, string) Crowd()
    {
        var (connected, reset) = (Number("outside.crowd", "connected"), Number("outside.crowd", "reset"));
        var (held, counted) = (Number("ipad.places", "held"), Change("pc.crowd", "turnedAway"));
        var senders = Change("pc.crowd", "senders");
        var seen = $"{reset} of {connected} reset, {counted} counted; the iPad held {held} places";
        if (connected != CrowdSize)
            return (Verdict.NotTested, seen);
        if (reset != connected || counted != connected || held != Places || senders != 0)
            return (Verdict.Missed, seen);
        var isDuring = Number("ipad.places", "fromUs") <= Number("outside.crowd", "fromUs")
            && Number("ipad.places", "toUs") >= Number("outside.crowd", "toUs");
        return isDuring ? (Verdict.Passed, seen) : (Verdict.NotTested, seen + ", but not at the same time");
    }

    /// <summary>One address may keep its 12 places and no more, and a new iPad still gets in.</summary>
    private (Verdict, string) Occupied()
    {
        var held = Number("stranger.crowd", "held");
        var (slowest, failed) = (Number("join.crowd", "slowestMs"), Number("join.crowd", "failed"));
        var seen = string.Create(
            CultureInfo.InvariantCulture, $"it held {held} places; {Number("join.crowd", "joins")} new iPads in, slowest {slowest:F0} ms");
        if (held > Places || failed > 0 || slowest > JoinWithinMs)
            return (Verdict.Missed, seen);
        var isDuring = Number("join.crowd", "fromUs") >= Number("stranger.crowd", "fromUs")
            && Number("join.crowd", "toUs") <= Number("stranger.crowd", "toUs");
        return (held == Places && isDuring && Number("join.crowd", "joins") > 0 ? Verdict.Passed : Verdict.NotTested, seen);
    }

    private (Verdict, string) Flooded(string kind)
    {
        if (Number($"pc.{kind}.process", "before") == 0)
            return (Verdict.NotTested, "the PC's process had already ended");
        if (Number($"pc.{kind}.process", "after") == 0)
            return (Verdict.Missed, "the PC's process ended during this flood");

        var flood = "flood." + kind;
        var isStranger = kind.StartsWith("stranger", StringComparison.Ordinal);
        var (from, to) = (Number(flood, "fromUs"), Number(flood, "toUs"));
        var fullSeconds = Change("pc." + kind, "fullSeconds");
        var seconds = (to - from) / 1e6;
        // What the PC really accepted, should the sender count too many.
        var rate = Math.Min(Number(flood, "perSecond"), Change("pc." + kind, "accepted") / seconds);
        // A stranger's connection counts only when Kestrel gave the answer that belongs to it. Those above the limit for
        // one address are reset at the accept, and say nothing about Kestrel.
        var answers = Number(flood, "expected") / seconds;

        var (medianUs, isQuietEnough) = Quiet();
        var (during, late, lost) = Frames(kind, from, to, medianUs);

        var (slowest, failed) = (Number("join." + kind, "slowestMs"), Number("join." + kind, "failed"));
        var isLimitMissed = late > 0 || Number("draw." + kind, "stayed") != 1 || failed > 0
            || slowest > JoinWithinMs || Number("open." + kind, "ok") != 1 || Number($"pc.{kind}.after", "broken") != 0
            || (!isStranger && Change("pc." + kind, "senders") != 0);
        // An average hides a flood that ended early. So its strong seconds are counted, and every second in which the new
        // iPads came has to be one.
        var eachSecond = _notes[flood].EachSecond;
        var strongSeconds = eachSecond.Count(count => count >= FloodPerSecond);
        var joinFrom = Math.Max(0, (int)((Number("join." + kind, "fromUs") - from) / 1e6));
        var joinTo = (int)((Number("join." + kind, "toUs") - from) / 1e6);
        var whileJoining = joinTo >= joinFrom && joinTo < eachSecond.Length ? eachSecond[joinFrom..(joinTo + 1)].Min() : 0;
        var isSteady = strongSeconds >= _floodSeconds && whileJoining >= FloodPerSecond;
        var isStrong = seconds >= _floodSeconds
            && (isStranger
                ? isSteady && answers >= FloodPerSecond
                : (isSteady && rate >= FloodPerSecond) || fullSeconds >= seconds - 2);
        var isCovered = isQuietEnough && during.Count >= _floodSeconds * FramesPerSecond
            && Number("join." + kind, "joins") > 0 && Number("join." + kind, "fromUs") >= from
            && Number("join." + kind, "toUs") <= to;

        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{rate:F0} connections/s for {seconds:F0} s, {(isStranger ? $"{answers:F0}/s with the wanted answer, " : "")}"
            + $"{strongSeconds} strong seconds, at least {whileJoining}/s while the new iPads came, "
            + $"queue full in {fullSeconds} s; {during.Count} frames, {late} too "
            + $"late ({lost} lost), median {Ms(during, 50)}, 99 of 100 below {Ms(during, 99)}, without the flood "
            + $"{medianUs / 1000.0:F1} ms; {Number("join." + kind, "joins")} new iPads in, slowest {slowest:F0} ms; "
            + $"{Peaks(kind)}");
        if (isLimitMissed)
            return (Verdict.Missed, seen);
        return (isStrong && isCovered ? Verdict.Passed : Verdict.NotTested, seen);
    }

    /// <summary>The delays of what was drawn in this time, sorted, and how many of them were too late or never came.</summary>
    private (List<long> Delays, int Late, int Lost) Frames(string kind, double from, double to, long medianUs)
    {
        var arrived = _notes[Known("frames." + kind)];
        var delays = arrived.DueUs.Zip(arrived.DelayUs).ToDictionary(frame => frame.First, frame => frame.Second);
        // One that never came is later than any limit.
        var during = _notes[Known("draw." + kind)].DueUs.Where(due => due >= from && due <= to)
            .Select(due => delays.GetValueOrDefault(due, long.MaxValue)).Order().ToList();
        return (during, during.Count(delay => delay > medianUs + LaterByUs), during.Count(delay => delay == long.MaxValue));
    }

    private (long MedianUs, bool IsEnough) Quiet(string kind = "quiet")
    {
        var delays = _notes[Known("frames." + kind)].DelayUs.Order().ToList();
        if (delays.Count == 0)
            throw new KeyNotFoundException("no frame without a flood");
        var median = delays[delays.Count / 2];
        var isEnough = median is >= 0 and < QuietMedianUs && delays.Count == _notes[Known("draw." + kind)].DueUs.Length;
        return (median, isEnough);
    }

    private (Verdict, string) Hidden()
    {
        var (sent, dropped) = (Number("hidden", "sent"), Change("pc.hidden", "dropped"));
        var input = Change("pc.hidden", "input");
        var seen = $"{sent} packets without a key, {dropped} dropped, {input} reached the pen";
        if (input != 0)
            return (Verdict.Missed, seen);
        var isThere = Number("hidden", "ok") == 1 && Number("hidden", "open") == 1 && sent > 0 && dropped >= sent;
        return (isThere ? Verdict.Passed : Verdict.NotTested, seen);
    }

    private (Verdict, string) AcceptFails()
    {
        var before = _notes[Known("pc.no-files.before")].Errors;
        var errors = _notes[Known("pc.no-files.after")].Errors
            .Select(error => (error.Key, Count: error.Value - before.GetValueOrDefault(error.Key)))
            .Where(error => error.Count > 0).ToList();
        var slowest = Number("join.no-files", "slowestMs");
        var seen = string.Join(", ", errors.Select(error => $"{error.Count} times {error.Key}"))
            + $"; afterwards a new iPad in after {slowest.ToString("F0", CultureInfo.InvariantCulture)} ms";
        if (errors.Count == 0)
            return (Verdict.NotTested, "the accept never failed");
        if (Number("join.no-files", "failed") != 0 || slowest > JoinWithinMs)
            return (Verdict.Missed, seen);
        var inARow = Number("pc.no-files.after", "noFilesInARow");
        return (inARow >= FailuresInARow ? Verdict.Passed : Verdict.NotTested, $"{seen}; {inARow} in a row for want of files");
    }

    private string Known(string what) =>
        _notes.ContainsKey(what) ? what : throw new KeyNotFoundException($"no note of {what}");

    private static string Ms(List<long> sorted, int percent)
    {
        if (sorted.Count == 0)
            return "-";
        var at = sorted[Math.Max(0, (int)Math.Ceiling(sorted.Count * percent / 100.0) - 1)];
        return at == long.MaxValue ? "lost" : (at / 1000.0).ToString("F1", CultureInfo.InvariantCulture) + " ms";
    }
}
