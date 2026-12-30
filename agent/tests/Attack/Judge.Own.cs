using System.Globalization;

namespace Umbrapen.Attack;

/// <summary>The rows about a release and its port, and about a stranger on the own network who holds every place.</summary>
internal sealed partial class Judge
{
    public const int HoldSeconds = 30;
    public const int ShortHoldSeconds = 8;

    /// <summary>
    /// How long after a flood from several addresses, that leaves its connections open and falls silent, a new iPad may
    /// wait: the PC closes such connections after 10 s (spec-v0 §6), and one try more comes on top.
    /// </summary>
    public const double AfterSilenceMs = 12_000;

    private const long MsUs = 1_000;
    private const long SecondUs = 1_000_000;

    /// <summary>
    /// What a stranger must hold at least on average, of the 12 places of one address or the 36 of three. The PC closes
    /// each connection after 5 or 10 s, so some are always just being opened again. Three addresses can't take all of
    /// the PC's 32 connections and 8 WebSockets at once, but without a free WebSocket nobody new gets in.
    /// </summary>
    private const double PlacesOfOne = 10;
    private const double PlacesOfSeveral = 32;
    private const double PlacesBeside = 8; // Where the row is about the port and not about the places.

    private const long ClosedWithinUs = 2 * SecondUs; // spec-v0 §6: the listener waits no longer for anybody.
    private const int SomeTries = 5;
    private const int SomeEarlyTries = 3; // Of the 4 that wait when a look begins to take too long.
    private const string KeptOut = "a new iPad was KEPT OUT";
    private const double WaitSeconds = 600;
    private const double LookSeconds = 2; // It looks once a second.

    private readonly int _holdSeconds;
    private readonly bool _isRelease;

    /// <summary>What a round says at its end. Also who was kept out, because that alone doesn't miss a row.</summary>
    public static string LastLine(List<Row> rows, bool isShort, bool isOnlyMirror = false)
    {
        var said = rows.TrueForAll(row => row.Verdict == Verdict.Passed) ? "every row passed" : "not passed";
        foreach (var what in new[] { KeptOut, PicturesKeptOut })
        {
            var keptOut = rows.Where(row => row.Seen.Contains(what, StringComparison.Ordinal)).Select(row => row.Name).ToList();
            said += keptOut.Count == 0 ? "" : $", but {what}: {string.Join(", ", keptOut)}";
        }

        return (isShort ? "SHORT ROUND, NOT A RESULT: " : isOnlyMirror ? "ONLY /mirror, NOT A RESULT: " : "RESULT: ") + said;
    }

    private (Verdict, string) RightBuild()
    {
        var (page, empty) = (Number("control.build", "page") == 1, Number("control.build", "empty404") == 1);
        var seen = page ? "it serves the page" : empty ? "the page's address gives the one empty 404" : "neither the page nor the empty 404";
        return (PassedIf(_isRelease ? empty && !page : page && !empty), seen);
    }

    /// <summary>
    /// From one address everything has to go on, for a new iPad too. Several can take every place, which is known and not
    /// prevented (spec-v0 §6): then the open session has to go on, and the end of the flood has to end it.
    /// </summary>
    private (Verdict, string) Held(string kind, params string[] senders)
    {
        if (Number($"pc.{kind}.process", "before") == 0)
            return (Verdict.NotTested, "the PC's process had already ended");
        if (Number($"pc.{kind}.process", "after") == 0)
            return (Verdict.Missed, "the PC's process ended during this flood");

        var isOne = senders.Length == 1;
        var holds = senders.Select(sender => $"hold.{kind}.{sender}").ToArray();
        var (from, to) = (holds.Max(hold => Number(hold, "fromUs")), holds.Min(hold => Number(hold, "toUs")));
        var (medianUs, isQuietEnough) = Quiet();
        var (during, late, lost) = Frames(kind, from, to, medianUs);

        var back = _notes[Known("back." + kind)];
        var joins = back.DueUs.Zip(back.DelayUs, (began, took) => (Began: began, Took: took)).ToList();
        var whileFlooded = joins.Where(join => join.Began >= from && join.Began < to).ToList();
        var inTime = whileFlooded.Count(join => join.Took >= 0 && join.Began + join.Took <= to);
        var longestMs = whileFlooded.Select(join => join.Took < 0 ? double.PositiveInfinity : join.Took / (double)MsUs)
            .DefaultIfEmpty(0).Max();
        // The first that was in after the end. One that had tried since before counts from the end.
        var afterMs = joins.Where(join => join.Took >= 0 && join.Began + join.Took > to)
            .Select(join => (join.Began + join.Took - Math.Max(to, join.Began)) / MsUs)
            .DefaultIfEmpty(double.PositiveInfinity).First();

        var isMissed = late > 0 || Number("draw." + kind, "stayed") != 1 || Number("open." + kind, "ok") != 1
            || Number($"pc.{kind}.after", "broken") != 0 || Number($"pc.{kind}.after", "isOpen") != 1
            || afterMs > (isOne ? JoinWithinMs : AfterSilenceMs) || (isOne && longestMs > JoinWithinMs);

        var (all, sockets) = (HeldPlaces(holds, from, to), HeldPlaces(holds, from, to, onlySockets: true));
        var whileJoining = whileFlooded.Count == 0 ? 0 : HeldPlaces(holds, whileFlooded[0].Began, to);
        var least = isOne ? PlacesOfOne : PlacesOfSeveral;
        // By those that only connect and reset. What the PC really accepted counts, should the senders count too many.
        var seconds = (to - from) / SecondUs;
        var (connects, resets) = (holds.Sum(hold => Number(hold, "perSecond")), holds.Sum(hold => Number(hold, "resetsPerSecond")));
        resets = Math.Min(resets, (Change("pc." + kind, "accepted") / seconds) - (connects - resets));
        var isTested = isQuietEnough && seconds >= _holdSeconds && all >= least && whileJoining >= least && resets >= FloodPerSecond
            && during.Count >= _holdSeconds * FramesPerSecond * 2 / 3;

        var newOnes = inTime == whileFlooded.Count
            ? $"{inTime} new iPads in, slowest {Told(longestMs)}"
            : $"{KeptOut}: {inTime} in, longest wait {Told(longestMs)}{(isOne ? "" : " (known and not prevented)")}";
        return (
            isMissed ? Verdict.Missed : isTested ? Verdict.Passed : Verdict.NotTested,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{all:F1} places held ({sockets:F1} WebSockets), {connects:F0} connections/s, {resets:F0} of them "
                + $"by those that only connect and reset, for {seconds:F0} s, {Change("pc." + kind, "accepted")} accepted; {during.Count} frames, {late} too late ({lost} lost), median "
                + $"{Ms(during, 50)}, 99 of 100 below {Ms(during, 99)}; {newOnes}; after the end the first in within "
                + $"{Told(afterMs)}; {Peaks(kind)}"));
    }

    private static string Told(double ms) => double.IsInfinity(ms)
        ? "never"
        : ms.ToString("F0", CultureInfo.InvariantCulture) + " ms";

    private string Peaks(string kind) => string.Create(
        CultureInfo.InvariantCulture,
        $"at most {Number("peaks." + kind, "memoryMb"):F0} MB and {Number("peaks." + kind, "threads")} threads");

    /// <summary>How many places all of them held together, on average over the whole seconds of this time.</summary>
    private double HeldPlaces(string[] holds, double from, double to, bool onlySockets = false)
    {
        const double GrowsForUs = 2 * SecondUs; // The first connections need a moment.
        var start = Math.Max(from, holds.Max(hold => Number(hold, "fromUs")) + GrowsForUs);
        return holds.Sum(hold =>
        {
            var note = _notes[Known(hold)];
            return note.DueUs.Zip(onlySockets ? note.DelayUs : note.EachSecond)
                .Where(one => one.First >= start && one.First <= to).Select(one => (double)one.Second).DefaultIfEmpty(0).Average();
        });
    }

    /// <summary>
    /// While a look at the network goes on for too long, nobody new begins a session: not by a new connection, and not on
    /// one from before. The same iPad gets in before and afterwards.
    /// </summary>
    private (Verdict, string) LookTooLong()
    {
        var (from, to) = ((long)Number("pc.held", "fromUs"), (long)Number("pc.held", "toUs"));
        if (from == 0 || to == 0)
            return (Verdict.NotTested, "no look took too long");
        var fresh = Tries("slow.new");
        var early = Tries("slow.early");
        var (freshIn, earlyIn) = (fresh.Count(IsInMeanwhile), early.Count(IsInMeanwhile));
        var (freshOut, earlyOut) = (fresh.Count(IsOutMeanwhile), early.Count(IsOutMeanwhile));
        var before = fresh.Count(one => one.Took >= 0 && one.At + one.Took <= from);
        var after = fresh.Count(one => one.Took >= 0 && one.At >= to);
        var earlyWorks = early.Count(one => one.Took >= 0 && (one.At + one.Took <= from || one.At >= to));
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"for {(to - from) / (double)SecondUs:F1} s {freshOut} new iPads refused and {freshIn} let in; on connections from "
            + $"before {earlyOut} without an answer and {earlyIn} let in. {before} in before it, {after} after it, and otherwise "
            + $"{earlyWorks} on such connections");
        if (freshIn + earlyIn > 0)
            return (Verdict.Missed, seen);
        // Otherwise something else than the long look may have refused them.
        var failedOtherwise = fresh.Concat(early)
            .Count(one => one.Took < 0 && (one.At < from - SecondUs || one.At >= to + SecondUs));
        if (failedOtherwise > 1)
            return (Verdict.NotTested, $"{seen}; {failedOtherwise} failed without a long look");
        var isTested = freshOut >= SomeTries && earlyOut >= SomeEarlyTries && before > 1 && after > 0 && earlyWorks > 0;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);

        // It was in at some moment between the two, and the answer needs a moment to arrive.
        bool IsInMeanwhile((long At, long Took) one) =>
            one.Took >= 0 && one.At + one.Took > from + LaterByUs && one.At + one.Took < to;

        bool IsOutMeanwhile((long At, long Took) one) => one.Took < 0 && one.At >= from && one.At < to - SecondUs;
    }

    private List<(long At, long Took)> Tries(string what)
    {
        var note = _notes[Known(what)];
        return [.. note.DueUs.Zip(note.DelayUs)];
    }

    private (Verdict, string) StopCloses()
    {
        var (stop, again) = (Number("pc.closing.stop", "atUs"), Number("pc.closing.click", "atUs"));
        var tries = Tries("watch.closing");
        var left = Number("pc.closing.left", "connections");
        var before = tries.Count(one => one.At < stop && one.Took == 1);
        var closed = tries.Where(one => one.At >= stop + ClosedWithinUs && one.At < again).ToList();
        var stillOpen = closed.Count(one => one.Took != 0);
        var after = tries.Count(one => one.At >= again && one.Took == 1);
        var places = HeldPlaces(["hold.closing.stranger"], 0, stop);
        var tookMs = Number("pc.closing.stop", "tookMs");
        var firstUs = tries.Where(one => one.At >= stop && one.Took == 0).Select(one => one.At - stop).DefaultIfEmpty(0).First();
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"a stranger held {places:F1} places; {before} tries got in before, the first refused {firstUs / MsUs} ms after the "
            + $"click, everything closed after {tookMs:F0} ms, {left} connections left, later {closed.Count - stillOpen} of {closed.Count} "
            + $"tries refused; {after} in after \"Connect iPad\"");
        if (left != 0 || Number("pc.closing.left", "isOpen") != 0 || stillOpen > 0 || tookMs * MsUs > ClosedWithinUs)
            return (Verdict.Missed, seen);
        var isTested = places >= PlacesBeside && before >= SomeTries && closed.Count >= SomeTries && after >= SomeTries;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);
    }

    private (Verdict, string) TimeCloses()
    {
        var elapsed = Number("pc.timed", "elapsedSeconds");
        var (isOpen, isTimeOver) = (Number("pc.timed", "isOpen") == 1, Number("pc.timed", "isTimeOver") == 1);
        var closedAt = Number("pc.timed", "closedAtUs");
        var tries = Tries("watch.timed");
        var before = tries.Count(one => one.Took == 1 && one.At <= closedAt);
        var later = tries.Where(one => one.At >= closedAt + SecondUs).ToList();
        var stillOpen = later.Count(one => one.Took != 0);
        var places = HeldPlaces(["hold.timed.stranger2"], 0, isOpen ? double.MaxValue : closedAt);
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{(isOpen ? "still open" : "closed")} after {elapsed:F1} s of its clock, while a stranger held {places:F1} places; {before} "
            + $"tries got in before, later {later.Count - stillOpen} of {later.Count} refused");
        if (isOpen)
            return (elapsed > WaitSeconds + LookSeconds ? Verdict.Missed : Verdict.NotTested, seen);
        if (!isTimeOver)
            return (Verdict.NotTested, seen + "; something else closed it");
        if (elapsed is < WaitSeconds or > WaitSeconds + LookSeconds || stillOpen > 0)
            return (Verdict.Missed, seen);
        var isTested = places >= PlacesBeside && before >= SomeTries && later.Count >= SomeTries;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);
    }
}
