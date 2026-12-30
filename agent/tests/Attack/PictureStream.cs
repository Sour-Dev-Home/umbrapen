using System.Net.WebSockets;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;

namespace Umbrapen.Attack;

/// <summary>The iPad's end of one picture connection: it opens it with the offer's keys and answers every packet.</summary>
internal sealed class PictureStream : IDisposable
{
    private readonly IPadSocket _socket = new();
    private readonly PictureChannel _channel;
    private readonly byte[] _packet = new byte[PictureChannel.MaxFromAgentBytes];
    private readonly byte[] _inside = new byte[PictureCodec.MaxBytes];
    private readonly TaskCompletionSource<bool> _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ulong _shown;
    private int _count;

    private PictureStream(Message.MirrorOffer offer) =>
        _channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);

    /// <summary>When each picture was made on the PC, and when it was here. Only read it once <see cref="Done"/> is.</summary>
    public List<(long MadeUs, long CameUs)> Pictures { get; } = [];

    /// <summary>How many came so far.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Whether a picture came, as soon as that is known.</summary>
    public Task<bool> First => _first.Task;

    /// <summary>Once the PC says that the pictures are paused.</summary>
    public Task Paused => _paused.Task;

    /// <summary>Until the connection is over.</summary>
    public Task Done { get; private set; } = Task.CompletedTask;

    /// <summary>When it was over.</summary>
    public long ClosedUs { get; private set; }

    /// <summary>Takes this offer, or gives null when the PC doesn't let it.</summary>
    /// <param name="offer">One that nobody took yet.</param>
    /// <param name="port">The PC's.</param>
    /// <param name="refused">Told the status of the PC's answer when it didn't, or 0 when none came.</param>
    public static async Task<PictureStream?> TryTakeAsync(Message.MirrorOffer offer, int port, Action<int>? refused = null)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var stream = new PictureStream(offer);
        try
        {
            await stream._socket.ConnectAsync("/mirror", port, patience.Token);
            await stream.AnswerAsync();
            stream.Done = stream.ListenAsync();
            return stream;
        }
        catch (Exception failure) when (IPadRole.IsOver(failure))
        {
            refused?.Invoke((int)stream._socket.Socket.HttpStatusCode);
            stream.Dispose();
            return null;
        }
    }

    /// <summary>The connection is gone without a word.</summary>
    public void Drop() => _socket.Socket.Abort();

    public void Dispose()
    {
        _socket.Dispose();
        _channel.Dispose();
    }

    private async Task ListenAsync()
    {
        try
        {
            while (await _socket.ReceiveAsync(_packet, CancellationToken.None) is > 0 and var length)
            {
                var cameUs = Note.NowUs;
                if (!_channel.TryOpen(_packet.AsSpan(0, length), _inside, out var count))
                    throw new WebSocketException("Not the PC's packet.");
                Read(_inside.AsSpan(0, count), cameUs);
                await AnswerAsync();
            }
        }
        catch (Exception gone) when (IPadRole.IsOver(gone))
        {
            // Over, by the PC or by us.
        }

        ClosedUs = Note.NowUs;
        _first.TrySetResult(false);
    }

    private void Read(ReadOnlySpan<byte> inside, long cameUs)
    {
        if (PictureCodec.IsPaused(inside))
            _paused.TrySetResult();
        if (PictureCodec.TryDecode(inside, out var picture, out var jpeg, out _) && picture is not null
            && MadeUpPictures.MadeAt(jpeg) is { } madeUs)
        {
            Pictures.Add((madeUs, cameUs));
            Interlocked.Increment(ref _count);
            _first.TrySetResult(true);
        }
    }

    private async Task AnswerAsync()
    {
        var message = new byte[Codec.MaxMessageBytes];
        var length = Codec.Encode(new Message.PictureShown((uint)_shown, _shown), message);
        var packet = new byte[Datagram.MaxBytes];
        if (!_channel.TrySeal(message.AsSpan(0, length), packet, out var sealedLength))
            throw new InvalidOperationException("No counter is left.");
        _shown++;
        await _socket.Socket.SendAsync(
            packet.AsMemory(0, sealedLength), WebSocketMessageType.Binary, true, CancellationToken.None);
    }
}
