using System.Collections.Concurrent;
using System.Threading.Channels;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>An iPad that can also show pictures: its pen session, and the offers that come in it.</summary>
internal sealed class MirrorIPad(int port, byte who, bool followsThePcsClock = false) : IDisposable
{
    private static readonly TimeSpan OneTry = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(100);

    private readonly Channel<Message.MirrorOffer> _offers = Channel.CreateUnbounded<Message.MirrorOffer>();
    private PenSession? _pen;
    private Task _listening = Task.CompletedTask;
    private readonly ConcurrentQueue<long> _offeredAt = new();
    private readonly ConcurrentQueue<(long AtUs, int Status)> _refused = new();

    /// <summary>Runs at each ping of the PC, whose time it gets, before the next message is read.</summary>
    public Func<ulong, Task>? OnPing { get; set; }

    public PenSession Pen => _pen ?? throw new InvalidOperationException("Not connected yet.");

    public bool IsConnected => _pen is not null && !_listening.IsCompleted;

    /// <summary>How many offers came.</summary>
    public int Offered => _offeredAt.Count;

    /// <summary>
    /// When each of them came, and when the PC refused one in <see cref="SeeAgainAsync"/>, with the answer's status in
    /// <see cref="Note.EachSecond"/>, or 0 for a connection without an answer.
    /// </summary>
    public Note[] OfferNotes(string kind) =>
    [
        new Note { What = "offers." + kind, DueUs = [.. _offeredAt] },
        new Note
        {
            What = "refused." + kind,
            DueUs = [.. _refused.Select(one => one.AtUs)],
            EachSecond = [.. _refused.Select(one => (long)one.Status)],
        },
    ];

    /// <summary>Tries until the PC has taken this iPad and heard its Hello.</summary>
    public async Task<bool> ConnectAsync(TimeSpan within)
    {
        for (var untilUs = Note.NowUs + (long)within.TotalMicroseconds; Note.NowUs < untilUs; await Task.Delay(BetweenTries))
        {
            using var patience = new CancellationTokenSource(OneTry);
            try
            {
                var pen = await PenSession.OpenAsync(PcWorld.KeyOf(who), port, followsThePcsClock, patience.Token);
                await pen.SendAsync(
                    seq => new Message.Hello(seq, 0, 0, ClientKind.Native, Message.Hello.TakesTiles, 1280, 720),
                    patience.Token);
                _pen?.Dispose();
                _pen = pen;
                _listening = ListenAsync(pen);
                return true;
            }
            catch (Exception refused) when (IPadRole.IsOver(refused))
            {
                // Refused, busy, or no place.
            }
        }

        return false;
    }

    /// <summary>The newest offer that wasn't given yet, or null when none came in this time.</summary>
    public async Task<Message.MirrorOffer?> OfferAsync(TimeSpan within)
    {
        using var patience = new CancellationTokenSource(within);
        try
        {
            var offer = await _offers.Reader.ReadAsync(patience.Token);
            while (_offers.Reader.TryRead(out var newer))
                offer = newer;
            return offer;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Takes each new offer until a picture comes, and connects its pen again when that is lost.</summary>
    /// <returns>The pictures' connection, or null when none came in this time.</returns>
    public async Task<PictureStream?> SeeAgainAsync(TimeSpan within)
    {
        var untilUs = Note.NowUs + (long)within.TotalMicroseconds;
        while (Note.NowUs < untilUs)
        {
            if (!IsConnected && !await ConnectAsync(TimeSpan.FromSeconds(1)))
                continue;
            if (await OfferAsync(TimeSpan.FromMilliseconds(500)) is not { } offer)
                continue;
            if (await PictureStream.TryTakeAsync(offer, port, status => _refused.Enqueue((Note.NowUs, status))) is not { } stream)
                continue;

            if (await stream.First)
                return stream;
            stream.Dispose();
        }

        return null;
    }

    /// <summary>Goes on with a stroke, 20 frames a second. Its number tells the PC's script which cycle this is.</summary>
    public async Task DrawAsync(ushort stroke, CancellationToken until)
    {
        while (!until.IsCancellationRequested)
        {
            if (IsConnected)
                await IPadRole.TrySendAsync(Pen, (ulong)Note.NowUs, stroke);
            await Task.Delay(50, CancellationToken.None);
        }
    }

    public async Task<bool> SayAsync(Func<uint, Message> create)
    {
        try
        {
            await Pen.SendAsync(create, CancellationToken.None);
            return true;
        }
        catch (Exception gone) when (IPadRole.IsOver(gone))
        {
            return false;
        }
    }

    public Task<bool> SignalAsync(MirrorSignalKind kind, ulong? atUs = null) =>
        SayAsync(seq => new Message.MirrorSignal(seq, atUs ?? (ulong)Note.NowUs, kind));

    /// <summary>Says goodbye, if the PC still listens.</summary>
    public async Task LeaveAsync()
    {
        if (!IsConnected)
            return;
        await SayAsync(seq => new Message.Bye(seq, (byte)ByeReason.Finished));
        Pen.Drop();
        await _listening;
    }

    public void Dispose() => _pen?.Dispose();

    private async Task ListenAsync(PenSession pen)
    {
        try
        {
            while (true)
            {
                switch (await pen.ReceiveAsync(CancellationToken.None))
                {
                    case Message.MirrorOffer offer:
                        _offeredAt.Enqueue(Note.NowUs);
                        _offers.Writer.TryWrite(offer);
                        break;
                    case Message.Ping ping when OnPing is { } onPing:
                        await onPing(ping.SentUs);
                        break;
                }
            }
        }
        catch (Exception gone) when (IPadRole.IsOver(gone))
        {
            // The PC or we ended it.
        }
    }
}
