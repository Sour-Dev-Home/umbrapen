using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Logging.Abstractions;

namespace Umbrapen.Network;

/// <summary>
/// Accepts the connections of the one open port and gives Kestrel only those whose sender may connect
/// (docs/own-network-check.md, S1 to S3 and S9). A refused one is reset at once: nothing of it is read, and it takes no
/// place. Kestrel's own transport starts to read before anyone can look at the sender (raw-sources/kestrel-accept-path.md).
/// </summary>
/// <param name="check">Who may connect.</param>
/// <param name="remotes">Counts the connections of each address, from the accept until each has ended.</param>
/// <param name="open">Opens the port.</param>
/// <param name="time">Times the waits between failures.</param>
/// <param name="isWatched">
/// Whether somebody still looks if the port may be open. While not, nobody new gets in, and the port stays. No wait.
/// </param>
internal sealed class OwnNetworkTransport(
    SenderCheck check, RemoteBudgets remotes, Func<IPEndPoint, IListeningSocket> open, TimeProvider time,
    Func<bool> isWatched)
    : IConnectionListenerFactory, IConnectionListener
{
    private const int BrokenAfter = 10;

    private static readonly TimeSpan RetryAfter = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan BrokenRetryAfter = TimeSpan.FromSeconds(1);

    // For a port that doesn't close, and for an accept that doesn't end although its port is closed. Windows ends both at
    // once, so this is only for the unexpected: Kestrel waits for them without a limit of its own.
    private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(1);

    private readonly TaskCompletionSource _stopping = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _isBroken;
    private IListeningSocket? _port;
    private SocketConnectionContextFactory? _connections;
    private long _turnedAway;
    private long _turnedAwayFromOutside;

    public EndPoint EndPoint => _port!.EndPoint;

    /// <summary>How many connections the check has refused.</summary>
    public long TurnedAway => Interlocked.Read(ref _turnedAway);

    /// <summary>How many of <see cref="TurnedAway"/> came from another network.</summary>
    public long TurnedAwayFromOutside => Interlocked.Read(ref _turnedAwayFromOutside);

    /// <summary>
    /// Whether the last ten accepts or more failed. The port stays open and goes on trying, because a stranger may be the
    /// cause; the next connection ends this. A listening socket that is really dead never recovers: only a new port helps.
    /// </summary>
    public bool IsBroken => _isBroken;

    private bool IsStopping => _stopping.Task.IsCompleted;

    /// <summary>Opens the port, once.</summary>
    public ValueTask<IConnectionListener> BindAsync(EndPoint endpoint, CancellationToken cancellationToken = default)
    {
        if (_port is not null || endpoint is not IPEndPoint address)
            throw new InvalidOperationException("One port on one address.");
        _port = open(address);
        _connections = new SocketConnectionContextFactory(new SocketConnectionFactoryOptions(), NullLogger.Instance);
        return ValueTask.FromResult<IConnectionListener>(this);
    }

    /// <summary>
    /// The next connection whose sender may connect. Null, which ends Kestrel's accepting for good, only once this port is
    /// closing; an exception would end it too, so none leaves here.
    /// </summary>
    /// <param name="cancellationToken">Not used: Kestrel gives none (ConnectionDispatcher.cs, v10.0.16).</param>
    public async ValueTask<ConnectionContext?> AcceptAsync(CancellationToken cancellationToken = default)
    {
        var failures = 0;
        while (!IsStopping)
        {
            Socket? socket;
            try
            {
                socket = await NextAsync().ConfigureAwait(false);
                failures = 0;
                _isBroken = false;
            }
            catch (SocketException gone) when (gone.SocketErrorCode == SocketError.ConnectionReset)
            {
                // Its sender reset it while it waited. Strangers can do that as often as they like, so it is no failure.
                await Task.Yield();
                continue;
            }
#pragma warning disable CA1031 // Whatever it is: thrown on, it would end the accepting without a word.
            catch (Exception)
#pragma warning restore CA1031
            {
                if (!IsStopping)
                    await FailedAsync(++failures).ConfigureAwait(false);
                continue;
            }

            if (socket is not null && Admit(socket) is { } connection)
                return connection;
        }

        return null;
    }

    /// <summary>
    /// From now on every connection is refused, and the port closes. It never waits and never fails, whatever Windows does.
    /// </summary>
    public void StopAccepting()
    {
        // On another thread, because the caller goes on to lift the pen.
        if (_stopping.TrySetResult())
            _ = Task.Run(Close);
    }

    /// <summary>
    /// Kestrel's way to close the port, after <see cref="StopAccepting"/> or instead of it. It waits until the port is
    /// closed, so that it can be opened again at once, but for 1 s at most. Kestrel then waits until
    /// <see cref="AcceptAsync"/> has given null.
    /// </summary>
    public async ValueTask UnbindAsync(CancellationToken cancellationToken = default)
    {
        StopAccepting();
        try
        {
            await _closed.Task.WaitAsync(CloseWait, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Nobody may wait longer for it. Close itself passes no error on.
        }
    }

    /// <summary>After the last connection has ended.</summary>
    public ValueTask DisposeAsync()
    {
        StopAccepting();
        _connections?.Dispose();
        return default;
    }

    private void Close()
    {
        try
        {
            _port?.Dispose();
        }
#pragma warning disable CA1031 // Nobody can do anything about it, and every connection is refused all the same.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        _closed.SetResult();
    }

    /// <summary>The next socket, or null when the port closes and its last accept doesn't end.</summary>
    private async Task<Socket?> NextAsync()
    {
        var accept = _port!.AcceptAsync();
        if (!accept.IsCompleted)
            await Task.WhenAny(accept, _stopping.Task).ConfigureAwait(false);
        if (accept.IsCompleted)
            return await accept.ConfigureAwait(false);

        try
        {
            return await accept.WaitAsync(CloseWait).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _ = accept.ContinueWith(
                late =>
                {
                    if (late.IsCompletedSuccessfully)
                        Refuse(late.Result);
                    else
                        _ = late.Exception; // Seen, so that .NET doesn't report it later.
                },
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            return null;
        }
    }

    /// <summary>Waits before the next try, unless the port closes meanwhile.</summary>
    private async Task FailedAsync(int inARow)
    {
        if (inARow == BrokenAfter)
            _isBroken = true;

        try
        {
            await _stopping.Task.WaitAsync(inARow < BrokenAfter ? RetryAfter : BrokenRetryAfter, time)
                .ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // The usual case: the wait is over.
        }
    }

    /// <summary>The connection for Kestrel, or null when the socket was refused. Its errors are its own.</summary>
    private CountedConnection? Admit(Socket socket)
    {
        IPAddress? counted = null;
        try
        {
            var remote = socket.RemoteEndPoint;
            if (!check.Allows(remote))
            {
                Interlocked.Increment(ref _turnedAway);
                if (check.IsOutside(remote))
                    Interlocked.Increment(ref _turnedAwayFromOutside);
            }
            else if (!IsStopping && isWatched() && remote is IPEndPoint { Address: var sender }
                && remotes.TryConnect(sender))
            {
                counted = sender;
                socket.NoDelay = true; // As Kestrel's own transport.
                return new CountedConnection(_connections!.Create(socket), remotes, sender);
            }
        }
#pragma warning disable CA1031 // Whatever it is, it concerns this one socket, and accepting goes on.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        if (counted is not null)
            remotes.Disconnected(counted);
        Refuse(socket);
        return null;
    }

    /// <summary>
    /// Closes with a reset, so that neither side keeps anything or waits: zero "forces an abortive close with linger time
    /// 0" (Kestrel's SocketConnection.cs, v10.0.16, which does the same).
    /// </summary>
    private static void Refuse(Socket socket)
    {
        try
        {
            socket.Close(timeout: 0);
        }
#pragma warning disable CA1031 // A socket that is already gone can fail in any way, and accepting goes on.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
