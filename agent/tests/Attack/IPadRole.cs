using System.Net.Sockets;
using System.Net.WebSockets;
using Umbrapen.Core.Protocol;
using Umbrapen.Fuzz;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>What the made-up iPad does while others attack the PC.</summary>
internal static class IPadRole
{
    private const long SecondUs = 1_000_000;
    private const int FrameUs = 1_000_000 / 60; // An iPad's screen, once for each picture.
    private const int SamplesPerFrame = 4; // The Pencil's 240 a second.
    private const int PlacesPerAddress = 12; // ListenerLimits.MaxConnectionsPerAddress

    // One try to get in. After it a real client would start again rather than wait on.
    private static readonly TimeSpan TryFor = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BetweenJoins = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(15);

    /// <summary>The pen's WebSocket, tried once.</summary>
    public static async Task<Note> PenAsync(string what)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var isOpen = await Http.OpensPenAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token);
        return new Note { What = what, Numbers = { ["ok"] = isOpen ? 1 : 0 } };
    }

    /// <summary>
    /// Asks for the page's own address and for a path that nobody has. A development build serves the page. A release
    /// answers both with the same empty 404, but for the date.
    /// </summary>
    public static async Task<Note> BuildAsync(string what)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var page = await Http.AskAsync("/", patience.Token);
        var missing = await Http.AskAsync(Http.Missing, patience.Token);
        var isEmpty = page.StartsWith("HTTP/1.1 404 ", StringComparison.Ordinal)
            && page.Contains("\r\nContent-Length: 0\r\n", StringComparison.Ordinal)
            && page.EndsWith("\r\n\r\n", StringComparison.Ordinal);
        return new Note
        {
            What = what,
            Numbers =
            {
                ["page"] = page.Contains(Http.PageText, StringComparison.Ordinal) ? 1 : 0,
                ["empty404"] = isEmpty && WithoutDate(page) == WithoutDate(missing) ? 1 : 0,
            },
        };

        static string WithoutDate(string answer) => string.Join(
            '\n', answer.Split('\n').Where(line => !line.StartsWith("Date: ", StringComparison.Ordinal)));
    }

    /// <summary>Pairs with the code's secret, and the user on the PC allows it.</summary>
    public static async Task<Note> PairAsync(string what, byte[] keyId, byte[] secret)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var session = await PenSession.ConnectAsync(keyId, secret, patience.Token);
        await session.ShakeAsync(patience.Token);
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
    /// A new iPad, again and again: the WebSocket, the handshake, and until the PC takes its pen. The time counts from the
    /// first try until it is in.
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

    /// <summary>
    /// The same until the time is over, however long one of them takes, with 0.5 s between two tries. That is the first of
    /// the app's own waits; they grow to 30 s (RetryPlan.swift). <see cref="Note.DueUs"/> is when each new iPad began to
    /// try, and <see cref="Note.DelayUs"/> how long until it was in, or -1 for the last one that never was.
    /// </summary>
    public static async Task<Note> BackAsync(string what, int seconds)
    {
        var untilUs = Note.NowUs + (seconds * 1_000_000L);
        var (began, took, tries) = (new List<long>(), new List<long>(), 0);
        while (Note.NowUs < untilUs)
        {
            var startUs = Note.NowUs;
            var isIn = false;
            while (!isIn && Note.NowUs < untilUs)
            {
                tries++;
                isIn = await TryJoinAsync();
                if (!isIn)
                    await Task.Delay(BetweenJoins);
            }

            began.Add(startUs);
            took.Add(isIn ? Note.NowUs - startUs : -1);
            await Task.Delay(BetweenJoins);
        }

        return new Note { What = what, Numbers = { ["tries"] = tries }, DueUs = [.. began], DelayUs = [.. took] };
    }

    /// <summary>
    /// Opens the pen's WebSocket every 50 ms. <see cref="Note.DueUs"/> is when each try was over, and
    /// <see cref="Note.DelayUs"/> what came of it: 1 it opened, 0 the port is closed, 2 anything else.
    /// </summary>
    public static async Task<Note> WatchAsync(string what, int seconds)
    {
        var port = what == "watch.timed" ? TestNetwork.TimedPort : TestNetwork.Port;
        var untilUs = Note.NowUs + (seconds * 1_000_000L);
        var (at, seen) = (new List<long>(), new List<long>());
        while (Note.NowUs < untilUs)
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            long came;
            try
            {
                using (await Http.ConnectAsync(TestNetwork.Pc, port, patience.Token))
                {
                    // Somebody is behind that number. Whether it is the listener shows the next one.
                }

                came = await Http.OpensPenAsync(TestNetwork.Pc, port, patience.Token) ? 1 : 2;
            }
            catch (Exception refused) when (refused is SocketException or OperationCanceledException)
            {
                came = refused is SocketException { SocketErrorCode: SocketError.ConnectionRefused } ? 0 : 2;
            }

            at.Add(Note.NowUs);
            seen.Add(came);
            await Task.Delay(50);
        }

        return new Note { What = what, DueUs = [.. at], DelayUs = [.. seen] };
    }

    /// <summary>
    /// While a look at the network takes too long: a new iPad at each whole second of the shared clock, so that none
    /// meets one of <see cref="SlowEarlyAsync"/>. In both notes <see cref="Note.DueUs"/> is when it began to try, and
    /// <see cref="Note.DelayUs"/> how long until it was in, or -1.
    /// </summary>
    public static async Task<Note> SlowNewAsync(string what, int seconds)
    {
        var tries = new List<(long, long)>();
        var untilUs = Note.NowUs + (seconds * SecondUs);
        while (Note.NowUs < untilUs)
        {
            await WaitForAsync(partUs: 0);
            var startUs = Note.NowUs;
            using var session = await SoonAsync(cancel => PenSession.OpenAsync(cancel, TestNetwork.SlowPort));
            tries.Add((startUs, session is null ? -1 : Note.NowUs - startUs));
            await LeaveAsync(session);
        }

        return Tries(what, tries);
    }

    /// <summary>
    /// Beside it, from another address: connections that say nothing for more than 3 s and only then begin a session. One
    /// from before the long look isn't refused at the accept, so only the session's own check can stop it. Four wait at a
    /// time, as many WebSockets as an address may have. Each speaks and leaves before the next one connects.
    /// </summary>
    public static async Task<Note> SlowEarlyAsync(string what, int seconds)
    {
        const long EarlyForUs = 3_200_000;
        var tries = new List<(long, long)>();
        var waiting = new Queue<(PenSession Session, long SinceUs)>();
        var untilUs = Note.NowUs + (seconds * SecondUs);
        while (Note.NowUs < untilUs)
        {
            await WaitForAsync(partUs: 400_000);
            if (waiting.TryPeek(out var oldest) && Note.NowUs - oldest.SinceUs >= EarlyForUs)
            {
                using var session = waiting.Dequeue().Session;
                var startUs = Note.NowUs;
                var isIn = await SoonAsync(async cancel =>
                {
                    await session.BeginAsync(cancel);
                    return session;
                }) is not null;
                tries.Add((startUs, isIn ? Note.NowUs - startUs : -1));
                await LeaveAsync(isIn ? session : null);
                if (!isIn)
                    continue; // The next of those that wait, before the PC closes them for their silence.
            }

            await WaitForAsync(partUs: 600_000);
            var one = await SoonAsync(cancel => PenSession.ConnectAsync(
                PcWorld.PairedId, PcWorld.PairedKey, cancel, TestNetwork.SlowPort));
            if (one is not null)
                waiting.Enqueue((one, Note.NowUs));
        }

        foreach (var (session, _) in waiting)
            session.Dispose();
        return Tries(what, tries);
    }

    /// <summary>Until the shared clock is next at this part of a second.</summary>
    private static Task WaitForAsync(long partUs) =>
        Task.Delay(TimeSpan.FromMicroseconds((partUs - (Note.NowUs % SecondUs) + SecondUs) % SecondUs));

    private static Note Tries(string what, List<(long AtUs, long TookUs)> tries) => new()
    {
        What = what,
        DueUs = [.. tries.Select(one => one.AtUs)],
        DelayUs = [.. tries.Select(one => one.TookUs)],
    };

    /// <summary>What it opened, or null when that failed or took longer than 0.45 s.</summary>
    private static async Task<PenSession?> SoonAsync(Func<CancellationToken, Task<PenSession>> open)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromMilliseconds(450));
        try
        {
            return await open(patience.Token);
        }
        catch (Exception refused) when (IsOver(refused))
        {
            return null;
        }
    }

    private static async Task LeaveAsync(PenSession? session)
    {
        try
        {
            if (session is not null)
                await session.LeaveAsync(CancellationToken.None);
        }
        catch (Exception gone) when (IsOver(gone))
        {
            // The PC was first.
        }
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

    /// <summary>Opens the pen's WebSocket every 50 ms, whatever comes back.</summary>
    public static async Task<Note> KnockAsync(string what, int seconds)
    {
        var untilUs = Note.NowUs + (seconds * 1_000_000L);
        var knocks = 0;
        while (Note.NowUs < untilUs)
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Http.OpensPenAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token);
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
