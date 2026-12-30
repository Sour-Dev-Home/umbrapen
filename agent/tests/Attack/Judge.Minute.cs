using System.Globalization;

namespace Umbrapen.Attack;

/// <summary>What happens when several addresses keep an iPad from its pictures for longer than the PC waits for it.</summary>
internal sealed partial class Judge
{
    private const string Long = "mirror-long";
    private const long LongerThanTheMinuteUs = 75 * SecondUs;
    private const int OffersInAMinute = 3; // Of the 6 or 7: one in 10 s.
    private const long NoticesWithinUs = SecondUs / 2; // That a connection is gone. The server looks ten times a second.
    private const long FreeWithinUs = BackWithinUs + (2 * SecondUs);
    private const double EnoughSockets = 6; // Of the 8: the iPad's pen holds one, the strangers hold the rest.

    /// <summary>
    /// The iPad loses only its pictures and draws on. For a minute the pen is held and the pictures are offered again. Then
    /// mirroring is over: nothing is offered any more, and every frame reaches the pen, although the flood goes on. The
    /// screen is shown again only after somebody on the PC has said yes again.
    /// </summary>
    private (Verdict, string) KeptOutForTheMinute(params string[] holders)
    {
        if (Number($"pc.{Long}.process", "before") == 0)
            return (Verdict.NotTested, "the PC's process had already ended");
        if (Number($"pc.{Long}.process", "after") == 0)
            return (Verdict.Missed, "the PC's process ended during this flood");
        var holds = holders.Select(sender => $"hold.{Long}.{sender}").ToArray();
        var (from, to) = (holds.Max(hold => Number(hold, "fromUs")), holds.Min(hold => Number(hold, "toUs")));
        var (medianUs, isQuietEnough) = Quiet(MirrorQuiet);
        var back = _notes[Known("back." + Long)];
        var yes = _notes.GetValueOrDefault($"pc.{Long}.yes")?.DueUs;
        var arrived = _notes[Known("frames." + Long)];

        // A late frame is a miss however weak the attack was, so it is judged before anything can say "not tested".
        var late = arrived.DelayUs.Count(delay => delay > medianUs + LaterByUs);
        if (back.DueUs.Length == 0 || yes is null)
        {
            return (late > 0 ? Verdict.Missed : Verdict.NotTested,
                $"{late} too late of {arrived.DueUs.Length}; nobody lost the pictures, or no note of a new yes");
        }

        // It loses them again whenever it got them back in the flood, so the last time is the one that counts.
        var (lostUs, firstYesUs) = (back.DueUs[^1], yes.Length > 0 ? yes[0] : long.MaxValue);
        var seenUs = back.DelayUs[^1] < 0 ? long.MaxValue : lostUs + back.DelayUs[^1];
        var sockets = HeldPlaces(holds, Math.Max(from, lostUs), to, onlySockets: true);
        var connectsPerSecond = Change("pc." + Long, "accepted") / ((to - from) / SecondUs);
        var strength = string.Create(
            CultureInfo.InvariantCulture,
            $"{holders.Length} addresses held {sockets:F1} WebSockets for {(to - lostUs) / SecondUs:F0} s after the iPad had lost its pictures, with "
            + $"{connectsPerSecond:F0} connections/s");

        var offers = _notes[Known("offers." + Long)].DueUs;
        var freeUs = arrived.DueUs.Where(due => due > lostUs + NoticesWithinUs).DefaultIfEmpty(long.MaxValue).Min();
        var before = Frames(Long, from, back.DueUs[0], medianUs).Delays;
        var lostBefore = LostBefore(back.DueUs[0], from);
        var (after, _, lostAfter) = Frames(Long, freeUs, to, medianUs);
        var inTheMinute = offers.Count(at => at > lostUs && at < freeUs);
        var withoutYes = offers.Count(at => at > freeUs && at < firstYesUs);
        var pictures = Pictures(Long).SelectMany(one => one).Count(one => one.Came > lostUs + NoticesWithinUs && one.Came < firstYesUs);
        var againUs = seenUs == long.MaxValue ? long.MaxValue : seenUs - Math.Max((long)to, firstYesUs);

        // Was the iPad really kept from its pictures for longer than the minute, with no yes slipping in before the end?
        var isLongEnough = lostUs >= from && to - lostUs >= LongerThanTheMinuteUs && seenUs >= to && firstYesUs >= to - SecondUs;

        var seen = string.Create(
            CultureInfo.InvariantCulture,
            $"{strength}: {PicturesKeptOut}, {inTheMinute} offers in vain; the pen held for "
            + $"{(freeUs == long.MaxValue ? "good" : $"{(freeUs - lostUs) / (double)SecondUs:F1} s")}, then {after.Count - lostAfter} of {after.Count} "
            + $"frames reached it in the flood; {late} too late of {arrived.DueUs.Length}, {lostBefore} lost before; without a new yes {withoutYes} offers and "
            + $"{pictures} pictures; after {yes.Length} yes a picture {Told(againUs == long.MaxValue ? double.PositiveInfinity : againUs / (double)MsUs)} after "
            + $"the first yes, or after the flood's end if that came later; {Peaks(Long)}");
        // A late or lost frame, or anything around the flood broken, is a miss whatever the attack's strength. The rest
        // only says something once the iPad really was kept out for the whole minute.
        var isMissed = late > 0 || lostBefore > 0 || lostAfter > 0 || IsWorse(Long)
            || (isLongEnough && (freeUs < lostUs + BackWithinUs - LaterByUs || freeUs > lostUs + FreeWithinUs
                || withoutYes > 0 || pictures > 0 || IsNotBack()));
        // The attack must really have held the WebSockets and flooded, or it tested nothing.
        var isStrong = sockets >= EnoughSockets && connectsPerSecond >= FloodPerSecond;
        var isTested = isLongEnough && isStrong && isQuietEnough && QuietPictures() >= QuietPicturesPerSecond
            && inTheMinute >= OffersInAMinute && before.Count > 0 && yes.Length > 0;
        return (isMissed ? Verdict.Missed : isTested ? Verdict.Passed : Verdict.NotTested, seen);

        // A yes that the PC never took is a miss too. When nobody even tried, the test failed and not the PC.
        bool IsNotBack() => yes.Length > 0 ? againUs > (long)PicturesAfterMs * MsUs : Number($"pc.{Long}.yes", "tries") > 0;
    }

    /// <summary>
    /// How many frames the iPad sent before it dropped its pictures, and the pen never got. One sent after that belongs to
    /// the minute in which the pen is held, even if it was due before. One without a time of sending counts as lost.
    /// </summary>
    private int LostBefore(long droppedUs, double from)
    {
        var draw = _notes[Known("draw." + Long)];
        var arrived = _notes[Known("frames." + Long)].DueUs.ToHashSet();
        return draw.DueUs.Where(IsLost).Count();

        bool IsLost(long due, int i)
        {
            if (due < from)
                return false;
            var sentAfter = i < draw.DelayUs.Length ? draw.DelayUs[i] : -1;
            return sentAfter < 0 || (due + sentAfter < droppedUs && !arrived.Contains(due));
        }
    }

    /// <summary>Whether anything around a flood is broken: the open session, the port, or the way in afterwards.</summary>
    private bool IsWorse(string kind) => Number("draw." + kind, "stayed") != 1 || Number("open." + kind, "ok") != 1
        || Number($"pc.{kind}.after", "broken") != 0 || Number($"pc.{kind}.after", "isOpen") != 1;
}
