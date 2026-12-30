using Umbrapen.Core.Protocol;

namespace Umbrapen.Attack;

/// <summary>
/// An iPad that loses only its pictures in a flood from several addresses, and draws on. Whenever it gets them back in the
/// flood it loses them again, until it is kept out for so long that the PC gives up. It takes each offer once, as the app
/// and the page do.
/// </summary>
internal static class LongLoss
{
    private const int SeesForMs = 800;

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LosesAfter = TimeSpan.FromSeconds(10); // The flood has every place by then.
    private static readonly TimeSpan TriesFor = TimeSpan.FromSeconds(28); // Later, 75 s no longer fit into the flood.
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(150);

    /// <summary>
    /// <see cref="Note.DueUs"/> of the note "back" is when it lost its pictures each time, and <see cref="Note.DelayUs"/>
    /// how long until the next one, or -1.
    /// </summary>
    public static async Task<Note[]> RunAsync(string kind, int seconds)
    {
        using var iPad = new MirrorIPad(TestNetwork.PortOf(kind), PcWorld.Again);
        var streams = new MirrorRole.Streams();
        if (!await iPad.ConnectAsync(ConnectWithin) || await iPad.SeeAgainAsync(ConnectWithin) is not { } stream)
            return [];
        streams.Add(0, 0, stream);
        var startUs = Note.NowUs;
        var due = new long[seconds * 1_000_000L / MirrorRole.FrameUs];
        var sentAfter = new long[due.Length];
        var drawing = Task.Factory.StartNew(
            () => MirrorRole.Draw(iPad.Pen, due, sentAfter), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await Task.Delay(LosesAfter);

        var (lostAt, backAfter) = (new List<long>(), new List<long>());
        do
        {
            // Nothing in between: a frame sent before this moment has to reach the pen.
            var lostUs = Note.NowUs;
            stream.Drop();
            lostAt.Add(lostUs);
            await stream.Done;
            if (await iPad.SeeAgainAsync(Longest - TimeSpan.FromMicroseconds(Note.NowUs - startUs)) is not { } next)
            {
                backAfter.Add(-1);
                break;
            }

            backAfter.Add(Note.NowUs - lostAt[^1]);
            streams.Add(0, lostAt.Count, stream = next);
            await Task.Delay(SeesForMs);
        }
        while (Note.NowUs - startUs < (long)(LosesAfter + TriesFor).TotalMicroseconds);

        var stayed = await drawing && iPad.IsConnected;
        await iPad.SignalAsync(MirrorSignalKind.Stop);
        await iPad.LeaveAsync();
        return
        [
            new Note { What = "draw." + kind, Numbers = { ["stayed"] = stayed ? 1 : 0 }, DueUs = due, DelayUs = sentAfter },
            new Note { What = "back." + kind, DueUs = [.. lostAt], DelayUs = [.. backAfter] },
            .. iPad.OfferNotes(kind),
            .. await streams.NotesAsync(kind),
        ];
    }
}
