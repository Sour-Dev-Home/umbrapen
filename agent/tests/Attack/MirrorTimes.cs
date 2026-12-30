using System.Net.Sockets;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Attack;

/// <summary>The iPad's side of the two rows about time: a look at the network that takes too long, and nobody's touch.</summary>
internal static class MirrorTimes
{
    private const int RefusedInARow = 8;
    private const int LookEveryMs = 250;
    private const int OpenEveryMs = 1_500;
    private const int MostOlder = 6;

    private static readonly TimeSpan ConnectWithin = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan OneTry = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Pictures run while the PC's look takes too long. Once nobody new gets in for 2 s, the iPad loses its picture connection
    /// and asks for each new offer in two ways: on a new connection, and on one from before that has said nothing yet.
    /// <see cref="Note.EachSecond"/> of the tries is a <see cref="PathAnswer"/> times 10 and which of the two ways.
    /// </summary>
    public static async Task<Note[]> SlowAsync(string what, int seconds)
    {
        var port = TestNetwork.PortOf(what);
        var untilUs = Note.NowUs + (seconds * 1_000_000L);
        using var iPad = new MirrorIPad(port, PcWorld.First);
        var streams = new MirrorRole.Streams();
        if (!await iPad.ConnectAsync(ConnectWithin) || await iPad.SeeAgainAsync(ConnectWithin) is not { } first)
            return [];
        streams.Add(0, 0, first);
        var older = new Queue<Socket>();
        var tries = new List<(long AtUs, long TookUs, long Came)>();
        var droppedUs = 0L;
        try
        {
            await UntilNobodyGetsInAsync(port, older, untilUs);
            if (!first.Done.IsCompleted)
                droppedUs = Note.NowUs;
            first.Drop();
            PictureStream? back = null;
            Message.MirrorOffer? offer = null;
            while (back is null && Note.NowUs < untilUs)
            {
                // An offer waits for 10 s, and one that was refused can be tried again: nothing was said with its keys.
                offer = await iPad.OfferAsync(TimeSpan.FromMilliseconds(700)) ?? offer;
                if (offer is null)
                    continue;
                if (older.TryDequeue(out var one))
                    tries.Add(await AskOnAsync(one, port));
                var atUs = Note.NowUs;
                back = await PictureStream.TryTakeAsync(offer, port);
                tries.Add((atUs, Note.NowUs - atUs, Came(back is null ? PathAnswer.Other : PathAnswer.WebSocket, MirrorCycles.New)));
                if (back is null || await back.First)
                    continue;
                back.Dispose();
                (back, offer) = (null, null);
            }

            if (back is not null)
            {
                await Task.Delay(OneTry);
                streams.Add(0, 1, back);
            }
        }
        finally
        {
            foreach (var one in older)
                one.Dispose();
        }

        await iPad.LeaveAsync();
        return
        [
            new Note
            {
                What = "tries." + what,
                Numbers = { ["droppedAtUs"] = droppedUs, ["offers"] = iPad.Offered },
                DueUs = [.. tries.Select(one => one.AtUs)],
                DelayUs = [.. tries.Select(one => one.TookUs)],
                EachSecond = [.. tries.Select(one => one.Came)],
            },
            .. await streams.NotesAsync(what),
        ];
    }

    private static long Came(PathAnswer answer, long way) => ((long)answer * 10) + way;

    /// <summary>Until then it opens a connection every 1.5 s that says nothing, and keeps the newest of them.</summary>
    private static async Task UntilNobodyGetsInAsync(int port, Queue<Socket> older, long untilUs)
    {
        var (refused, openedUs) = (0, 0L);
        while (refused < RefusedInARow && Note.NowUs < untilUs)
        {
            using var patience = new CancellationTokenSource(OneTry);
            refused = await Http.OpensPenAsync(TestNetwork.Pc, port, patience.Token) ? 0 : refused + 1;
            if (refused == 0 && Note.NowUs - openedUs > OpenEveryMs * 1_000)
            {
                openedUs = Note.NowUs;
                older.Enqueue(await Http.ConnectAsync(TestNetwork.Pc, port, patience.Token));
                if (older.Count > MostOlder)
                    older.Dequeue().Dispose();
            }

            await Task.Delay(LookEveryMs);
        }

        // The oldest are closed by the PC soon, because they said nothing for 10 s.
        while (older.Count > MostOlder - 2)
            older.Dequeue().Dispose();
    }

    private static async Task<(long AtUs, long TookUs, long Came)> AskOnAsync(Socket socket, int port)
    {
        var atUs = Note.NowUs;
        var came = PathAnswer.Unknown;
        using (socket)
        using (var patience = new CancellationTokenSource(OneTry))
        {
            try
            {
                var answer = await Http.ExchangeAsync(socket, Http.Open("/mirror", port), patience.Token);
                came = answer.StartsWith("HTTP/1.1 101 ", StringComparison.Ordinal) ? PathAnswer.WebSocket
                    : answer.StartsWith("HTTP/1.1 404 ", StringComparison.Ordinal) ? PathAnswer.LikeAMadeUpPath
                    : answer.Length > 0 ? PathAnswer.Other : PathAnswer.Unknown;
            }
            catch (Exception gone) when (IPadRole.IsOver(gone))
            {
                // It said nothing for too long, so the PC had closed it.
            }
        }

        return (atUs, Note.NowUs - atUs, Came(came, MirrorCycles.Older));
    }

    /// <summary>
    /// The iPad that nobody touches, for a PC with a fast clock. The first pause it ends with a touch, to show that this
    /// works. The second one it lets go by. Once nothing more comes it touches again, and asks for <c>/mirror</c>.
    /// </summary>
    public static async Task<Note[]> LeftAloneAsync(string what, int seconds)
    {
        var port = TestNetwork.PortOf(what);
        var untilUs = Note.NowUs + (seconds * 1_000_000L);
        using var iPad = new MirrorIPad(port, PcWorld.First, followsThePcsClock: true);
        var touches = 0;
        var isTouching = false;
        // Right after a ping, because only then the iPad knows what time it is for the PC.
        iPad.OnPing = async sentUs =>
        {
            if (!Volatile.Read(ref isTouching))
                return;
            Interlocked.Increment(ref touches);
            await iPad.SignalAsync(MirrorSignalKind.Touch, sentUs);
        };
        if (!await iPad.ConnectAsync(ConnectWithin))
            return [];

        var (wokenByTouch, connections) = (0, 0);
        // Each round is one picture connection. A lost one comes back within the PC's minute, which here is 2 s.
        while (Note.NowUs < untilUs && await iPad.OfferAsync(TimeSpan.FromSeconds(connections == 0 ? 20 : 3)) is { } offer)
        {
            using var stream = await PictureStream.TryTakeAsync(offer, port);
            if (stream is null)
                continue;
            connections++;
            // Pictures that never pause or never end are what this is here to notice, so it doesn't wait for them for ever.
            var timeIsOver = Task.Delay(TimeSpan.FromMicroseconds(Math.Max(0, untilUs - Note.NowUs)));
            if (await Task.WhenAny(stream.Paused, stream.Done, timeIsOver) != stream.Paused)
                continue;
            if (wokenByTouch == 0)
            {
                var before = stream.Count;
                Volatile.Write(ref isTouching, true);
                for (var i = 0; i < 100 && stream.Count == before; i++)
                    await Task.Delay(20);
                Volatile.Write(ref isTouching, false);
                wokenByTouch = stream.Count > before ? 1 : 0;
            }

            await Task.WhenAny(stream.Done, timeIsOver);
        }

        var (touchesBefore, offeredBefore) = (touches, iPad.Offered);
        Volatile.Write(ref isTouching, true);
        var asking = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var tries = await PathTries.AskAsync("tries." + what, asking.Token);
        asking.Dispose();
        var isConnected = iPad.IsConnected;
        await iPad.LeaveAsync();
        return
        [
            tries,
            new Note
            {
                What = "ipad." + what,
                Numbers =
                {
                    ["connections"] = connections, ["wokenByTouch"] = wokenByTouch,
                    ["touchesAfter"] = touches - touchesBefore, ["offersAfter"] = iPad.Offered - offeredBefore,
                    ["isConnected"] = isConnected ? 1 : 0,
                },
            },
        ];
    }
}
