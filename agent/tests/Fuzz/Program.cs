using System.Runtime.InteropServices;
using SharpFuzz;
using SharpFuzz.Common;
using Umbrapen.Fuzz;

// What run.sh and the Dockerfile call. With a target's name alone, libfuzzer-dotnet is the parent process and sends the
// inputs.
const int MapBytes = 1 << 16;
UseOwnMap();
switch (args)
{
    case ["instrument", .. var assemblies]:
        return Instrument(assemblies);
    case ["seeds", var folder]:
        Seeds.Write(folder);
        return 0;
    case ["replay", var name, var file]:
        Target(name)(File.ReadAllBytes(file));
        Console.WriteLine("no finding");
        return 0;
    case ["edges", var name, var folder]:
        Console.WriteLine(CountEdges(Target(name), folder));
        return 0;
    case [var name]:
        Fuzzer.LibFuzzer.Run(Target(name));
        return 0;
    default:
        Console.Error.WriteLine("usage: Umbrapen.Fuzz TARGET | replay TARGET FILE | edges TARGET FOLDER | seeds FOLDER");
        return 2;
}

static ReadOnlySpanAction Target(string name) => name switch
{
    "message" => MessageTarget.Run,
    "envelope" => EnvelopeTarget.Run,
    "picture" => PictureTarget.Run,
#if DEBUG
    "tiles" => TilesTarget.Run,
#endif
    "handshake" => HandshakeTarget.Run,
    "pairing" => PairingTarget.Run,
    "session" => SessionTarget.Run,
    _ => throw new ArgumentException($"No target {name}"),
};

// The counters are written through a pointer that is null until somebody sets it, and instrumented code already runs
// before the driver gives its own.
static unsafe void UseOwnMap() => Trace.SharedMem = (byte*)NativeMemory.AllocZeroed(MapBytes);

static int Instrument(string[] assemblies)
{
    foreach (var assembly in assemblies)
    {
        var types = Fuzzer.Instrument(assembly, static _ => true, Options.Value).Count();
        Console.WriteLine($"instrumented {types} types in {Path.GetFileName(assembly)}");
        if (types == 0)
            return 1;
    }

    return assemblies.Length > 0 ? 0 : 2;
}

// How many different edges the inputs in a folder reach together. 0 means that nothing was instrumented.
static unsafe int CountEdges(ReadOnlySpanAction target, string folder)
{
    var map = new Span<byte>(Trace.SharedMem, MapBytes);
    var reached = new bool[MapBytes];
    foreach (var file in Directory.EnumerateFiles(folder))
    {
        map.Clear();
        Trace.PrevLocation = 0;
        try
        {
            target(File.ReadAllBytes(file));
        }
        catch
        {
            Console.Error.WriteLine($"finding: {file}");
            throw;
        }

        for (var i = 0; i < MapBytes; i++)
            reached[i] |= map[i] != 0;
    }

    return reached.Count(edge => edge);
}
