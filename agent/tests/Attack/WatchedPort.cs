using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Umbrapen.Network;

namespace Umbrapen.Attack;

/// <summary>The product's own open port, which also counts what its accept gives and with which errors it fails.</summary>
internal sealed class WatchedPort(IListeningSocket inner) : IListeningSocket
{
    private long _accepted;
    private int _noFiles; // Kestrel accepts one after the other, so only one at a time changes it.

    public ConcurrentDictionary<string, long> Errors { get; } = new();

    /// <summary>The longest run of failures for want of files, with no connection in between.</summary>
    public int NoFilesInARow { get; private set; }

    public long Accepted => Interlocked.Read(ref _accepted);

    public EndPoint EndPoint => inner.EndPoint;

    public async Task<Socket> AcceptAsync()
    {
        try
        {
            var socket = await inner.AcceptAsync().ConfigureAwait(false);
            Interlocked.Increment(ref _accepted);
            _noFiles = 0;
            return socket;
        }
        catch (Exception failure)
        {
            var name = failure is SocketException socket
                ? $"{socket.SocketErrorCode} ({socket.NativeErrorCode})"
                : failure.GetType().Name;
            Errors.AddOrUpdate(name, 1, (_, count) => count + 1);
            if (failure is SocketException { SocketErrorCode: SocketError.TooManyOpenSockets })
                NoFilesInARow = Math.Max(NoFilesInARow, ++_noFiles);
            throw;
        }
    }

    public void Dispose() => inner.Dispose();
}
