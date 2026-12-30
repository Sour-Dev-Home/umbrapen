using System.Net.Sockets;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// Somebody who asks for <c>/mirror</c> again and again with the right request, and right after it for a path that nobody
/// has. The two answers must be the same bytes, but for the date.
/// </summary>
internal static class PathTries
{
    private const int BetweenMs = 25;
    private const int BetweenTalksMs = 600;
    private const ushort Stroke = 7;

    private static readonly TimeSpan OneTry = TimeSpan.FromSeconds(2);

    /// <summary>Asks until told to stop.</summary>
    public static async Task<Note> AskAsync(string what, CancellationToken over)
    {
        var port = TestNetwork.PortOf(what);
        var tries = new List<(long AtUs, long TookUs, PathAnswer Came)>();
        while (!over.IsCancellationRequested)
        {
            var atUs = Note.NowUs;
            var (came, answer) = await OnceAsync("/mirror", port);
            var tookUs = Note.NowUs - atUs;
            if (came == PathAnswer.Other)
            {
                var (madeUpCame, madeUp) = await OnceAsync(Http.Missing, port);
                if (madeUpCame != PathAnswer.Other)
                    came = PathAnswer.Unknown; // The port closed between the two.
                else if (Http.WithoutDate(answer) == Http.WithoutDate(madeUp))
                    came = PathAnswer.LikeAMadeUpPath;
            }

            tries.Add((atUs, tookUs, came));
            await Task.Delay(BetweenMs, CancellationToken.None);
        }

        return new Note
        {
            What = what,
            DueUs = [.. tries.Select(one => one.AtUs)],
            DelayUs = [.. tries.Select(one => one.TookUs)],
            EachSecond = [.. tries.Select(one => (long)one.Came)],
        };
    }

    /// <summary>A stranger, who has no key at all.</summary>
    public static async Task<Note> StrangerAsync(string what, int seconds)
    {
        using var over = Over(what, seconds);
        return await AskAsync(what, over.Token);
    }

    /// <summary>
    /// When the time is up, or the script has put a file into this container that says so: how long the iPad's cycles take
    /// isn't known before.
    /// </summary>
    /// <param name="what">Such as <c>tries.mirror-path.stranger</c>.</param>
    /// <param name="seconds">The longest.</param>
    private static CancellationTokenSource Over(string what, int seconds)
    {
        var over = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var file = "/tmp/over." + what.Split('.')[1];
        _ = Task.Run(async () =>
        {
            while (!File.Exists(file))
                await Task.Delay(100);
            over.Cancel();
        });
        return over;
    }

    /// <summary>
    /// Another iPad that is paired as well. Beside its requests it opens a pen session every 0.6 s and says all that the
    /// protocol has. While the first iPad is connected the PC says "busy".
    /// </summary>
    public static async Task<Note[]> OtherIPadAsync(string what, int seconds)
    {
        using var over = Over(what, seconds);
        var asking = AskAsync(what, over.Token);
        var (talks, busy, offers) = (new List<long>(), 0, 0);
        while (!over.IsCancellationRequested)
        {
            var atUs = Note.NowUs;
            if (await TalkAsync(TestNetwork.PortOf(what)) is { } heard)
            {
                talks.Add(atUs);
                busy += heard.Any(message => message is Message.Bye { Reason: (byte)ByeReason.Busy }) ? 1 : 0;
                offers += heard.Count(message => message is Message.MirrorOffer);
            }

            await Task.Delay(BetweenTalksMs, CancellationToken.None);
        }

        return
        [
            await asking,
            new Note
            {
                What = "talks." + what,
                Numbers = { ["talks"] = talks.Count, ["busy"] = busy, ["offers"] = offers },
                DueUs = [.. talks],
            },
        ];
    }

    /// <summary>An iPad that was connected once and then removed. It goes on trying its old key.</summary>
    public static async Task<Note[]> RemovedIPadAsync(string what, int seconds)
    {
        using var over = Over(what, seconds);
        var port = TestNetwork.PortOf(what);
        using var iPad = new MirrorIPad(port, PcWorld.Gone);
        var wasIn = await iPad.ConnectAsync(TimeSpan.FromSeconds(15));
        while (iPad.IsConnected && !over.IsCancellationRequested)
            await Task.Delay(BetweenMs, CancellationToken.None);
        var wasRemoved = wasIn && !iPad.IsConnected;

        var asking = AskAsync(what, over.Token);
        var (tries, answers) = (0, 0);
        while (!over.IsCancellationRequested)
        {
            tries++;
            answers += await IsAnsweredAsync(port) ? 1 : 0;
        }

        return
        [
            await asking,
            new Note
            {
                What = "old-key." + what,
                Numbers = { ["wasRemoved"] = wasRemoved ? 1 : 0, ["tries"] = tries, ["answers"] = answers },
            },
        ];
    }

    private static async Task<(PathAnswer Came, string Answer)> OnceAsync(string path, int port)
    {
        using var patience = new CancellationTokenSource(OneTry);
        try
        {
            using var socket = await Http.ConnectAsync(TestNetwork.Pc, port, patience.Token);
            var answer = await Http.ExchangeAsync(socket, Http.Open(path, port), patience.Token);
            return answer.Length == 0 ? (PathAnswer.Unknown, "")
                : answer.StartsWith("HTTP/1.1 101 ", StringComparison.Ordinal) ? (PathAnswer.WebSocket, answer)
                : (PathAnswer.Other, answer);
        }
        catch (SocketException refused)
        {
            return (refused.SocketErrorCode == SocketError.ConnectionRefused ? PathAnswer.Refused : PathAnswer.Unknown, "");
        }
        catch (OperationCanceledException)
        {
            return (PathAnswer.Unknown, "");
        }
    }

    /// <summary>What the PC said to all of it, or null when there was no session.</summary>
    private static async Task<List<Message>?> TalkAsync(int port)
    {
        using var patience = new CancellationTokenSource(OneTry);
        var heard = new List<Message>();
        try
        {
            var (id, key) = PcWorld.KeyOf(PcWorld.Second);
            using var session = await PenSession.ConnectAsync(id, key, patience.Token, port);
            await session.ShakeAsync(patience.Token);
            try
            {
                foreach (var say in Everything())
                    await session.SendAsync(say, patience.Token);
                await session.SendAsync(seq => new Message.Bye(seq, 1), patience.Token);
                while (await session.ReceiveAsync(patience.Token) is { } message)
                    heard.Add(message);
            }
            catch (Exception over) when (IPadRole.IsOver(over))
            {
                // The PC closes a session that is over, and one that comes while another iPad is connected.
            }

            return heard;
        }
        catch (Exception refused) when (IPadRole.IsOver(refused))
        {
            return null;
        }
    }

    /// <summary>Every message that an iPad can send, and the PC's own offer as well.</summary>
    private static IEnumerable<Func<uint, Message>> Everything()
    {
        var nowUs = (ulong)Note.NowUs;
        var sample = new PenSample(
            nowUs, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, PenPhase.Down, default, 0);
        yield return seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0xFFFF, 1280, 720);
        yield return seq => new Message.Ping(seq, nowUs);
        yield return seq => new Message.Pong(seq, nowUs, nowUs, nowUs);
        yield return seq => new Message.PenFrame(seq, Stroke, nowUs, new[] { sample }, ReadOnlyMemory<PenSample>.Empty);
        yield return seq => new Message.EstimateUpdate(seq, 1, 0.5f, 1, 1);
        yield return seq => new Message.ButtonEvent(seq, nowUs, ButtonKind.DoubleTap, ButtonPhase.Began);
        yield return seq => new Message.ToolEvent(seq, nowUs, ToolId.Undo, ButtonPhase.Began);
        yield return seq => new Message.WantedView(seq, nowUs, 0, 0, 0.5f);
        yield return seq => new Message.ScreenFrames(seq, nowUs, 8_333);
        yield return seq => new Message.DeviceName(seq, "iPad");
        yield return seq => new Message.MirrorSignal(seq, nowUs, MirrorSignalKind.Touch);
        yield return seq => new Message.MirrorSignal(seq, nowUs, MirrorSignalKind.Stop);
        yield return seq => new Message.MirrorOffer(seq, 1, new byte[32], new byte[32]);
        yield return seq => new Message.PictureShown(seq, 0);
    }

    /// <summary>Whether the PC answers a handshake with the removed iPad's key, within half a second.</summary>
    private static async Task<bool> IsAnsweredAsync(int port)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        try
        {
            var (id, key) = PcWorld.KeyOf(PcWorld.Gone);
            using var session = await PenSession.ConnectAsync(id, key, patience.Token, port);
            await session.ShakeAsync(patience.Token);
            return true;
        }
        catch (Exception refused) when (IPadRole.IsOver(refused))
        {
            await Task.Delay(BetweenMs, CancellationToken.None);
            return false;
        }
    }
}
