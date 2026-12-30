using Umbrapen.Attack;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>The notes about <c>/mirror</c> of a round within every limit, for the tests to change.</summary>
public sealed partial class AttackJudgeTests
{
    private void PutMirror()
    {
        Script(Cycled);
        Script(Attacked);
        foreach (var who in new[] { "stranger", "other", "removed", "own" })
            Asks($"tries.{Cycled}.{who}", Cycled);
        Answer($"tries.{Cycled}.own", Cycled, -1, PathState.Offered, PathAnswer.WebSocket);
        Asks($"tries.{Attacked}.stranger", Attacked);
        Answer($"tries.{Attacked}.stranger", Attacked, 0, PathState.After, PathAnswer.Refused);
        Put($"talks.tries.{Cycled}.other", ("talks", 20), ("busy", 18), ("offers", 0));
        Put($"old-key.tries.{Cycled}.removed", ("wasRemoved", 1), ("tries", 200), ("answers", 0));
        Holds(Attacked, 12, "stranger2");

        Put("pc.mirror-own.states", ("failed", -1), ("isOver", 1), ("questions", 0));
        _notes["own.mirror-own"] = new Note
        {
            What = "own.mirror-own",
            Numbers = { ["opened"] = 30, ["spoke"] = 24, ["bytes"] = 0, ["longestMs"] = 5_300, ["firstTries"] = 5 },
            DueUs = [1, 2, 3, 4, 5],
            DelayUs = [40_000, 600_000, 300_000, 4_500_000, 14_000],
            EachSecond = [2, 3, 4, 3, 0],
        };
        PutSlow();
        Timed(
            (0, MirrorState.Running), (600.3, MirrorState.Paused), (601.8, MirrorState.Running), (1_202, MirrorState.Paused),
            (1_801.9, MirrorState.None));
        Put("ipad.mirror-timed", ("connections", 1), ("wokenByTouch", 1), ("touchesAfter", 30), ("offersAfter", 0), ("isConnected", 1));
        _notes["tries.mirror-timed"] = new Note
        {
            What = "tries.mirror-timed",
            DueUs = [.. Enumerable.Range(0, 20).Select(i => StartUs + (i * 100 * Ms))],
            DelayUs = [.. Enumerable.Repeat(Ms, 20)],
            EachSecond = [.. Enumerable.Repeat((long)PathAnswer.LikeAMadeUpPath, 20)],
        };
        Holds("mirror-timed", 12, "stranger2");
        PutMirrorFloods();

        Put("pc.mirror-returns.process", ("before", 1), ("after", 1));
        Pc("mirror-returns");
        foreach (var when in new[] { "before", "after" })
            (_notes[$"pc.mirror-returns.{when}"].Numbers["memoryMb"], _notes[$"pc.mirror-returns.{when}"].Numbers["heapMb"]) = (150, 2);
        Draw("mirror-returns", _ => 300);
        Put("open.mirror-returns", ("ok", 1));
        Put("peaks.mirror-returns", ("memoryMb", 90), ("threads", 30));
        PutReturns(58);
    }

    private void PutReturns(int times) => _notes["returns.mirror-returns"] = new Note
    {
        What = "returns.mirror-returns",
        DueUs = [.. Enumerable.Range(0, times).Select(i => StartUs + (i * Second))],
        DelayUs = [.. Enumerable.Repeat(900 * Ms, times)],
    };

    private void PutSlow()
    {
        Put("pc.mirror-slow.held", ("fromUs", StartUs + (10 * Second)), ("toUs", StartUs + (21 * Second)));
        Pictures(
            "mirror-slow",
            [
                .. Enumerable.Range(0, 200).Select(i => (StartUs + (5 * Second) + (i * 37 * Ms), 0)),
                .. Enumerable.Range(0, 20).Select(i => (StartUs + (22 * Second) + (i * 50 * Ms), 1)),
            ]);
        Slow(
            (13, PathAnswer.Other, MirrorCycles.New), (14, PathAnswer.LikeAMadeUpPath, MirrorCycles.Older),
            (15, PathAnswer.Other, MirrorCycles.New), (17, PathAnswer.Other, MirrorCycles.New),
            (22, PathAnswer.WebSocket, MirrorCycles.New));
    }

    private void Slow(params (int Second, PathAnswer Came, long Way)[] tries) => _notes["tries.mirror-slow"] = new Note
    {
        What = "tries.mirror-slow",
        Numbers = { ["droppedAtUs"] = StartUs + (12_500 * Ms), ["offers"] = 2 },
        DueUs = [.. tries.Select(one => StartUs + (one.Second * Second))],
        DelayUs = [.. tries.Select(_ => 5 * Ms)],
        EachSecond = [.. tries.Select(one => ((long)one.Came * 10) + one.Way)],
    };

    private void Timed(params (double Seconds, MirrorState State)[] states) => _notes["pc.mirror-timed"] = new Note
    {
        What = "pc.mirror-timed",
        Numbers = { ["elapsedSeconds"] = 2_000, ["made"] = 9, ["madeInTheDark"] = 0 },
        DueUs = [.. states.Select(one => (long)(one.Seconds * Second))],
        DelayUs = [.. states.Select(_ => 9L)],
        EachSecond = [.. states.Select(one => (long)one.State)],
    };

    private void PutMirrorFloods()
    {
        Draw("mirror-quiet", _ => 300, frames: 600);
        Pictures("mirror-quiet", [.. Enumerable.Range(0, 300).Select(i => (StartUs + (i * 33 * Ms), 0))]);
        foreach (var kind in _mirrorFloods)
        {
            if (kind != "mirror-several")
            {
                Put(
                    "flood." + kind, ("fromUs", StartUs), ("toUs", StartUs + (80 * Second)), ("perSecond", 5_000),
                    ("expected", 80_000), ("pens", 40_000));
                EachSecond(kind, _ => 1_000);
            }

            Around(kind);
            Draw(kind, _ => 2_000);
            Pictures(kind, [.. Enumerable.Range(0, 1_800).Select(i => (StartUs + (i * 33 * Ms), 0))]);
            Back(kind, (62, 0.3), (64, 0.4));
        }

        HoldsFor(70, "mirror-several", 12, "stranger", "stranger2", "stranger3");
        Pc("mirror-messages", dropped: 800_000);
        _notes["flood.mirror-messages"].Numbers["sockets"] = 24;
        _notes["flood.mirror-messages"].Numbers["longestMs"] = 10_000;
        PutLong();
    }

    /// <summary>What is noted about the PC around each flood.</summary>
    private void Around(string kind)
    {
        Put($"pc.{kind}.process", ("before", 1), ("after", 1));
        Pc(kind);
        Put("open." + kind, ("ok", 1));
        Put("peaks." + kind, ("memoryMb", 90), ("threads", 30));
    }

    /// <summary>When the iPad lost its pictures, and after how long the next one came, or never for -1.</summary>
    private void Back(string kind, params (double At, double Took)[] losses) => _notes["back." + kind] = new Note
    {
        What = "back." + kind,
        DueUs = [.. losses.Select(one => StartUs + (long)(one.At * Second))],
        DelayUs = [.. losses.Select(one => one.Took < 0 ? -1 : (long)(one.Took * Second))],
    };

    /// <summary>
    /// The iPad loses its pictures after 10 s of a flood of 105 s. The pen is free after 60.2 s, somebody says yes right after
    /// the flood, and 10.7 s later there is a picture again.
    /// </summary>
    private void PutLong(double freeAfter = 60.2, double yesAt = 105.3, double seenAt = 116)
    {
        const string Kind = "mirror-long";
        Around(Kind);
        HoldsFor(105, Kind, 12, "stranger", "stranger2");
        Draw(Kind, i => i * (long)FrameUs is var at && (at <= 10 * Second || at >= (10 + freeAfter) * Second) ? 2_000 : null, 8_000);
        Back(Kind, (10, seenAt - 10));
        Offers(0.1, 10.2, 20.3, 30.4, 40.5, 50.6);
        Pictures(
            Kind,
            [
                .. Enumerable.Range(0, 290).Select(i => (StartUs + (i * 33 * Ms), 0)),
                .. Enumerable.Range(0, 30).Select(i => (StartUs + (long)(seenAt * Second) + (i * 33 * Ms), 1)),
            ]);
        _notes["pc.mirror-long.yes"] = new Note { What = "pc.mirror-long.yes", DueUs = [StartUs + (long)(yesAt * Second)] };
    }

    /// <summary>So many seconds after the iPad lost its pictures in the long flood.</summary>
    private void Offers(params double[] after) => _notes["offers.mirror-long"] = new Note
    {
        What = "offers.mirror-long",
        DueUs = [.. after.Select(one => StartUs + (long)((10 + one) * Second))],
    };

    /// <summary>Every cycle: 0.6 s without an offer, 0.8 s each with one, with pictures and after the end.</summary>
    private void Script(string script)
    {
        var (atUs, states, ends, closes, pictures) = (
            StartUs, new List<(long From, long Took, long Code)>(), new List<(long At, long Cycle)>(),
            new List<(long At, long Number)>(), new List<(long Made, int Number)>());
        var stops = new List<(long At, long Number)>();
        var cycles = MirrorCycles.Of(script);
        for (var i = 0; i < cycles.Length; i++)
        {
            Goes(PathState.None, 600);
            var isLost = cycles[i] is MirrorCycles.PicturesLost or MirrorCycles.PenLost;
            for (var which = 0; which < (isLost ? 2 : 1); which++)
            {
                Goes(PathState.Offered, cycles[i] == MirrorCycles.NobodyTakes ? 10_050 : 800);
                if (cycles[i] == MirrorCycles.NobodyTakes)
                    continue;
                var number = (i * 10) + which;
                pictures.AddRange(Enumerable.Range(0, 16).Select(n => (atUs + (n * 50 * Ms), number)));
                // The PC needs 3 s of silence to know that the pen's connection is gone.
                var isPenGone = cycles[i] == MirrorCycles.PenLost && which == 0;
                Goes(PathState.Taken, isPenGone ? 3_800 : 800);
                closes.Add((atUs + (20 * Ms), number));
                if (MirrorCycles.IsOfThePc(cycles[i]))
                    ends.Add((atUs - Ms, i));
                else if (cycles[i] != MirrorCycles.PicturesLost || which == 1)
                    stops.Add((atUs - ((isPenGone ? 3_000 : 5) * Ms), number));
            }

            Goes(PathState.After, cycles[i] == MirrorCycles.Pause ? 2_800 : 800);

            void Goes(PathState state, long ms)
            {
                states.Add((atUs, ms * Ms, MirrorCycles.Code(i, state)));
                atUs += ms * Ms;
            }
        }

        Put("ipad." + script, ("cycles", cycles.Length), ("cameBack", 0));
        _notes[$"pc.{script}.states"] = new Note
        {
            What = $"pc.{script}.states",
            Numbers = { ["failed"] = -1, ["isOver"] = 1, ["questions"] = 0 },
            DueUs = [.. states.Select(one => one.From)],
            DelayUs = [.. states.Select(one => one.Took)],
            EachSecond = [.. states.Select(one => one.Code)],
        };
        _notes[$"pc.{script}.ends"] = new Note
        {
            What = $"pc.{script}.ends",
            DueUs = [.. ends.Select(one => one.At)],
            DelayUs = [.. ends.Select(_ => 0L)],
            EachSecond = [.. ends.Select(one => one.Cycle)],
        };
        _notes["closes." + script] = new Note
        {
            What = "closes." + script,
            DueUs = [.. closes.Select(one => one.At)],
            EachSecond = [.. closes.Select(one => one.Number)],
        };
        _notes["stops." + script] = new Note
        {
            What = "stops." + script,
            DueUs = [.. stops.Select(one => one.At)],
            EachSecond = [.. stops.Select(one => one.Number)],
        };
        _notes[$"pc.{script}.made"] = new Note
        {
            What = $"pc.{script}.made",
            DueUs = [.. Enumerable.Range(0, cycles.Length).Select(i => (long)i)],
            EachSecond = [.. cycles.Select(cycle => cycle == MirrorCycles.NobodyTakes ? 0L : 16)],
            DelayUs = [.. cycles.Select(_ => 0L)],
        };
        Pictures(script, [.. pictures]);
    }

    /// <summary>These, or one more for a note that has some.</summary>
    private void Pictures(string name, params (long Made, int Number)[] pictures)
    {
        var had = pictures.Length == 1 ? _notes["pictures." + name] : new Note { What = "pictures." + name };
        _notes[had.What] = new Note
        {
            What = had.What,
            DueUs = [.. had.DueUs, .. pictures.Select(one => one.Made)],
            DelayUs = [.. had.DelayUs, .. pictures.Select(_ => 2 * Ms)],
            EachSecond = [.. had.EachSecond, .. pictures.Select(one => (long)one.Number)],
        };
    }

    /// <summary>One try every 50 ms from the first state to the last, each with the answer of a made-up path.</summary>
    private void Asks(string what, string script)
    {
        var states = _notes[$"pc.{script}.states"];
        var count = (int)((states.DueUs[^1] + states.DelayUs[^1] - StartUs) / (50 * Ms));
        _notes[what] = new Note
        {
            What = what,
            DueUs = [.. Enumerable.Range(0, count).Select(i => StartUs + (i * 50 * Ms))],
            DelayUs = [.. Enumerable.Repeat(Ms, count)],
            EachSecond = [.. Enumerable.Repeat((long)PathAnswer.LikeAMadeUpPath, count)],
        };
    }

    /// <summary>Another answer in this state of this cycle, or of every cycle for -1.</summary>
    private void Answer(string what, string script, int cycle, PathState state, PathAnswer came, int most = int.MaxValue)
    {
        var (states, tries) = (_notes[$"pc.{script}.states"], _notes[what]);
        for (var i = 0; i < tries.DueUs.Length && most > 0; i++)
        {
            var at = Array.FindLastIndex(states.DueUs, from => from <= tries.DueUs[i]);
            var (seenCycle, seenState) = MirrorCycles.Read(states.EachSecond[at]);
            if (seenState != state || (cycle >= 0 && seenCycle != cycle))
                continue;
            tries.EachSecond[i] = (long)came;
            most--;
        }
    }
}
