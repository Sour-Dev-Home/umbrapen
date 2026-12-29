using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Attack;

/// <summary>What the devices that may not connect send, one connection at a time or all at once.</summary>
internal static class Senders
{
    private const int Tries = 50;
    private const int CrowdSize = 200;
    private const int LookAgainMs = 50;
    private const int Mebibyte = 1 << 20;
    private const int PieceBytes = 1 << 14; // So that the first piece is on its way before Linux has room for all of it.

    private static readonly TimeSpan ResetWithin = TimeSpan.FromSeconds(5);

    /// <summary>A connection that says nothing, one page request, and 1 MiB at once.</summary>
    public static async Task<Note[]> SmallAsync(string who) =>
    [
        await SendAsync(who + ".quiet", []),
        await SendAsync(who + ".page", Http.Get("/")),
        await SendAsync(who + ".mebibyte", RandomNumberGenerator.GetBytes(Mebibyte)),
    ];

    /// <summary>The PC asks for its own page, from each of its addresses.</summary>
    public static async Task<Note[]> SelfAsync() =>
    [
        await SendAsync("self.page", Http.Get("/"), TestNetwork.Pc),
        await SendAsync("self.other", Http.Get("/"), TestNetwork.PcSecond),
    ];

    /// <summary>200 connections at once that all stay as long as they may.</summary>
    public static async Task<Note> CrowdAsync()
    {
        var fromUs = Note.NowUs;
        var all = Enumerable.Range(0, CrowdSize).Select(_ => StayAsync()).ToArray();
        var sum = Sum("outside.crowd", await Task.WhenAll(all));
        (sum.Numbers["fromUs"], sum.Numbers["toUs"]) = (fromUs, Note.NowUs);
        return sum;
    }

    /// <summary>
    /// 200 connections at once from the iPad's own network that say nothing and stay. Counts those that the PC keeps, and
    /// goes on holding them while a new iPad comes. Its end is the last time when every one of them was still there.
    /// </summary>
    public static async Task<Note> OccupyAsync(string what, int seconds)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var sockets = new Socket?[CrowdSize];
        try
        {
            await Task.WhenAll(Enumerable.Range(0, CrowdSize).Select(async i =>
            {
                try
                {
                    sockets[i] = await Http.ConnectAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token);
                }
                catch (SocketException reset) when (reset.SocketErrorCode == SocketError.ConnectionReset)
                {
                    // It was connected, and the PC refused it at once.
                }
            }));
            var fromUs = Note.NowUs;
            await Task.Delay(TimeSpan.FromSeconds(1), patience.Token);
            var held = Held();
            // The PC closes connections that say nothing. From then on a place is free, and a new iPad proves nothing.
            long toUs;
            do
            {
                toUs = Note.NowUs;
                await Task.Delay(LookAgainMs, CancellationToken.None);
            }
            while (!patience.IsCancellationRequested && Held() == held);
            return new Note { What = what, Numbers = { ["held"] = held, ["fromUs"] = fromUs, ["toUs"] = toUs } };
        }
        finally
        {
            Array.ForEach(sockets, socket => socket?.Dispose());
        }

        int Held() => sockets.Count(socket => socket is not null && !socket.Poll(0, SelectMode.SelectRead));
    }

    /// <summary>
    /// Behind the router that hides the sender: the pen's WebSocket, and in a second one packets of somebody without a
    /// key. Two handshakes with a wrong key, and 20 packets of random bytes that look sealed.
    /// </summary>
    public static async Task<Note> HiddenAsync(string what)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var isServed = await Http.OpensPenAsync(
            TestNetwork.RouterOutside, TestNetwork.RelayPort, patience.Token, TestNetwork.Port);
        using var socket = await Http.ConnectAsync(TestNetwork.RouterOutside, TestNetwork.RelayPort, patience.Token);
        await socket.SendAsync(Http.OpenPen(), patience.Token);
        var head = new byte[4096];
        var isOpen = Http.IsOpenPen(head.AsSpan(0, await socket.ReceiveAsync(head, patience.Token)));

        var sent = 0;
        for (var i = 0; i < 2; i++, sent++)
        {
            using var wrong = new TestClient(PcWorld.PairedId, RandomNumberGenerator.GetBytes(32));
            await socket.SendAsync(Framed(wrong.Init), patience.Token);
        }

        for (var i = 0; i < 20; i++, sent++)
        {
            var packet = RandomNumberGenerator.GetBytes(186); // A pen frame with 4 samples, sealed (spec-v0 §3 and §5).
            packet[0] = (byte)Session.Envelope.PacketKind.Sealed;
            await socket.SendAsync(Framed(packet), patience.Token);
        }

        await Task.Delay(500, patience.Token);
        return new Note
        {
            What = what,
            Numbers = { ["ok"] = isServed ? 1 : 0, ["open"] = isOpen ? 1 : 0, ["sent"] = sent },
        };
    }

    /// <summary>
    /// The same 50 times, one after another, because the PC's reset can come before the first byte is out. The first one
    /// that isn't reset is the last: it has missed the limit, and waiting for each would take minutes.
    /// </summary>
    private static async Task<Note> SendAsync(string what, byte[] bytes, IPAddress? from = null)
    {
        var notes = new List<Note>();
        do
            notes.Add(await SendOnceAsync(bytes, from));
        while (notes.Count < Tries && notes[^1].Numbers["reset"] == 1);
        return Sum(what, notes);
    }

    private static async Task<Note> SendOnceAsync(byte[] bytes, IPAddress? from)
    {
        using var patience = new CancellationTokenSource(ResetWithin);
        var note = NewNote();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            if (from is not null)
                socket.Bind(new IPEndPoint(from, 0));
            // Calls that block, because they send sooner after connecting. The first piece always has room.
            socket.Connect(TestNetwork.Pc, TestNetwork.Port);
            note.Numbers["connected"] = 1;
            var sent = 0;
            if (bytes.Length > 0)
            {
                sent = socket.Send(bytes.AsSpan(0, Math.Min(PieceBytes, bytes.Length)));
                note.Numbers["wrote"] = 1;
            }

            // Not blocking from here: .NET calls some resets that come while a blocking call waits "timed out".
            while (sent < bytes.Length)
                sent += await socket.SendAsync(bytes.AsMemory(sent), patience.Token);
            NoteEnd(note, await socket.ReceiveAsync(new byte[4096], patience.Token));
        }
        catch (SocketException failure)
        {
            NoteError(note, failure);
        }
        catch (OperationCanceledException)
        {
            note.Errors["nothing for 5 s"] = 1;
        }

        return note;
    }

    /// <summary>One that says nothing, for many at the same time.</summary>
    private static async Task<Note> StayAsync()
    {
        using var patience = new CancellationTokenSource(ResetWithin);
        var note = NewNote();
        try
        {
            using var socket = await Http.ConnectAsync(TestNetwork.Pc, TestNetwork.Port, patience.Token);
            note.Numbers["connected"] = 1;
            NoteEnd(note, await socket.ReceiveAsync(new byte[4096], patience.Token));
        }
        catch (SocketException failure)
        {
            NoteError(note, failure);
        }
        catch (OperationCanceledException)
        {
            note.Errors["nothing for 5 s"] = 1;
        }

        return note;
    }

    private static Note NewNote() => new()
    {
        What = "",
        Numbers = { ["tried"] = 1, ["connected"] = 0, ["wrote"] = 0, ["reset"] = 0, ["answered"] = 0 },
    };

    private static void NoteEnd(Note note, int received)
    {
        note.Numbers["answered"] = received > 0 ? 1 : 0;
        note.Errors[received > 0 ? "answered" : "closed without a reset"] = 1;
    }

    private static void NoteError(Note note, SocketException failure)
    {
        // Linux tells whoever writes after the reset "broken pipe", which .NET calls Shutdown. A reset can also come
        // before our side saw that it was connected. A port that is closed gives ConnectionRefused instead.
        if (failure.SocketErrorCode is SocketError.ConnectionReset or SocketError.Shutdown)
            note.Numbers["connected"] = note.Numbers["reset"] = 1;
        note.Errors[failure.SocketErrorCode.ToString()] = 1;
    }

    private static Note Sum(string what, IReadOnlyCollection<Note> notes)
    {
        var sum = new Note { What = what };
        foreach (var (name, number) in notes.SelectMany(note => note.Numbers))
            sum.Numbers[name] = sum.Numbers.GetValueOrDefault(name) + number;
        foreach (var (name, count) in notes.SelectMany(note => note.Errors))
            sum.Errors[name] = sum.Errors.GetValueOrDefault(name) + count;
        return sum;
    }

    /// <summary>A WebSocket's binary message, masked as a client must. RFC 6455 §5.2; the mask of zeros is allowed.</summary>
    public static byte[] Framed(byte[] packet) =>
        packet.Length < 126
            ? [0x82, (byte)(0x80 | packet.Length), 0, 0, 0, 0, .. packet]
            : [0x82, 0x80 | 126, (byte)(packet.Length >> 8), (byte)packet.Length, 0, 0, 0, 0, .. packet];
}
