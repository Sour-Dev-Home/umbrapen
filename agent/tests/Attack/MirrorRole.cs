using Umbrapen.Core.Protocol;

namespace Umbrapen.Attack;

/// <summary>What the iPad does that gets made-up pictures: through every cycle, and while others attack.</summary>
internal static class MirrorRole
{
    internal const int FrameUs = 1_000_000 / 60;
    private const ushort Stroke = 1;
    private const int SeesForMs = 800;
    private const int AfterMs = 600;

    // An offer waits so long for the iPad that the others can ask for it.
    private static readonly TimeSpan LetsItWait = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan OfferWithin = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(20);

    // Longer than any end may take, and than the pictures run before one of the PC's.
    private static readonly TimeSpan OverWithin = TimeSpan.FromSeconds(5);

    // Past the minute after which the PC gives up, and with it the test.
    private static readonly TimeSpan BackWithin = TimeSpan.FromSeconds(65);

    /// <summary>
    /// The iPad's side of a script, while its own address asks for <c>/mirror</c> all the time too. In the notes about
    /// its pictures and connections <see cref="Note.EachSecond"/> is ten times the cycle, and one more for the second
    /// connection of a cycle.
    /// </summary>
    public static async Task<Note[]> CyclesAsync(string script)
    {
        using var over = new CancellationTokenSource();
        var asking = PathTries.AskAsync($"tries.{script}.own", over.Token);
        var streams = new Streams();
        var stops = new List<(long AtUs, long Number)>();
        var cycles = MirrorCycles.Of(script);
        var (went, cameBack) = (0, 0);
        for (; went < cycles.Length; went++)
        {
            var who = script == "mirror-attacked" ? PcWorld.Again : PcWorld.First;
            using var iPad = new MirrorIPad(TestNetwork.PortOf(script), who);
            if (!await iPad.ConnectAsync(ConnectWithin))
                break;
            using var drawing = new CancellationTokenSource();
            var stroke = iPad.DrawAsync((ushort)(MirrorCycles.FirstStroke + went), drawing.Token);
            await OneAsync(iPad, cycles[went], went, streams, stops);
            if (cycles[went] == MirrorCycles.Removed)
                cameBack += await iPad.ConnectAsync(TimeSpan.FromSeconds(1)) ? 1 : 0;
            await drawing.CancelAsync();
            await stroke;
            await iPad.LeaveAsync();
        }

        await over.CancelAsync();
        return
        [
            await asking,
            new Note { What = "ipad." + script, Numbers = { ["cycles"] = went, ["cameBack"] = cameBack } },
            new Note
            {
                What = "stops." + script,
                DueUs = [.. stops.Select(one => one.AtUs)],
                EachSecond = [.. stops.Select(one => one.Number)],
            },
            .. await streams.NotesAsync(script),
        ];
    }

    /// <param name="iPad">Connected.</param>
    /// <param name="cycle">What happens in it.</param>
    /// <param name="number">The cycle's.</param>
    /// <param name="streams">Gets its connections for the pictures.</param>
    /// <param name="stops">Gets when the iPad sent its end or lost its pen, and the number of the connection.</param>
    private static async Task OneAsync(
        MirrorIPad iPad, string cycle, int number, Streams streams, List<(long AtUs, long Number)> stops)
    {
        var port = TestNetwork.PortOf("mirror");
        if (await iPad.OfferAsync(OfferWithin) is not { } offer)
            return;
        if (cycle == MirrorCycles.NobodyTakes)
        {
            await Task.Delay(OfferWithin);
            return;
        }

        await Task.Delay(LetsItWait);
        using var first = await PictureStream.TryTakeAsync(offer, port);
        if (first is null)
            return;
        streams.Add(number, 0, first);
        await first.First;
        if (!MirrorCycles.IsOfThePc(cycle))
            await Task.Delay(SeesForMs);
        switch (cycle)
        {
            case MirrorCycles.StopOnIPad:
                stops.Add((Note.NowUs, number * 10));
                await iPad.SignalAsync(MirrorSignalKind.Stop);
                break;
            case MirrorCycles.Goodbye:
                stops.Add((Note.NowUs, number * 10));
                await iPad.LeaveAsync();
                break;
            case MirrorCycles.PicturesLost or MirrorCycles.PenLost:
                if (cycle == MirrorCycles.PicturesLost)
                {
                    first.Drop();
                }
                else
                {
                    // The PC has to notice, and to end the pictures by itself.
                    stops.Add((Note.NowUs, number * 10));
                    iPad.Pen.Drop();
                    await Task.WhenAny(first.Done, Task.Delay(OverWithin));
                    if (!await iPad.ConnectAsync(ConnectWithin))
                        return;
                }

                if (await iPad.OfferAsync(OfferWithin) is not { } next)
                    return;
                await Task.Delay(LetsItWait);
                using (var second = await PictureStream.TryTakeAsync(next, port))
                {
                    if (second is null)
                        return;
                    streams.Add(number, 1, second);
                    await second.First;
                    await Task.Delay(SeesForMs);
                    stops.Add((Note.NowUs, (number * 10) + 1));
                    await iPad.SignalAsync(MirrorSignalKind.Stop);
                    await Task.WhenAny(second.Done, Task.Delay(OverWithin));
                }

                break;
        }

        await Task.WhenAny(first.Done, Task.Delay(OverWithin));
        await Task.Delay(AfterMs);
    }

    /// <summary>
    /// Draws at an even pace while the pictures come. Then it loses their connection, and once they are back both of its
    /// connections. <see cref="Note.DueUs"/> of the note about that is when, and <see cref="Note.DelayUs"/> how long until
    /// the next picture, or -1.
    /// </summary>
    public static async Task<Note[]> ShowAsync(string kind, int seconds)
    {
        using var iPad = new MirrorIPad(TestNetwork.PortOf(kind), PcWorld.Again);
        var streams = new Streams();
        if (!await iPad.ConnectAsync(ConnectWithin) || await iPad.SeeAgainAsync(ConnectWithin) is not { } stream)
            return [];
        streams.Add(0, 0, stream);
        var due = new long[seconds * 1_000_000L / FrameUs];
        // On a thread of its own: this container has one processor, and .NET's pool so few threads at first that a sleep on
        // one of them held up the pictures for almost a second.
        var isThere = await Task.Factory.StartNew(
            () => Draw(iPad.Pen, due), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        // Also when it was lost and nobody drew: the frames were dropped then.
        isThere = isThere && iPad.IsConnected && !stream.Done.IsCompleted;
        var (lostAt, backAfter) = (new List<long>(), new List<long>());
        foreach (var isPenToo in new[] { false, true })
        {
            lostAt.Add(Note.NowUs);
            stream.Drop();
            if (isPenToo)
                iPad.Pen.Drop();
            await stream.Done;
            if (await iPad.SeeAgainAsync(BackWithin) is not { } next)
            {
                backAfter.Add(-1);
                break;
            }

            streams.Add(0, lostAt.Count, stream = next);
            // Only once a picture has come, so it is in the list.
            backAfter.Add(Note.NowUs - lostAt[^1]);
            await Task.Delay(SeesForMs);
        }

        // When the pictures never came back, the PC has to end it without a word from the iPad.
        if (backAfter[^1] >= 0)
        {
            await iPad.SignalAsync(MirrorSignalKind.Stop);
            await Task.WhenAny(stream.Done, Task.Delay(OverWithin));
            await iPad.LeaveAsync();
        }
        else
        {
            iPad.Pen.Drop();
        }

        return
        [
            new Note
            {
                What = "draw." + kind,
                Numbers = { ["stayed"] = isThere ? 1 : 0, ["offers"] = iPad.Offered },
                DueUs = due,
            },
            new Note { What = "back." + kind, DueUs = [.. lostAt], DelayUs = [.. backAfter] },
            .. iPad.OfferNotes(kind),
            .. await streams.NotesAsync(kind),
        ];
    }

    /// <summary>Frames at an even pace, and whether each of them could be sent.</summary>
    /// <param name="pen">The session.</param>
    /// <param name="due">Gets the time at which each frame was due.</param>
    /// <param name="sentAfter">Gets how long after that it began to send each, or -1 when it didn't.</param>
    internal static bool Draw(PenSession pen, long[] due, long[]? sentAfter = null)
    {
        var startUs = Note.NowUs + FrameUs;
        var isThere = true;
        sentAfter?.AsSpan().Fill(-1);
        for (var i = 0; i < due.Length; i++)
        {
            due[i] = startUs + (i * (long)FrameUs);
            var waitUs = due[i] - Note.NowUs;
            if (waitUs > 0)
                Thread.Sleep((int)Math.Ceiling(waitUs / 1000.0));
            if (isThere && sentAfter is not null)
                sentAfter[i] = Note.NowUs - due[i];
            isThere = isThere && IPadRole.TrySendAsync(pen, (ulong)due[i], Stroke).GetAwaiter().GetResult();
        }

        return isThere;
    }

    /// <summary>The picture connections that an iPad had, for its notes.</summary>
    internal sealed class Streams
    {
        private readonly List<(int Number, PictureStream Stream)> _all = [];

        /// <param name="cycle">Of its script.</param>
        /// <param name="which">0 for the cycle's first connection.</param>
        /// <param name="stream">The connection.</param>
        public void Add(int cycle, int which, PictureStream stream) => _all.Add(((cycle * 10) + which, stream));

        /// <summary>
        /// When each picture was made and how long it took to come, and when each connection was over, or -1 for one that the
        /// PC left open.
        /// </summary>
        public async Task<Note[]> NotesAsync(string name)
        {
            var closes = new List<long>();
            foreach (var (_, stream) in _all)
            {
                var isOver = stream.Done.IsCompleted;
                stream.Drop();
                await stream.Done;
                closes.Add(isOver ? stream.ClosedUs : -1);
            }

            var pictures = _all.SelectMany(one => one.Stream.Pictures.Select(picture => (one.Number, picture))).ToList();
            return
            [
                new Note
                {
                    What = "pictures." + name,
                    DueUs = [.. pictures.Select(one => one.picture.MadeUs)],
                    DelayUs = [.. pictures.Select(one => one.picture.CameUs - one.picture.MadeUs)],
                    EachSecond = [.. pictures.Select(one => (long)one.Number)],
                },
                new Note
                {
                    What = "closes." + name,
                    DueUs = [.. closes],
                    EachSecond = [.. _all.Select(one => (long)one.Number)],
                },
            ];
        }
    }
}
