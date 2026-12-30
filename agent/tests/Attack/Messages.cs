using System.Net.Sockets;
using System.Security.Cryptography;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// A stranger without a key who has every WebSocket that one address may have on <c>/pen</c>, and sends messages in them. In
/// half of them as fast as they go: the PC cuts each at its limit for frames, and he opens it again at once. In the others
/// just below that limit, so that they stay open until the PC closes them after 10 s without a proof.
/// </summary>
internal sealed class Messages
{
    private const int Sockets = 4; // ListenerLimits.MaxWebSocketsPerAddress
    private const int LongestSeconds = 120;
    private const int InABatch = 90;
    private const int PausedForMs = 200; // Below ListenerLimits.FramesPerSecond, which is 500.
    private const int AgainAfterMs = 10;
    private const long SecondUs = 1_000_000;

    private readonly long[] _eachSecond = new long[LongestSeconds + 1];
    private readonly byte[] _batch = Batch();
    private readonly long _fromUs = Note.NowUs;
    private long _sent;
    private long _opened;
    private long _refused;

    /// <summary><see cref="Note.EachSecond"/> of the note is how many messages were sent in it.</summary>
    public static async Task<Note> RunAsync(string kind, int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, LongestSeconds);
        TestNetwork.Check(TestNetwork.Stranger, TestNetwork.Pc);
        var messages = new Messages();
        using var over = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var longestUs = await Task.WhenAll(Enumerable.Range(0, Sockets)
            .Select(which => Task.Run(() => messages.SendAsync(TestNetwork.PortOf(kind), isPaced: which % 2 == 1, over.Token))));
        return new Note
        {
            What = "flood." + kind,
            Numbers =
            {
                ["fromUs"] = messages._fromUs, ["toUs"] = messages._fromUs + (seconds * SecondUs),
                ["perSecond"] = messages._sent / (double)seconds, ["sockets"] = messages._opened, ["refused"] = messages._refused,
                ["longestMs"] = longestUs.Max() / 1000.0,
            },
            EachSecond = messages._eachSecond[..seconds],
        };
    }

    /// <returns>For how long one of its connections stayed open at most.</returns>
    private async Task<long> SendAsync(int port, bool isPaced, CancellationToken over)
    {
        var answer = new byte[4096];
        var longestUs = 0L;
        while (!over.IsCancellationRequested)
        {
            try
            {
                using var socket = await Http.ConnectAsync(TestNetwork.Pc, port, over);
                await socket.SendAsync(Http.OpenPen(port), over);
                var count = await socket.ReceiveAsync(answer, over);
                if (!Http.IsOpenPen(answer.AsSpan(0, count)))
                {
                    Interlocked.Increment(ref _refused);
                    await Task.Delay(AgainAfterMs, over);
                    continue;
                }

                Interlocked.Increment(ref _opened);
                var openedUs = Note.NowUs;
                while (true)
                {
                    if (isPaced)
                        await Task.Delay(PausedForMs, over);
                    await SendAllAsync(socket, over);
                    Interlocked.Add(ref _sent, InABatch);
                    var second = (Note.NowUs - _fromUs) / SecondUs;
                    Interlocked.Add(ref _eachSecond[Math.Min(second, LongestSeconds)], InABatch);
                    // Sent without an error, so it was still open. The first one after the PC's close can go out too.
                    longestUs = Math.Max(longestUs, Note.NowUs - openedUs);
                }
            }
            catch (Exception gone) when (gone is SocketException or OperationCanceledException)
            {
                // The PC closed it, or it is over.
            }
        }

        return longestUs;
    }

    private async Task SendAllAsync(Socket socket, CancellationToken over)
    {
        for (var sent = 0; sent < _batch.Length;)
            sent += await socket.SendAsync(_batch.AsMemory(sent), over);
    }

    /// <summary>
    /// In turn: the start of a handshake with a key that the PC doesn't know, which costs it the most; a sealed packet of
    /// a pen frame's size; and a single byte, of which the most fit into a second.
    /// </summary>
    private static byte[] Batch()
    {
        using var unknown = new TestClient(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32));
        var frame = RandomNumberGenerator.GetBytes(186); // With 4 samples (spec-v0 §3 and §5).
        frame[0] = (byte)Session.Envelope.PacketKind.Sealed;
        byte[] three = [.. Senders.Framed(unknown.Init), .. Senders.Framed(frame), .. Senders.Framed([0])];
        return [.. Enumerable.Repeat(three, InABatch / 3).SelectMany(one => one)];
    }
}
