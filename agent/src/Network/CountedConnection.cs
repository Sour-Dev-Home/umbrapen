using System.IO.Pipelines;
using System.Net;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Http.Features;

namespace Umbrapen.Network;

/// <summary>
/// A connection of Kestrel's that gives its sender's place back when it has ended, whoever ended it. Kestrel disposes every
/// connection that it was given, also one above its own limit, and that one twice (KestrelConnectionOfT.cs and
/// ConnectionLimitMiddleware.cs, v10.0.16). Everything else goes to Kestrel's own connection.
/// </summary>
internal sealed class CountedConnection(ConnectionContext inner, RemoteBudgets remotes, IPAddress sender)
    : ConnectionContext
{
    private int _returned;

    public override string ConnectionId
    {
        get => inner.ConnectionId;
        set => inner.ConnectionId = value;
    }

    public override IFeatureCollection Features => inner.Features;

    public override IDictionary<object, object?> Items
    {
        get => inner.Items;
        set => inner.Items = value;
    }

    public override IDuplexPipe Transport
    {
        get => inner.Transport;
        set => inner.Transport = value;
    }

    public override CancellationToken ConnectionClosed
    {
        get => inner.ConnectionClosed;
        set => inner.ConnectionClosed = value;
    }

    public override EndPoint? LocalEndPoint
    {
        get => inner.LocalEndPoint;
        set => inner.LocalEndPoint = value;
    }

    public override EndPoint? RemoteEndPoint
    {
        get => inner.RemoteEndPoint;
        set => inner.RemoteEndPoint = value;
    }

    public override void Abort() => inner.Abort();

    public override void Abort(ConnectionAbortedException abortReason) => inner.Abort(abortReason);

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await inner.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            if (Interlocked.Exchange(ref _returned, 1) == 0)
                remotes.Disconnected(sender);
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
