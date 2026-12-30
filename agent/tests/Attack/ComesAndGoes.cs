using Umbrapen.Core.Protocol;

namespace Umbrapen.Attack;

/// <summary>
/// A paired iPad with an altered app: after one yes on the PC it shows a picture, drops the pictures' connection, takes the
/// next offer, and so on, as fast as the PC makes offers. It draws all the time.
/// </summary>
internal static class ComesAndGoes
{
    private const int StaysForMs = 50; // For its answer to the picture, which starts the PC's minute anew.

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(20);

    /// <summary>
    /// <see cref="Note.DueUs"/> of the note about the returns is when each of them began, and <see cref="Note.DelayUs"/> how
    /// long until its first picture.
    /// </summary>
    public static async Task<Note[]> RunAsync(string kind, int seconds)
    {
        using var iPad = new MirrorIPad(TestNetwork.PortOf(kind), PcWorld.Again);
        if (!await iPad.ConnectAsync(ConnectWithin))
            return [];
        var due = new long[seconds * 1_000_000L / MirrorRole.FrameUs];
        var drawing = Task.Factory.StartNew(
            () => MirrorRole.Draw(iPad.Pen, due), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var (began, took) = (new List<long>(), new List<long>());
        while (!drawing.IsCompleted)
        {
            var fromUs = Note.NowUs;
            using var stream = await iPad.SeeAgainAsync(TimeSpan.FromSeconds(3));
            if (stream is null)
                continue;
            began.Add(fromUs);
            took.Add(Note.NowUs - fromUs);
            await Task.Delay(StaysForMs);
            stream.Drop();
            await stream.Done;
        }

        var stayed = await drawing && iPad.IsConnected;
        await iPad.SignalAsync(MirrorSignalKind.Stop);
        await iPad.LeaveAsync();
        return
        [
            new Note { What = "draw." + kind, Numbers = { ["stayed"] = stayed ? 1 : 0, ["offers"] = iPad.Offered }, DueUs = due },
            new Note { What = "returns." + kind, DueUs = [.. began], DelayUs = [.. took] },
        ];
    }
}
