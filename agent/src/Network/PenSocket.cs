using System.Net;
using System.Net.WebSockets;
using System.Threading.Channels;
using Umbrapen.Core;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>
/// One WebSocket: a binary message is one packet for the server, and the server's packets go back through a bounded
/// queue. Messages are handled one at a time, so a sender that is too fast waits in TCP, not in this process. Until
/// the server accepts a sealed packet from it, it gets a small budget and a short time (spec-v0 §6).
/// </summary>
internal sealed class PenSocket : IPeer
{
    private static readonly TimeSpan CloseWait = TimeSpan.FromMilliseconds(500);

    // How long a removed device may take to read its goodbye and to answer the close.
    private static readonly TimeSpan CutWait = TimeSpan.FromSeconds(1);

    // Held only for moments: Close is called under the server's lock.
    private readonly Lock _ending = new();

    private readonly PenListener _listener;
    private readonly IPAddress _remote;
    private readonly Channel<byte[]> _outbox;
    private TokenBucket _messages;
    private TokenBucket _unproven;
    private bool _proven; // Only ever set from inside Receive, on the thread that reads this.
    private volatile bool _isClosed;
    private CancellationTokenSource? _cut; // Only while the connection runs, and only under _ending.

    public PenSocket(PenListener listener, IPAddress remote)
    {
        _listener = listener;
        _remote = remote;
        var limits = listener.Limits;
        var nowUs = listener.Clock.NowMicros;
        _messages = new TokenBucket(limits.MessageBurst, limits.MessagesPerSecond, nowUs);
        _unproven = new TokenBucket(limits.UnprovenBurst, limits.UnprovenPerSecond, nowUs);
        // Wait mode makes TryWrite say no when full. No synchronous continuations: Send runs under the server's lock.
        _outbox = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(limits.QueuedPackets)
        {
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    /// <summary>Packets that wait to be sent.</summary>
    internal int Queued => _outbox.Reader.Count;

    public void Send(byte[] datagram) => _outbox.Writer.TryWrite(datagram);

    public void Accepted() => _proven = true;

    public bool IsClosed => _isClosed;

    public IPAddress? OwnAddress => _listener.Address;

    public IPAddress? RemoteAddress => _remote;

    public bool MayBeginSession => _listener.IsWatched();

    public void Close()
    {
        // SendAsync sends what is queued, then a close.
        _outbox.Writer.TryComplete();
        lock (_ending)
        {
            _isClosed = true;
            _cut?.CancelAfter(CutWait);
        }
    }

    /// <summary>Returns when the connection is over. It doesn't throw.</summary>
    public async Task RunAsync(WebSocket socket, CancellationToken requestAborted)
    {
        using var idle = new CancellationTokenSource(_listener.Limits.IdleTimeout);
        using var proof = new CancellationTokenSource(_listener.Limits.ProofTimeout);
        // Of its own, so that a listener that closes meanwhile can't put the cut off.
        using var cut = new CancellationTokenSource();
        lock (_ending)
            _cut = cut;
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(
            idle.Token, proof.Token, cut.Token, requestAborted);
        // When the listener closes: send what is queued and a close, and give up shortly after.
        using var stopping = _listener.Stopping.Register(() =>
        {
            abort.CancelAfter(CloseWait);
            _outbox.Writer.TryComplete();
        });
        var sending = SendAsync(socket, abort);
        try
        {
            await ReceiveAsync(socket, idle, proof, abort.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Whatever went wrong belongs to this connection alone. Nothing is logged: it could hold packets or
            // addresses.
            socket.Abort();
        }

        _outbox.Writer.TryComplete();
        await sending.ConfigureAwait(false);
        lock (_ending)
        {
            _isClosed = true;
            _cut = null;
        }

        _listener.Server.Ended(this);
    }

    private async Task ReceiveAsync(
        WebSocket socket, CancellationTokenSource idle, CancellationTokenSource proof, CancellationToken abort)
    {
        // One byte more than the largest packet, to see that a message is too long.
        var buffer = new byte[Datagram.MaxBytes + 1];
        var length = 0;
        while (socket.State is WebSocketState.Open or WebSocketState.CloseSent)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(length), abort).ConfigureAwait(false);
            if (part.MessageType == WebSocketMessageType.Close)
                return;
            length += part.Count;
            if (part.MessageType != WebSocketMessageType.Binary || length > Datagram.MaxBytes)
            {
                socket.Abort();
                return;
            }

            if (!part.EndOfMessage)
                continue;
            idle.CancelAfter(_listener.Limits.IdleTimeout);
            // The one reading is for the budget and, as when the packet was read, for the delay figures.
            var readUs = _listener.Clock.NowMicros;
            if (MayDeliver(readUs))
                Deliver(buffer.AsSpan(0, length), readUs);
            else
                _listener.CountDropped();
            if (_proven)
                proof.CancelAfter(Timeout.InfiniteTimeSpan);
            length = 0;
        }
    }

    /// <summary>
    /// A proven connection has a budget of its own, so that nothing the others send can starve it. An unproven one is
    /// also charged to its address and to everyone, which reconnecting doesn't reset.
    /// </summary>
    private bool MayDeliver(long nowUs)
    {
        if (_isClosed)
            return false;
        ref var own = ref (_proven ? ref _messages : ref _unproven);
        if (!own.Has(nowUs) || (!_proven && !_listener.Remotes.TryTakeUnproven(_remote)))
            return false;
        own.Take();
        return true;
    }

    private void Deliver(ReadOnlySpan<byte> datagram, long readUs)
    {
        try
        {
            _listener.Server.Receive(datagram, this, readUs);
        }
        catch (Exception failure)
        {
            // Not the sender's fault, such as a pen that couldn't be lifted. RunAsync ends this connection.
            _listener.Report(failure);
            throw;
        }
    }

    private async Task SendAsync(WebSocket socket, CancellationTokenSource abort)
    {
        try
        {
            await foreach (var datagram in _outbox.Reader.ReadAllAsync(abort.Token).ConfigureAwait(false))
            {
                await socket.SendAsync(datagram, WebSocketMessageType.Binary, true, abort.Token)
                    .ConfigureAwait(false);
            }

            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, abort.Token)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // The peer is gone or too slow. Ending the receive side ends the connection.
            socket.Abort();
        }
    }
}
