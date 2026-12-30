namespace Umbrapen.Attack;

/// <summary>Whether <c>/mirror</c> has something to offer, as the PC itself saw it.</summary>
internal enum PathState
{
    /// <summary>An iPad is connected and nothing was offered yet.</summary>
    None,
    Offered,
    Taken,

    /// <summary>After an end, until the next iPad comes.</summary>
    After,
}

/// <summary>What came back from a request for <c>/mirror</c>.</summary>
internal enum PathAnswer
{
    /// <summary>Byte for byte the answer that a made-up path gets a moment later, but for the date.</summary>
    LikeAMadeUpPath,
    WebSocket,
    Other,

    /// <summary>The port is closed, or closed it: nobody answered.</summary>
    Refused,

    /// <summary>Nothing in time, or no made-up path to compare it with. It counts for nothing.</summary>
    Unknown,
}

/// <summary>
/// What the PC and the iPad go through one after another, so that <c>/mirror</c> is seen in every state and after every
/// end. Both sides read these lists. The iPad says which one it is at by the number of the stroke that it draws.
/// </summary>
internal static class MirrorCycles
{
    public const ushort FirstStroke = 1_000;

    /// <summary>In the note about a long look: tried on a new connection, or on one from before it.</summary>
    public const long New = 0;
    public const long Older = 1;

    // Ends that the PC makes.
    public const string Stop = "stop";
    public const string Pause = "pause";
    public const string Lock = "lock";
    public const string Sleep = "sleep";
    public const string NewCode = "a new code";
    public const string OtherMonitor = "another monitor";
    public const string Removed = "the iPad is removed";

    // Ends that the iPad makes, or time.
    public const string StopOnIPad = "the iPad's stop";
    public const string Goodbye = "the iPad's goodbye";
    public const string PicturesLost = "the pictures' connection is lost";
    public const string PenLost = "the pen's connection is lost";
    public const string NobodyTakes = "nobody takes the offer";

    // While others at the iPad's own address ask for the pictures too.
    public const string Race = "at once";
    public const string Late = "after 1.5 s";
    public const string Alone = "alone again";

    private static readonly string[] _path =
    [
        Stop, Pause, Lock, Sleep, NewCode, OtherMonitor, StopOnIPad, Goodbye, PicturesLost, PenLost, NobodyTakes, Removed,
    ];

    // The pause first, so that others still ask when its port has to be closed.
    private static readonly string[] _attacked = [Pause, Stop];
    private static readonly string[] _own = [Race, Race, Race, Late, Alone];

    /// <param name="script">Its name, which is also in the names of its notes.</param>
    public static string[] Of(string script) => script switch
    {
        "mirror-path" => _path,
        "mirror-attacked" => _attacked,
        "mirror-own" => _own,
        _ => throw new ArgumentException("No such cycles.", nameof(script)),
    };

    /// <summary>Whether the PC makes this end. Otherwise it only waits until it has come.</summary>
    public static bool IsOfThePc(string cycle) =>
        cycle is Stop or Pause or Lock or Sleep or NewCode or OtherMonitor or Removed;

    /// <summary>One number for a cycle and its state, for a note.</summary>
    public static long Code(int cycle, PathState state) => (cycle * 10L) + (long)state;

    public static (int Cycle, PathState State) Read(long code) => ((int)(code / 10), (PathState)(code % 10));
}
