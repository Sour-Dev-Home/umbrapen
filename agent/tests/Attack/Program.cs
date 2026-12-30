using System.Globalization;
using Umbrapen.Attack;

// Started by scripts/dev/attack-test.sh. No command takes an address: TestNetwork.cs says why.
var number = args.Length > 0 && int.TryParse(args[^1], CultureInfo.InvariantCulture, out var given) ? given : 0;
switch (args)
{
    // On this PC.
    case ["judge", var file, var mode, var broken, ("release" or "development") and var build, ("all" or "mirror") and var rows]:
        return Report(file, mode == "short", broken, build == "release", rows == "mirror");
    case ["break", var name, var folder]:
        Break.All.Single(one => one.Name == name).ApplyToCopy(folder);
        return 0;

    // In the containers.
    case ["route", var role]:
        Routes.AddFor(role);
        return 0;
    case ["pc"]:
        await PcRole.RunAsync();
        return 0;
    case ["ask", var question, var name]:
        Console.WriteLine(await PcRole.AskAsync(question, name));
        return 0;
    case ["self"]:
        TestNetwork.Check(TestNetwork.Pc, TestNetwork.Pc);
        Print(await Senders.SelfAsync());
        return 0;
    case ["relay", _]:
        await RouterRole.RelayAsync(number);
        return 0;
    case ["control"]:
        TestNetwork.Check(TestNetwork.Outside, TestNetwork.Pc);
        using (var patience = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            var isOpen = await Http.OpensPenAsync(TestNetwork.Pc, TestNetwork.ControlPort, patience.Token);
            Print(new Note { What = "control.outside", Numbers = { ["ok"] = isOpen ? 1 : 0 } });
        }

        return 0;
    case ["small", "outside"]:
        TestNetwork.Check(TestNetwork.Outside, TestNetwork.Pc);
        Print(await Senders.SmallAsync("outside"));
        return 0;
    case ["small", "second"]:
        TestNetwork.Check(TestNetwork.Second, TestNetwork.Pc);
        Print(await Senders.SmallAsync("second"));
        return 0;
    case ["crowd"]:
        TestNetwork.Check(TestNetwork.Outside, TestNetwork.Pc);
        Print(await Senders.CrowdAsync());
        return 0;
    case ["occupy", _]:
        TestNetwork.Check(TestNetwork.Stranger, TestNetwork.Pc);
        Print(await Senders.OccupyAsync("stranger.crowd", number));
        return 0;
    case ["hidden"]:
        TestNetwork.Check(TestNetwork.Outside, TestNetwork.RouterOutside);
        Print(await Senders.HiddenAsync("hidden"));
        return 0;
    case ["flood", var kind, _]:
        Print(await Flood.RunAsync(kind, number));
        return 0;
    case ["messages", var kind, _]:
        Print(await Messages.RunAsync(kind, number));
        return 0;
    case ["hold", var kind, var role, var seconds, _]:
        Print(await Hold.RunAsync(kind, role, int.Parse(seconds, CultureInfo.InvariantCulture), number));
        return 0;
    // What an iPad does, from the iPad's container or, for the rows beside the others, from a stranger's.
    case ["as", var role, var what, var name, .. var rest]:
        TestNetwork.Check(TestNetwork.AtHome(role), TestNetwork.Pc);
        Print(what switch
        {
            "build" => [await IPadRole.BuildAsync(name)],
            "pen" => [await IPadRole.PenAsync(name)],
            "pair" => [await IPadRole.PairAsync(name, Convert.FromHexString(rest[0]), Convert.FromHexString(rest[1]))],
            "draw" => [await IPadRole.DrawAsync(name, number)],
            "join" => [await IPadRole.JoinAsync(name, number)],
            "back" => [await IPadRole.BackAsync(name, number)],
            "places" => [await IPadRole.PlacesAsync(name, number)],
            "knock" => [await IPadRole.KnockAsync(name, number)],
            "watch" => [await IPadRole.WatchAsync(name, number)],
            "slow-new" => [await IPadRole.SlowNewAsync(name, number)],
            "slow-early" => [await IPadRole.SlowEarlyAsync(name, number)],
            "mirror-cycles" => await MirrorRole.CyclesAsync(name),
            "mirror-show" => await MirrorRole.ShowAsync(name, number),
            "mirror-long" => await LongLoss.RunAsync(name, number),
            "mirror-returns" => await ComesAndGoes.RunAsync(name, number),
            "mirror-own" => [await OwnAddress.RunAsync(name)],
            "mirror-slow" => await MirrorTimes.SlowAsync(name, number),
            "mirror-left" => await MirrorTimes.LeftAloneAsync(name, number),
            "mirror-stranger" => [await PathTries.StrangerAsync(name, number)],
            "mirror-other" => await PathTries.OtherIPadAsync(name, number),
            "mirror-removed" => await PathTries.RemovedIPadAsync(name, number),
            _ => throw new ArgumentException("No such work for the iPad."),
        });
        return 0;
    default:
        Console.Error.WriteLine("Run scripts/dev/attack-test.sh instead.");
        return 2;
}

static void Print(params Note[] notes) => Array.ForEach(notes, note => note.Print());

// 0: everything passed, or a broken copy was caught in all its rows. 1: not so.
static int Report(string file, bool isShort, string broken, bool isRelease, bool isOnlyMirror)
{
    var notes = File.ReadLines(file).Where(line => line.StartsWith('{')).Select(Note.Read).ToList();
    var rows = new Judge(notes, isShort, isRelease, isOnlyMirror).Rows();
    foreach (var row in rows)
    {
        var verdict = row.Verdict switch { Verdict.Passed => "passed    ", Verdict.Missed => "MISSED    ", _ => "not tested" };
        Console.WriteLine($"{verdict} {row.Name}: {row.Seen}");
    }

    foreach (var note in notes.Where(note => note.What is "pc.start" or "pc.end").OrderByDescending(note => note.What))
    {
        var errors = note.Errors.Select(error => $"{error.Key} {error.Value}").DefaultIfEmpty("none");
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{note.What}: {note.Numbers["memoryMb"]:F0} MB, of it .NET's objects {note.Numbers["heapMb"]:F1} MB, "
            + $"{note.Numbers["threads"]} threads, {note.Numbers["files"]} open files, {note.Numbers["accepted"]} accepted, "
            + $"{note.Numbers["turnedAway"]} turned away, errors: {string.Join(", ", errors)}"));
    }

    if (broken != "nothing")
    {
        var wanted = Break.All.Single(one => one.Name == broken).Catches;
        var unseen = wanted.Except(rows.Where(row => row.Verdict == Verdict.Missed).Select(row => row.Name)).ToList();
        Console.WriteLine(unseen.Count == 0
            ? $"BREAK {broken}: caught"
            : $"BREAK {broken}: NOT CAUGHT by {string.Join(", ", unseen)}");
        return unseen.Count == 0 ? 0 : 1;
    }

    Console.WriteLine(Judge.LastLine(rows, isShort, isOnlyMirror));
    return rows.TrueForAll(row => row.Verdict == Verdict.Passed) ? 0 : 1;
}
