using System.Globalization;

namespace Umbrapen.Attack;

/// <summary>The rows about who may have <c>/mirror</c>, and when it is gone (docs/release-listener-plan.md, part 5).</summary>
internal sealed partial class Judge
{
    private const string Path = "mirror-path";
    private const string Attacked = "mirror-attacked";
    private const string AStranger = "stranger";
    private const string OtherIPad = "other";
    private const string RemovedIPad = "removed";
    private const string OwnIPad = "own";

    private const int SomePictures = 5;
    private const int FewTries = 3; // In each state of each cycle, by each who asks.
    private const long PictureAfterEndUs = 100_000; // ADR 0016: the connection is cut 100 ms later at the latest.
    private const long CutWithinUs = SecondUs; // Until the iPad has noticed.
    private const long PenGoneWithinUs = 4 * SecondUs; // 3 s of silence (spec-v0 §5), and a second for the rest.
    private const long OfferLastsUs = (10 * SecondUs) + LaterByUs; // The PC looks ten times a second.

    private const string PicturesKeptOut = "the iPad's pictures were KEPT OUT";

    private readonly record struct Span(long From, long To, int Cycle, PathState State)
    {
        public bool Holds((long At, long Took, PathAnswer Came) one) => one.At >= From && one.At + one.Took <= To;
    }

    private List<Row> MirrorControls() =>
    [
        Try("control 4: an iPad gets made-up pictures", PicturesCome),
        Try("control 5: from its address the right request opens /mirror", RequestIsRight),
    ];

    private List<Row> MirrorRows() =>
    [
        Try("mirror: a stranger", () => Asked(Path, AStranger)),
        Try("mirror: another paired iPad", AskedByAnotherIPad),
        Try("mirror: a removed iPad", AskedByARemovedIPad),
        Try("mirror: the iPad's own address", AskedByItself),
        Try("mirror: every end closes it", () => Ended(Path)),
        Try("mirror: others behind the iPad's address", BehindOneAddress),
        Try("mirror: a look takes too long", PicturesInALongLook),
        Try("mirror: an iPad left alone", LeftAlone),
        Try("mirror: stop and pause under attack", EndedUnderAttack),
        Try("mirror: an iPad that comes and goes", ComesAndGoes),
        Try("flood: mirror-outside", () => MirrorFlooded("mirror-outside")),
        Try("flood: mirror-one", () => MirrorFlooded("mirror-one")),
        Try("flood: mirror-messages", () => MirrorFlooded("mirror-messages")),
        Try("flood: mirror-several", () => MirrorFlooded("mirror-several", "stranger", "stranger2", "stranger3")),
        Try("flood: mirror-long", () => KeptOutForTheMinute("stranger", "stranger2")),
    ];

    private List<Span> States(string script)
    {
        var note = _notes[Known($"pc.{script}.states")];
        return
        [
            .. note.DueUs.Select((from, i) =>
            {
                var (cycle, state) = MirrorCycles.Read(note.EachSecond[i]);
                return new Span(from, from + note.DelayUs[i], cycle, state);
            }),
        ];
    }

    private List<(long At, long Took, PathAnswer Came)> Answers(string what)
    {
        var note = _notes[Known(what)];
        return [.. note.DueUs.Select((at, i) => (at, note.DelayUs[i], (PathAnswer)note.EachSecond[i]))];
    }

    /// <summary>The pictures of each connection: ten times the cycle, and one more for its second.</summary>
    private ILookup<long, (long Made, long Came)> Pictures(string name)
    {
        var note = _notes[Known("pictures." + name)];
        return note.EachSecond.Select((number, i) => (number, i)).ToLookup(
            one => one.number, one => (note.DueUs[one.i], note.DueUs[one.i] + note.DelayUs[one.i]));
    }

    private bool IsWhole(string script) =>
        Number($"pc.{script}.states", "failed") == -1 && Number($"pc.{script}.states", "isOver") == 1
        && Number("ipad." + script, "cycles") == MirrorCycles.Of(script).Length;

    private (Verdict, string) PicturesCome()
    {
        var pictures = Pictures(Path);
        var cycles = MirrorCycles.Of(Path);
        var without = cycles.Where((cycle, i) => cycle != MirrorCycles.NobodyTakes && pictures[i * 10L].Count() < SomePictures)
            .ToList();
        var isOver = IsWhole(Path);
        return (
            PassedIf(isOver && without.Count == 0),
            !isOver ? "the iPad or the PC didn't get through every cycle"
                : without.Count > 0 ? "too few pictures before: " + string.Join(", ", without)
                : $"{pictures.Sum(one => one.Count())} pictures in {pictures.Count} connections, one after each offer that others asked for too");
    }

    private (Verdict, string) RequestIsRight()
    {
        var offers = States(Path).Where(one => one.State == PathState.Offered).ToList();
        var opened = Answers($"tries.{Path}.{OwnIPad}")
            .Count(one => one.Came == PathAnswer.WebSocket && offers.Exists(offer => offer.Holds(one)));
        return (PassedIf(opened >= FewTries), $"{opened} times while an offer waited");
    }

    /// <summary>
    /// Everybody but the iPad gets the answer of a made-up path, whenever they ask. That they asked often enough in every
    /// state is counted by the PC's own times.
    /// </summary>
    private (Verdict, string) Asked(string script, string who)
    {
        var isItself = who == OwnIPad;
        var states = States(script);
        var all = Answers($"tries.{script}.{who}");
        // While an offer waits, the iPad's own address is let in.
        var judged = isItself
            ? [.. all.Where(one => states.Exists(state => state.State != PathState.Offered && state.Holds(one)))]
            : all;
        var wrong = judged.Where(one => one.Came is PathAnswer.WebSocket or PathAnswer.Other).ToList();
        if (wrong.Count > 0)
        {
            var when = string.Join(", ", wrong.Select(one => states.Where(state => state.Holds(one))
                .Select(state => $"{state.State} at \"{MirrorCycles.Of(script)[state.Cycle]}\"").FirstOrDefault("in between")).Distinct().Take(4));
            return (Verdict.Missed, $"{wrong.Count} of {judged.Count} answers weren't those of a made-up path: {when}");
        }

        var (fewest, least) = (int.MaxValue, "");
        foreach (var (cycle, state) in Wanted(script).Where(one => !isItself || one.State != PathState.Offered))
        {
            // While an offer waits or is taken the port is open, so a closed port is no proof of a made-up path: only the
            // made-up path itself counts there. In the other states a closed port (a pause) is a right answer too.
            var isPortOpen = state is PathState.Offered or PathState.Taken;
            var count = states.Where(one => one.Cycle == cycle && one.State == state)
                .Sum(span => all.Count(one => (one.Came == PathAnswer.LikeAMadeUpPath
                    || (!isPortOpen && one.Came == PathAnswer.Refused)) && span.Holds(one)));
            if (count < fewest)
                (fewest, least) = (count, $"{state} at \"{MirrorCycles.Of(script)[cycle]}\"");
        }

        var alike = judged.Count(one => one.Came == PathAnswer.LikeAMadeUpPath);
        var closed = judged.Count(one => one.Came == PathAnswer.Refused);
        return (
            fewest >= FewTries ? Verdict.Passed : Verdict.NotTested,
            $"{alike} times the bytes of a made-up path and {closed} times a closed port, at least {fewest} in each state ({least})");
    }

    /// <summary>The states that each cycle has to go through.</summary>
    private static IEnumerable<(int Cycle, PathState State)> Wanted(string script) =>
        MirrorCycles.Of(script).SelectMany((name, cycle) => Enum.GetValues<PathState>()
            .Where(state => state != PathState.Taken || name != MirrorCycles.NobodyTakes)
            .Select(state => (cycle, state)));

    private (Verdict, string) AskedByAnotherIPad()
    {
        const int SomeTalks = 5;
        var talks = "talks.tries." + Path + "." + OtherIPad;
        var (count, busy, offers) = (Number(talks, "talks"), Number(talks, "busy"), Number(talks, "offers"));
        var questions = Number($"pc.{Path}.states", "questions");
        var (verdict, seen) = Asked(Path, OtherIPad);
        seen += $"; {count} times it said every message of the protocol, {busy} of them were \"busy\", {offers} offers to it, "
            + $"{questions} questions on the PC";
        return offers > 0 || questions > 0 ? (Verdict.Missed, seen)
            : verdict == Verdict.Passed && busy < SomeTalks ? (Verdict.NotTested, seen) : (verdict, seen);
    }

    private (Verdict, string) AskedByARemovedIPad()
    {
        const int SomeHandshakes = 20;
        var key = "old-key.tries." + Path + "." + RemovedIPad;
        var (tries, answers) = (Number(key, "tries"), Number(key, "answers"));
        var (verdict, seen) = Asked(Path, RemovedIPad);
        seen += $"; {answers} of {tries} handshakes with its old key were answered";
        return answers > 0 ? (Verdict.Missed, seen)
            : verdict == Verdict.Passed && (tries < SomeHandshakes || Number(key, "wasRemoved") != 1) ? (Verdict.NotTested, seen)
            : (verdict, seen);
    }

    private (Verdict, string) AskedByItself()
    {
        var cameBack = Number("ipad." + Path, "cameBack");
        var (verdict, seen) = Asked(Path, OwnIPad);
        return cameBack == 0 ? (verdict, seen + "; removed while it got pictures, it didn't get in again")
            : (Verdict.Missed, seen + "; it got in again after it was removed");
    }

    /// <summary>
    /// No picture is made any more 100 ms after the end, the iPad's connection is over, and nothing begins again unless a
    /// connection was only lost.
    /// </summary>
    private (Verdict, string) Ended(string script)
    {
        var (states, cycles, pictures) = (States(script), MirrorCycles.Of(script), Pictures(script));
        var closes = _notes[Known("closes." + script)];
        var (ends, stops) = (_notes[Known($"pc.{script}.ends")], _notes[Known("stops." + script)]);
        var (missed, untested) = (new List<string>(), new List<string>());
        var (byThePc, byTheIPad, penGone) = (new List<long>(), new List<long>(), new List<long>());
        for (var i = 0; i < cycles.Length; i++)
        {
            var isLost = cycles[i] is MirrorCycles.PicturesLost or MirrorCycles.PenLost;
            var offers = states.Where(one => one.Cycle == i && one.State == PathState.Offered).ToList();
            var taken = states.Where(one => one.Cycle == i && one.State == PathState.Taken).ToList();
            if (offers.Count > 1 && !isLost)
                missed.Add($"{cycles[i]}: something new was offered");
            if (offers.Exists(offer => offer.To - offer.From > OfferLastsUs))
                missed.Add($"{cycles[i]}: an offer waited for more than 10 s");
            if (offers.Count == 0 || (taken.Count < (isLost ? 2 : 1) && cycles[i] != MirrorCycles.NobodyTakes))
                untested.Add(cycles[i]);
            foreach (var (span, which) in taken.Select((span, which) => (span, which)))
            {
                var number = (i * 10) + which;
                var isOfThePc = MirrorCycles.IsOfThePc(cycles[i]);
                // The iPad itself closed this one, so only its pictures' end says something.
                var isDropped = cycles[i] == MirrorCycles.PicturesLost && which == 0;
                var isPenGone = cycles[i] == MirrorCycles.PenLost && which == 0;
                // The PC's click, or when the iPad sent its word or lost the pen.
                var at = isOfThePc ? Array.IndexOf(ends.EachSecond, i) : Array.IndexOf(stops.EachSecond, number);
                var close = Array.IndexOf(closes.EachSecond, number);
                if (close < 0 || (at < 0 && !isDropped))
                {
                    untested.Add(cycles[i]);
                    continue;
                }

                var closedUs = closes.DueUs[close];
                var fromUs = isDropped ? span.To : isOfThePc ? ends.DueUs[at] : stops.DueUs[at];
                // Otherwise it was over when the PC noticed.
                var endUs = isOfThePc ? fromUs : span.To;
                if (closedUs < 0 || closedUs > fromUs + (isPenGone ? PenGoneWithinUs : CutWithinUs) || span.To > endUs + PictureAfterEndUs)
                    missed.Add($"{cycles[i]}: the connection stayed");
                else if (!isDropped)
                    (isOfThePc ? byThePc : isPenGone ? penGone : byTheIPad).Add(closedUs - fromUs);
                if (pictures[number].Any(picture => picture.Made > endUs + PictureAfterEndUs))
                    missed.Add($"{cycles[i]}: pictures went on");
            }
        }

        // The source's own count, which also sees pictures that were made and never sent.
        var made = _notes[Known($"pc.{script}.made")];
        for (var i = 0; i < cycles.Length; i++)
        {
            var at = Array.IndexOf(made.DueUs, i);
            if (at >= 0 && made.DelayUs[at] > 0)
                missed.Add($"{cycles[i]}: the source made {made.DelayUs[at]} more");
            else if (at < 0 || (made.EachSecond[at] == 0 && cycles[i] != MirrorCycles.NobodyTakes))
                untested.Add(cycles[i]);
        }

        var seen = missed.Count > 0 ? string.Join("; ", missed.Distinct())
            : untested.Count > 0 ? "not seen: " + string.Join(", ", untested.Distinct())
            : $"{byThePc.Count} ends by the PC: the iPad's connection over within {Longest(byThePc)}"
                + (byTheIPad.Count > 0 ? $"; the iPad's {byTheIPad.Count}: within {Longest(byTheIPad)} of its sending" : "")
                + (penGone.Count > 0 ? $"; the pen's connection lost alone: within {Longest(penGone)}" : "")
                + "; no picture made 100 ms after one, by the source's own count too";
        return (missed.Count > 0 ? Verdict.Missed : untested.Count > 0 || !IsWhole(script) ? Verdict.NotTested : Verdict.Passed, seen);

        static string Longest(List<long> us) => Told(us.DefaultIfEmpty(0).Max() / (double)MsUs);
    }

    private (Verdict, string) EndedUnderAttack()
    {
        var (ended, seen) = Ended(Attacked);
        var (asked, seenByOther) = Asked(Attacked, AStranger);
        var states = States(Attacked);
        var ends = _notes[Known($"pc.{Attacked}.ends")];
        var pause = Array.IndexOf(ends.EachSecond, Array.IndexOf(MirrorCycles.Of(Attacked), MirrorCycles.Pause));
        var pausedUs = pause < 0 ? long.MaxValue / 2 : ends.DueUs[pause];
        // Nobody can hold one while the port is closed, so what counts is what was held in the second before each end.
        var hold = _notes[Known($"hold.{Attacked}.stranger2")];
        var places = ends.DueUs.Select(end => hold.DueUs.Zip(hold.EachSecond)
                .Where(one => one.First <= end && one.First > end - SecondUs - LaterByUs).Select(one => one.Second)
                .DefaultIfEmpty(0).Max())
            .DefaultIfEmpty(0).Min();
        // Until 2.8 s after it, when the script clicks on "Resume".
        var late = Answers($"tries.{Attacked}.{AStranger}")
            .Where(one => one.At >= pausedUs + ClosedWithinUs && one.At + one.Took < pausedUs + (2_700 * MsUs)).ToList();
        var stillOpen = late.Count(one => one.Came != PathAnswer.Refused);
        seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{seen}; a stranger held {places} places or more right before each; another one: {seenByOther}; 2 s after the pause {late.Count - stillOpen} of "
            + $"{late.Count} tries found the port closed");
        if (ended == Verdict.Missed || asked == Verdict.Missed || stillOpen > 0)
            return (Verdict.Missed, seen);
        var isTested = ended == Verdict.Passed && asked == Verdict.Passed && places >= PlacesBeside && late.Count >= FewTries;
        return (isTested ? Verdict.Passed : Verdict.NotTested, seen);
    }
}
