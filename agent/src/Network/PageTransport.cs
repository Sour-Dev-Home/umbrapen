using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Logging.Abstractions;

namespace Umbrapen.Network;

/// <summary>
/// Kestrel's socket transport, except that it closes the socket of an accept that fails. When the listening socket
/// closes after Windows has connected a client and before .NET has finished the accept, .NET drops the client's socket
/// without closing it (FinishOperationSyncSuccess in SocketAsyncEventArgs.cs, dotnet/runtime v10.0.16), and Kestrel
/// never learns of it. The client would stay connected until the garbage collector finds the socket.
/// </summary>
internal sealed class PageTransport : IConnectionListenerFactory
{
    private const int Backlog = 512; // Kestrel's own default (SocketTransportOptions.Backlog).

    public ValueTask<IConnectionListener> BindAsync(EndPoint endpoint, CancellationToken cancellationToken = default)
    {
        Socket socket;
        try
        {
            socket = SocketTransportOptions.CreateDefaultBoundListenSocket(endpoint);
        }
        catch (SocketException taken) when (taken.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            // What Kestrel turns into the IOException that Start documents.
            throw new AddressInUseException(taken.Message, taken);
        }

        socket.Listen(Backlog);
        return ValueTask.FromResult<IConnectionListener>(new Listener(socket));
    }

    private sealed class Listener(Socket listening) : IConnectionListener
    {
        private readonly SocketConnectionContextFactory _connections =
            new(new SocketConnectionFactoryOptions(), NullLogger.Instance);

        public EndPoint EndPoint { get; } = listening.LocalEndPoint!;

        /// <summary>The next connection, or null once the listener is closed.</summary>
        public async ValueTask<ConnectionContext?> AcceptAsync(CancellationToken cancellationToken = default)
        {
            while (true)
            {
                var client = new Socket(listening.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await listening.AcceptAsync(client, cancellationToken).ConfigureAwait(false);
                    client.NoDelay = true;
                    return _connections.Create(client);
                }
                catch (Exception failure)
                {
                    client.Dispose();
                    if (failure is ObjectDisposedException
                        or SocketException { SocketErrorCode: SocketError.OperationAborted })
                    {
                        return null;
                    }

                    // Any other socket error is the client's: it was gone before it was accepted.
                    if (failure is not SocketException)
                        throw;
                }
            }
        }

        public ValueTask UnbindAsync(CancellationToken cancellationToken = default)
        {
            listening.Dispose();
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            listening.Dispose();
            _connections.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
