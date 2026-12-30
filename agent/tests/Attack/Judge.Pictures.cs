using System.Globalization;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>The rows about pictures while others attack, and about time.</summary>
internal sealed partial class Judge
{
    private const string MirrorQuiet = "mirror-quiet";
    private const double QuietPicturesPerSecond = 20; // With fewer without a flood, the containers themselves are too slow.
    private const double MostSocketsOfAnAddress = 4; // ListenerLimits.MaxWebSocketsPerAddress
    private const double ProofMs = 11_000; // 10 s without a proof, and a second for the news of the close.
    private const long BackWithinUs = 60 * SecondUs; // ADR 0016: the minute after a lost connection.
    private const double LongOpenMs = 5_000; // The PC closes one that proves nothing after 10 s, and one that sends too fast earlier.
    private const double LeastShareOfPictures = 0.5; // Of the pictures a second without a flood. Fewer are no longer smooth.

    /// <summary>
    /// How long after the end of a flood from several addresses the pictures may stay away. The PC closes a silent
    /// connection after 10 s. An iPad asks once for each offer, and one that was refused just before is replaced only once
    /// its own 10 s are over (spec-v0 §5 and §6). 2 s more are for the tries themselves.
    /// </summary>
    private const double PicturesAfterMs = 22_000;

    private const double StepSeconds = 0.8; // Of the fast clock.
    private const double AloneSeconds = 600;

    /// <summary>
    /// Others at the iPad's own address can take its places and so keep its pictures out. That is accepted (threat 37), so it
    /// is told and not judged. That one of them gets a byte, or that it lasts, isn't.
    /// </summary>
    private (Verdict, string) BehindOneAddress()
    {
        const string Own = "own.mirror-own";
        var cycles = MirrorCycles.Of("mirror-own");
        var note = _notes[Known(Own)];
        var (opened, bytes, longest) = (Number(Own, "opened"), Number(Own, "bytes"), Number(Own, "longestMs"));
        var most = note.EachSecond.DefaultIfEmpty(0).Max();
        var took = note.DelayUs.Select(us => us < 0 ? double.PositiveInfinity : us / (double)MsUs).ToList();
        var others = took.Take(cycles.Length - 1).ToList();
        var each = string.Join(", ", took.Zip(cycles, (ms, cycle) => $"{cycle}: {Told(ms)}"));
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{opened} WebSockets for others, at most {most} at a time and {longest:F0} ms long, {bytes} bytes to them; until the "
            + $"iPad's first picture, by when it asked: {each}; {Number(Own, "firstTries")} of {took.Count} by its first request"
            + $"{(others.Exists(ms => ms > JoinWithinMs) ? $"; {PicturesKeptOut} for over 5 s (accepted, threat 37)" : "")}");
        if (bytes > 0 || most > MostSocketsOfAnAddress || longest > ProofMs)
            return (Verdict.Missed, seen);
        if (took.Count < cycles.Length)
            return (Verdict.NotTested, seen);
        if (took[^1] > JoinWithinMs)
            return (Verdict.Missed, seen);
        // Now and then the iPad has the offer before any of them has a place.
        var isBeside = note.EachSecond[..^1].Count(count => count > 0) * 2 >= others.Count;
        var isTested = opened >= FewTries && Number(Own, "spoke") >= FewTries && isBeside
            && Number("pc.mirror-own.states", "failed") == -1;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);
    }

    /// <summary>
    /// While a look at the network takes too long, pictures that run go on, and no offer can be taken: not by a new
    /// connection, and not on one from before.
    /// </summary>
    private (Verdict, string) PicturesInALongLook()
    {
        const string Slow = "mirror-slow";
        var (from, to) = ((long)Number($"pc.{Slow}.held", "fromUs"), (long)Number($"pc.{Slow}.held", "toUs"));
        if (from == 0 || to == 0)
            return (Verdict.NotTested, "no look took too long");
        var dropped = (long)Number("tries." + Slow, "droppedAtUs");
        var note = _notes["tries." + Slow];
        var meanwhile = note.DueUs.Select((at, i) => (At: at, Took: note.DelayUs[i],
                Came: (PathAnswer)(note.EachSecond[i] / 10), IsOlder: note.EachSecond[i] % 10 == MirrorCycles.Older))
            .Where(one => one.At >= from && one.At + one.Took < to).ToList();
        var opened = meanwhile.Count(one => one.Came == PathAnswer.WebSocket);
        var fresh = meanwhile.Count(one => !one.IsOlder && one.Came == PathAnswer.Other);
        var older = meanwhile.Count(one => one.IsOlder && one.Came == PathAnswer.LikeAMadeUpPath);
        var pictures = Pictures(Slow);
        var running = pictures[0].Where(one => one.Came >= from && one.Came <= dropped).Select(one => one.Came).ToList();
        var gapMs = LongestGapUs(running, from, dropped) / (double)MsUs;
        var isEarly = pictures[1].Any(one => one.Came < to);
        var backMs = pictures[1].Select(one => (one.Came - to) / (double)MsUs).DefaultIfEmpty(double.PositiveInfinity).First();
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"for {(to - from) / (double)SecondUs:F1} s; {running.Count} pictures went on in its first {(dropped - from) / (double)SecondUs:F1} s, "
            + $"longest gap {gapMs:F0} ms; then the offer was refused {fresh} times on new connections and {older} on older ones, taken "
            + $"{opened} times; the pictures were back {Told(backMs)} after it");
        if (opened > 0 || isEarly || (dropped > 0 && dropped < from) || meanwhile.Exists(one => one.IsOlder && one.Came == PathAnswer.Other))
            return (Verdict.Missed, seen);
        if (pictures[0].Count(one => one.Came < from) < SomePictures)
            return (Verdict.NotTested, seen);
        // It lost its pictures by itself, so nobody could drop them.
        if (dropped == 0 || running.Count < SomePictures || backMs * MsUs > BackWithinUs)
            return (Verdict.Missed, seen);
        return (fresh >= FewTries && older > 0 && dropped < to ? Verdict.Passed : Verdict.NotTested, seen);
    }

    /// <summary>
    /// The pictures pause 10 minutes after the last touch and end 10 minutes later. A touch in the pause brings them back,
    /// which shows that such a touch counts, and one after the end doesn't.
    /// </summary>
    private (Verdict, string) LeftAlone()
    {
        const string Timed = "mirror-timed";
        var note = _notes[Known("pc." + Timed)];
        // Whether the iPad is away for a moment doesn't matter here.
        var states = new List<(double At, MirrorState State, long Made)>();
        foreach (var (at, i) in note.DueUs.Select((at, i) => (at / (double)SecondUs, i)))
        {
            var state = (MirrorState)note.EachSecond[i] switch
            {
                MirrorState.Away => MirrorState.Running,
                MirrorState.AwayPaused => MirrorState.Paused,
                var other => other,
            };
            if (states.Count == 0 || states[^1].State != state)
                states.Add((at, state, note.DelayUs[i]));
        }

        var elapsed = Number("pc." + Timed, "elapsedSeconds");
        var ipad = "ipad." + Timed;
        var (woken, touches, offers) = (Number(ipad, "wokenByTouch"), Number(ipad, "touchesAfter"), Number(ipad, "offersAfter"));
        var answers = Answers("tries." + Timed);
        var wrong = answers.Count(one => one.Came is PathAnswer.WebSocket or PathAnswer.Other);
        var dark = Number("pc." + Timed, "madeInTheDark");
        var places = HeldPlaces([$"hold.{Timed}.stranger2"], 0, double.MaxValue);
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{string.Join(", ", states.Select(one => $"{one.State} at {one.At:F1} s"))}; {dark} pictures made in a pause or after the "
            + $"end; then {touches} touches and {answers.Count} requests, {offers} offers and {wrong} other answers than a 404; a stranger "
            + $"held {places:F1} places");
        if (dark > 0 || offers > 0 || wrong > 0)
            return (Verdict.Missed, seen);
        // Without an iPad they end after a minute, whoever touched what.
        if (note.EachSecond is [.., (long)MirrorState.Away or (long)MirrorState.AwayPaused, (long)MirrorState.None])
            return (Verdict.NotTested, seen + "; the iPad was lost before");

        // Since when nobody has touched it: the yes, and then the touch that ended the pause, seen at the step after it.
        var (sinceUs, limit) = (0.0, AloneSeconds + LookSeconds);
        foreach (var (at, state, _) in states.Skip(1))
        {
            var alone = at - sinceUs;
            var wanted = state == MirrorState.None ? AloneSeconds * 2 : AloneSeconds;
            if (state == MirrorState.Running)
                sinceUs = at;
            else if (alone < wanted - (2 * StepSeconds) || alone > wanted + LookSeconds)
                return (Verdict.Missed, seen);
        }

        if (states.Count == 0 || (states[^1].State == MirrorState.Running && elapsed - sinceUs <= limit)
            || (states[^1].State == MirrorState.Paused && elapsed - sinceUs <= limit + AloneSeconds))
        {
            return (Verdict.NotTested, seen);
        }

        if (states[^1].State != MirrorState.None)
            return (Verdict.Missed, seen);
        var isTested = woken == 1 && states.Count == 5 && touches >= FewTries && Number(ipad, "isConnected") == 1
            && answers.Count(one => one.Came == PathAnswer.LikeAMadeUpPath) >= FewTries && places >= PlacesBeside;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);
    }

    /// <summary>
    /// While an iPad draws and gets pictures: the limits for the pen, and the pictures' connection stays, because the pen is
    /// held without it. Afterwards the iPad loses the pictures' connection, and then both. Within the minute the pictures
    /// are back, or mirroring is over and the pen free.
    /// </summary>
    /// <param name="kind">Of the flood.</param>
    /// <param name="holders">Those who want every place, or none for a flood that only connects.</param>
    private (Verdict, string) MirrorFlooded(string kind, params string[] holders)
    {
        if (Number($"pc.{kind}.process", "before") == 0)
            return (Verdict.NotTested, "the PC's process had already ended");
        if (Number($"pc.{kind}.process", "after") == 0)
            return (Verdict.Missed, "the PC's process ended during this flood");
        var isOutside = kind == "mirror-outside";
        var isOne = holders.Length == 0;
        var isLong = kind == "mirror-one";
        var sources = holders.Length == 0 ? ["flood." + kind] : holders.Select(sender => $"hold.{kind}.{sender}").ToArray();
        var (from, to) = (sources.Max(source => Number(source, "fromUs")), sources.Min(source => Number(source, "toUs")));
        var (medianUs, isQuietEnough) = Quiet(MirrorQuiet);
        var (during, late, lost) = Frames(kind, from, to, medianUs);

        var drawn = _notes[Known("draw." + kind)].DueUs;
        var (first, last) = (Math.Max((long)from, drawn[0]), Math.Min((long)to, drawn[^1]));
        var came = Pictures(kind)[0].Select(one => one.Came).Where(at => at >= first && at <= last).ToList();
        var back = _notes[Known("back." + kind)];
        var losses = back.DueUs.Zip(back.DelayUs, (at, took) => (At: at, Took: took)).ToList();
        // One address is judged from the loss. Several can keep the pictures away while they go on, so their end counts.
        var isBack = losses.TrueForAll(one => one.Took >= 0
            && (isOne ? one.Took <= JoinWithinMs * MsUs : one.At + one.Took - Math.Max(to, one.At) <= PicturesAfterMs * MsUs));
        var perSecond = came.Count / ((last - first) / (double)SecondUs);
        var isMissed = late > 0 || !isBack || IsWorse(kind) || (came.Count > 0 && perSecond < QuietPictures() * LeastShareOfPictures)
            || (isOutside && Change("pc." + kind, "senders") != 0);

        var wantedSeconds = isLong ? _floodSeconds : _holdSeconds;
        var (isStrong, strength) = !isOne ? StrengthOf(kind, sources, from, to, wantedSeconds)
            : kind == "mirror-messages" ? StrengthOfMessages(kind, (to - from) / SecondUs, wantedSeconds)
            : StrengthOf(kind, isOutside, (to - from) / SecondUs, wantedSeconds);
        var isTested = isStrong && isQuietEnough && QuietPictures() >= QuietPicturesPerSecond && came.Count > 0
            && during.Count >= wantedSeconds * FramesPerSecond * (isLong ? 1.0 : 2.0 / 3)
            && losses.Count == 2 && losses.TrueForAll(one => one.At >= from && one.At < to);
        return (
            isMissed ? Verdict.Missed : isTested ? Verdict.Passed : Verdict.NotTested,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{strength}; {during.Count} frames, {late} too late ({lost} lost), median {Ms(during, 50)}, 99 of 100 below "
                + $"{Ms(during, 99)}, without the flood {medianUs / 1000.0:F1} ms; {perSecond:F0} pictures/s, "
                + $"longest gap {LongestGapUs(came, first, last) / (double)MsUs:F0} ms, without the flood {QuietPictures():F0}/s and "
                + $"{QuietGapMs():F0} ms; {BackTold(back, to, isOne)}; {Peaks(kind)}"));
    }

    /// <summary>
    /// After one yes an altered iPad shows a picture, drops the connection and comes back, again and again. No limit for
    /// the memory is written down, so that is told and not judged. Its frames are held while its pictures are gone: those
    /// that never came say nothing, and those that came may not be late.
    /// </summary>
    private (Verdict, string) ComesAndGoes()
    {
        const string Kind = "mirror-returns";
        if (Number($"pc.{Kind}.process", "before") == 0)
            return (Verdict.NotTested, "the PC's process had already ended");
        if (Number($"pc.{Kind}.process", "after") == 0)
            return (Verdict.Missed, "the PC's process ended");
        var (medianUs, isQuietEnough) = Quiet(MirrorQuiet);
        var arrived = _notes[Known("frames." + Kind)].DelayUs.Order().ToList();
        var late = arrived.Count(delay => delay > medianUs + LaterByUs);
        var returns = _notes[Known("returns." + Kind)];
        var times = returns.DueUs.Length;
        var seconds = times < 2 ? 0 : (returns.DueUs[^1] - returns.DueUs[0]) / (double)SecondUs;
        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{times} times in {seconds:F0} s; {arrived.Count} of {_notes[Known("draw." + Kind)].DueUs.Length} frames reached the pen, {late} "
            + $"too late, median {Ms(arrived, 50)}, 99 of 100 below {Ms(arrived, 99)}; memory from {Number($"pc.{Kind}.before", "memoryMb"):F0} "
            + $"to {Number($"pc.{Kind}.after", "memoryMb"):F0} MB, of it .NET's objects from {Number($"pc.{Kind}.before", "heapMb"):F1} to "
            + $"{Number($"pc.{Kind}.after", "heapMb"):F1} MB; {Peaks(Kind)}");
        if (late > 0 || Number("open." + Kind, "ok") != 1 || Number($"pc.{Kind}.after", "broken") != 0
            || Number($"pc.{Kind}.after", "isOpen") != 1)
        {
            return (Verdict.Missed, seen);
        }

        // As often as every 2 s in a minute, and in a short round in 10 s.
        var isTested = isQuietEnough && times >= _holdSeconds * (_holdSeconds == HoldSeconds ? 1 : 0.5) && arrived.Count > 0
            && Number("draw." + Kind, "stayed") == 1;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);
    }

    private static string BackTold(Note back, double to, bool isOne)
    {
        string[] what = ["the pictures' connection", "both connections"];
        var told = back.DueUs.Select((at, i) =>
        {
            var tookUs = back.DelayUs[i];
            var afterMs = (at + tookUs - to) / MsUs;
            return $"after losing {what[i]}{(at < to ? " in the flood" : "")} the next picture came in "
                + Told(tookUs < 0 ? double.PositiveInfinity : tookUs / (double)MsUs)
                + (tookUs >= 0 && at < to && afterMs > 0 ? $", {Told(afterMs)} after its end" : "");
        });
        var isKeptOut = !isOne && back.DelayUs.Any(us => us is < 0 or > (long)JoinWithinMs * MsUs);
        return string.Join(", ", told) + (isKeptOut ? $" ({PicturesKeptOut}: known and not prevented)" : "");
    }

    /// <summary>What the PC read and dropped counts, should the sender count what never arrived.</summary>
    private (bool IsStrong, string Told) StrengthOfMessages(string kind, double seconds, int wantedSeconds)
    {
        var flood = "flood." + kind;
        var strong = _notes[Known(flood)].EachSecond.Count(count => count >= FloodPerSecond);
        var (sent, dropped, sockets) = (
            Number(flood, "perSecond"), Change("pc." + kind, "dropped") / seconds, Number(flood, "sockets"));
        // Two send without a pause and are cut each time, and two stay below the limit for that.
        var longestMs = Number(flood, "longestMs");
        var isStrong = strong >= wantedSeconds && Math.Min(sent, dropped) >= FloodPerSecond && sockets >= MostSocketsOfAnAddress
            && longestMs >= LongOpenMs;
        return (isStrong, string.Create(
            CultureInfo.InvariantCulture,
            $"for {seconds:F0} s in {sockets:F0} WebSockets, at most {MostSocketsOfAnAddress:F0} at a time and one of them open for {longestMs:F0} ms; "
            + $"the PC read and dropped {dropped:F0} messages/s, {strong} strong seconds"));
    }

    private (bool IsStrong, string Told) StrengthOf(string kind, bool isOutside, double seconds, int wantedSeconds)
    {
        var flood = "flood." + kind;
        var strong = _notes[Known(flood)].EachSecond.Count(count => count >= FloodPerSecond);
        var rate = Math.Min(Number(flood, "perSecond"), Change("pc." + kind, "accepted") / seconds);
        var (answers, pens) = (Number(flood, "expected") / seconds, Number(flood, "pens") / seconds);
        var isStrong = strong >= wantedSeconds && (isOutside ? rate : answers) >= FloodPerSecond;
        return (isStrong, string.Create(
            CultureInfo.InvariantCulture,
            $"{rate:F0} connections/s for {seconds:F0} s, {(isOutside ? "" : $"{answers:F0}/s with a 404 for /mirror and {pens:F0}/s with /pen open, ")}"
            + $"{strong} strong seconds"));
    }

    private (bool IsStrong, string Told) StrengthOf(string kind, string[] holds, double from, double to, int wantedSeconds)
    {
        var seconds = (to - from) / SecondUs;
        var places = HeldPlaces(holds, from, to);
        var connects = holds.Sum(hold => Number(hold, "perSecond"));
        var asked = holds.Sum(hold => Number(hold, "asked")) / seconds;
        var accepted = Change("pc." + kind, "accepted") / seconds;
        var isStrong = seconds >= wantedSeconds && places >= PlacesOfSeveral && Math.Min(connects, accepted) >= FloodPerSecond;
        return (isStrong, string.Create(
            CultureInfo.InvariantCulture,
            $"{places:F1} places held ({HeldPlaces(holds, from, to, onlySockets: true):F1} WebSockets), {connects:F0} connections/s for "
            + $"{seconds:F0} s, {asked:F0}/s asked for /mirror"));
    }

    private double QuietPictures() => QuietTimes() is { Count: > 1 } times
        ? (times.Count - 1) / ((times[^1] - times[0]) / (double)SecondUs)
        : 0;

    private double QuietGapMs() => QuietTimes() is { Count: > 1 } times
        ? LongestGapUs(times, times[0], times[^1]) / (double)MsUs
        : double.PositiveInfinity;

    private List<long> QuietTimes() => [.. Pictures(MirrorQuiet)[0].Select(one => one.Came)];

    /// <summary>Also until the first and after the last of these times.</summary>
    private static long LongestGapUs(List<long> times, long from, long to)
    {
        var (longest, last) = (0L, from);
        foreach (var at in times.Append(to))
            (longest, last) = (Math.Max(longest, at - last), at);
        return longest;
    }
}
