using System.Net.Sockets;
using System.Net.WebSockets;
using Umbrapen.Core.Protocol;
using Umbrapen.Fuzz;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>What the made-up iPad does while others attack the PC.</summary>
internal static class IPadRole
{
    private const int FrameUs = 1_000_000 / 60; // An iPad's screen, once for each picture.
    private const int SamplesPerFrame = 4; // The Pencil's 240 a second.
    private const int PlacesPerAddress = 12; // ListenerLimits.MaxConnectionsPerAddress

    // One try to get in. After it a real client would start again rather than wait on.
    private static readonly TimeSpan TryFor = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BetweenJoins = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(15);

    /// <summary>One page request, tried once.</summary>
    public static async Task<Note> PageAsync(string what)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var isServed = await Http.GetsPageAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token);
        return new Note { What = what, Numbers = { ["ok"] = isServed ? 1 : 0 } };
    }

    /// <summary>Pairs with the code's secret, and the user on the PC allows it.</summary>
    public static async Task<Note> PairAsync(string what, byte[] keyId, byte[] secret)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var session = await PenSession.ShakeAsync(keyId, secret, patience.Token);
        await session.SendAsync(seq => new Message.DeviceName(seq, "iPad"), patience.Token);
        while (true)
        {
            switch (await session.ReceiveAsync(patience.Token))
            {
                case Message.PairingKey key:
                    await session.SendAsync(seq => new Message.PairingKeyAck(seq, key.KeyId), patience.Token);
                    break;
                case Message.Bye bye:
                    return new Note { What = what, Numbers = { ["ok"] = bye.Reason == (byte)ByeReason.Finished ? 1 : 0 } };
            }
        }
    }

    /// <summary>Draws at an even pace. A frame counts from the moment it was due, however late it could be sent.</summary>
    public static async Task<Note> DrawAsync(string what, int seconds)
    {
        using var patience = new CancellationTokenSource(GiveUpAfter);
        using var session = await PenSession.OpenAsync(patience.Token);
        using var drawing = new CancellationTokenSource();
        var listening = ListenAsync(session, drawing.Token);
        var due = new long[seconds * 1_000_000L / FrameUs];
        var startUs = Note.NowUs + FrameUs;
        var isThere = true;
        for (var i = 0; i < due.Length; i++)
        {
            due[i] = startUs + (i * (long)FrameUs);
            var waitUs = due[i] - Note.NowUs;
            if (waitUs > 0)
                Thread.Sleep((int)Math.Ceiling(waitUs / 1000.0)); // Whole milliseconds, and never too early.
            isThere = isThere && await TrySendAsync(session, (ulong)due[i], (ushort)1);
        }

        isThere = isThere && !listening.IsCompleted;
        if (isThere)
            await session.LeaveAsync(patience.Token.IsCancellationRequested ? CancellationToken.None : patience.Token);
        await drawing.CancelAsync();
        await listening;
        return new Note { What = what, Numbers = { ["stayed"] = isThere ? 1 : 0 }, DueUs = due };
    }

    /// <summary>
    /// A new iPad, again and again: the page, the WebSocket, the handshake, and until the PC takes its pen. The time counts
    /// from the first try until it is in.
    /// </summary>
    public static async Task<Note> JoinAsync(string what, int seconds)
    {
        var fromUs = Note.NowUs;
        var untilUs = fromUs + (seconds * 1_000_000L);
        var (joins, tries, slowestMs, failed) = (0, 0, 0.0, 0);
        while (Note.NowUs < untilUs && failed == 0)
        {
            var startUs = Note.NowUs;
            var isIn = false;
            while (!isIn && Note.NowUs - startUs < GiveUpAfter.TotalMicroseconds)
            {
                tries++;
                isIn = await TryJoinAsync();
            }

            slowestMs = Math.Max(slowestMs, (Note.NowUs - startUs) / 1000.0);
            joins++;
            failed += isIn ? 0 : 1;
            await Task.Delay(BetweenJoins);
        }

        return new Note
        {
            What = what,
            Numbers =
            {
                ["joins"] = joins, ["tries"] = tries, ["slowestMs"] = slowestMs, ["failed"] = failed,
                ["fromUs"] = fromUs, ["toUs"] = Note.NowUs,
            },
        };
    }

    /// <summary>Takes every place that one address may have, holds them, and counts those that stay.</summary>
    public static async Task<Note> PlacesAsync(string what, int seconds)
    {
        using var patience = new CancellationTokenSource(GiveUpAfter);
        var sockets = new List<Socket>();
        var (held, fromUs, toUs) = (0, 0L, 0L);
        try
        {
            for (var i = 0; i < PlacesPerAddress; i++)
                sockets.Add(await Http.ConnectAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token));
            fromUs = Note.NowUs;
            await Task.Delay(TimeSpan.FromSeconds(seconds), patience.Token);
            toUs = Note.NowUs;
            held = sockets.Count(socket => !socket.Poll(0, SelectMode.SelectRead)); // Readable: closed by the PC.
        }
        catch (SocketException)
        {
            // Then fewer are held than there should be.
        }
        finally
        {
            sockets.ForEach(socket => socket.Dispose());
        }

        return new Note { What = what, Numbers = { ["held"] = held, ["fromUs"] = fromUs, ["toUs"] = toUs } };
    }

    /// <summary>Asks for the page every 50 ms, whatever comes back.</summary>
    public static async Task<Note> KnockAsync(string what, int seconds)
    {
        var untilUs = Note.NowUs + (seconds * 1_000_000L);
        var knocks = 0;
        while (Note.NowUs < untilUs)
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Http.GetsPageAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token);
            knocks++;
            await Task.Delay(50);
        }

        return new Note { What = what, Numbers = { ["knocks"] = knocks } };
    }

    private static async Task<bool> TryJoinAsync()
    {
        using var patience = new CancellationTokenSource(TryFor);
        try
        {
            if (!await Http.GetsPageAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token))
                return false;
            using var session = await PenSession.OpenAsync(patience.Token);
            await session.LeaveAsync(patience.Token);
            return true;
        }
        catch (Exception refused) when (IsOver(refused))
        {
            return false;
        }
    }

    private static async Task<bool> TrySendAsync(PenSession session, ulong dueUs, ushort stroke)
    {
        var sample = new PenSample(
            dueUs, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, PenPhase.Move, default, 0);
        var samples = Enumerable.Repeat(sample, SamplesPerFrame).ToArray();
        try
        {
            await session.SendAsync(
                seq => new Message.PenFrame(seq, stroke, dueUs, samples, ReadOnlyMemory<PenSample>.Empty),
                CancellationToken.None);
            return true;
        }
        catch (Exception gone) when (IsOver(gone))
        {
            return false;
        }
    }

    private static async Task ListenAsync(PenSession session, CancellationToken cancel)
    {
        try
        {
            while (true)
                await session.ReceiveAsync(cancel);
        }
        catch (Exception gone) when (IsOver(gone))
        {
            // Over, by us or by the PC: the caller sees which.
        }
    }

    private static bool IsOver(Exception failure) =>
        failure is WebSocketException or OperationCanceledException or IOException or SocketException
            or HttpRequestException or BrokenRuleException or InvalidOperationException or ObjectDisposedException;
}
