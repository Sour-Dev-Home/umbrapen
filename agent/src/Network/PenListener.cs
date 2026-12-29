using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.WebSockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Umbrapen.Core;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>
/// The agent's one open port (spec-v0 §6, "Listener"): the limits and the pen's WebSocket, on one address, for senders
/// on the local subnet. Everything of the Safari page is in <c>PageAnswers</c>, which a release leaves out. Kestrel is
/// used without a host, so no configuration from outside can change anything, and with no logger, so nothing about a
/// packet, key or address is written anywhere. The caller still calls <see cref="SessionServer.Tick"/>.
/// </summary>
internal sealed class PenListener : IDisposable
{
    private static readonly TimeSpan StopWait = TimeSpan.FromMilliseconds(1500);

    private const long ReportEveryUs = 1_000_000;

    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _reporting = new();
    private readonly OwnNetworkTransport _transport;
    private readonly KestrelServer _kestrel;
    private readonly Action<Exception>? _onError;
    private long? _reportedUs;
    private long _dropped;
    private int _disposed;

    private PenListener(
        SessionServer server, IClock clock, ListenerLimits limits, RemoteBudgets remotes, OwnNetworkTransport transport,
        KestrelServer kestrel, Func<bool> isWatched, Action<Exception>? onError)
    {
        _transport = transport;
        IsWatched = isWatched;
        Server = server;
        Clock = clock;
        Limits = limits;
        Remotes = remotes;
        Stopping = _stopping.Token;
        _kestrel = kestrel;
        _onError = onError;
    }

    public int Port { get; private set; }

    /// <summary>The one address that it is bound to. Null only until then, when no request is answered yet.</summary>
    internal IPAddress? Address { get; private set; }

    /// <summary>The only <c>Host</c> header that is answered.</summary>
    public string Host { get; private set; } = "";

    /// <summary>The only <c>Origin</c> that may open the WebSocket. The app sends it, and the page has it.</summary>
    public string Origin => "http://" + Host;

    /// <summary>Messages that the limits kept from the server, for diagnostics.</summary>
    public long DroppedMessages => Interlocked.Read(ref _dropped);

    /// <summary>Connections that were refused because of their sender, for diagnostics. Never who it was.</summary>
    public long TurnedAway => _transport.TurnedAway;

    /// <summary>Those of them that came from another network, and not from something on this PC.</summary>
    public long TurnedAwayFromOutside => _transport.TurnedAwayFromOutside;

    /// <summary>
    /// Whether Windows keeps failing to give connections. The listener goes on trying and the open connections stay; only a
    /// new listener helps when the port is really dead.
    /// </summary>
    public bool IsBroken => _transport.IsBroken;

    internal SessionServer Server { get; }

    internal IClock Clock { get; }

    internal ListenerLimits Limits { get; }

    internal RemoteBudgets Remotes { get; }

    /// <summary>Whether somebody still looks often enough if the port may be open.</summary>
    internal Func<bool> IsWatched { get; }

    internal CancellationToken Stopping { get; }

    /// <summary>Starts to listen.</summary>
    /// <param name="address">One IPv4 address of this PC, never a wildcard and never the loopback address.</param>
    /// <param name="port">0 lets Windows choose; <see cref="Port"/> says which.</param>
    /// <param name="subnet">Who may connect.</param>
    /// <param name="pc">The PC's own addresses, which may not. The caller keeps them up to date.</param>
    /// <param name="server">Gets the packets.</param>
    /// <param name="clock">The server's clock.</param>
    /// <param name="isWatched">
    /// Whether somebody still looks often enough if the port may be open. While not, every new connection is refused at the
    /// accept, and no session begins on an older one. It must not wait or throw: each of the two asks.
    /// </param>
    /// <param name="onError">
    /// Told when handling a packet threw, such as a pen that couldn't be lifted: at most once a second, on a thread of
    /// the listener's. That connection closes; the listener goes on.
    /// </param>
    /// <exception cref="ArgumentException">Nothing may listen on that address.</exception>
    /// <exception cref="IOException">The port is taken.</exception>
    public static PenListener Start(
        IPAddress address, int port, LocalSubnet subnet, PcAddresses pc, SessionServer server, IClock clock,
        Func<bool> isWatched, Action<Exception>? onError = null
#if DEBUG
        , PageAnswers? page = null
#endif
        ) =>
        Start(
            new IPEndPoint(address, port), new SenderCheck(address, subnet, pc), server, clock, isWatched,
            onError: onError
#if DEBUG
            , page: page
#endif
            );

    /// <summary>
    /// The same, with parts of a test's own: an end point that holds up an accept, a check for the loopback address, a
    /// port that fails on order.
    /// </summary>
    internal static PenListener Start(
        IPEndPoint endPoint, SenderCheck check, SessionServer server, IClock clock, Func<bool> isWatched,
        ListenerLimits? limits = null, Action<Exception>? onError = null,
        Func<IPEndPoint, IListeningSocket>? open = null
#if DEBUG
        , PageAnswers? page = null
#endif
        )
    {
        var address = endPoint.Address;
        if (!address.Equals(check.Own))
            throw new ArgumentException("The check is for another address.", nameof(endPoint));

        limits ??= new ListenerLimits();
        var remotes = new RemoteBudgets(clock, limits);
        var options = Configure(limits);
        options.Listen(endPoint, listen =>
        {
            listen.Protocols = HttpProtocols.Http1;
            listen.Use(next => connection => CheckAgainAsync(connection, next, check));
        });

        var transport = new OwnNetworkTransport(
            check, remotes, open ?? ListeningSocket.Open, TimeProvider.System, isWatched);
        var kestrel = new KestrelServer(Options.Create(options), transport, NullLoggerFactory.Instance);
        var listener = new PenListener(server, clock, limits, remotes, transport, kestrel, isWatched, onError);
        try
        {
#if DEBUG
            var requests = new PenRequests(listener, page);
#else
            var requests = new PenRequests(listener);
#endif
            var sockets = new WebSocketMiddleware(
                requests.HandleAsync,
                Options.Create(new WebSocketOptions { KeepAliveInterval = TimeSpan.Zero }),
                NullLoggerFactory.Instance);
            // On the thread pool, so that no caller's synchronization context can be waited on.
            var application = new Application(context => sockets.Invoke(Metered(context, clock, limits)));
            Task.Run(() => kestrel.StartAsync(application, CancellationToken.None)).GetAwaiter().GetResult();
            listener.Bound(address);
        }
        catch
        {
            // Not Dispose: a listener that never started has no session to end.
            listener.Release();
            throw;
        }

        return listener;
    }

    /// <summary>
    /// Stops accepting, ends the pen session, which lifts the pen, says goodbye and closes every connection. A client that
    /// doesn't answer holds this up for about 2 s at most.
    /// </summary>
    public void Dispose() => Close(ByeReason.Finished);

    /// <summary>The same with another goodbye, or with None for one that looks like a lost connection.</summary>
    public void Close(ByeReason reason)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        // First, and it neither waits nor fails: whatever Windows does with the port, the pen is lifted next.
        _transport.StopAccepting();
        try
        {
            try
            {
                Server.Disconnect(reason);
            }
            finally
            {
                // No pairing code or Allow question outlives the listener that the code points to.
                Server.HidePairingCode();
            }
        }
        finally
        {
            _stopping.Cancel();
            using var giveUp = new CancellationTokenSource(StopWait);
            Task.Run(() => _kestrel.StopAsync(giveUp.Token)).GetAwaiter().GetResult();
            Release();
            // .NET forgets, without closing it, a connection that Windows accepted just as the port closed
            // (dotnet/runtime issue 138140, seen in v10.0.16). Its finalizer closes it, shortly after this. Remove this
            // once .NET is fixed.
            GC.Collect();
            // Again: a packet that was on its way could have made a session active after the first time.
            Server.Disconnect(reason);
        }
    }

    internal void CountDropped() => Interlocked.Increment(ref _dropped);

    /// <summary>Passes on the exception alone: no packet and no address.</summary>
    internal void Report(Exception failure)
    {
        lock (_reporting)
        {
            var nowUs = Clock.NowMicros;
            if (nowUs - _reportedUs < ReportEveryUs)
                return;
            _reportedUs = nowUs;
        }

        _onError?.Invoke(failure);
    }

    private void Release()
    {
        _kestrel.Dispose();
        _stopping.Dispose();
    }

    /// <summary>What a browser sends as <c>Host</c> for this address: it leaves out the default port.</summary>
    internal static string HostHeader(IPAddress address, int port)
    {
        var withPort = new IPEndPoint(address, port).ToString();
        return port == 80 ? withPort[..^":80".Length] : withPort;
    }

    private static KestrelServerOptions Configure(ListenerLimits limits)
    {
        var options = new KestrelServerOptions { AddServerHeader = false };
        options.Limits.MaxConcurrentConnections = limits.MaxConnections;
        options.Limits.MaxConcurrentUpgradedConnections = limits.MaxWebSockets;
        options.Limits.MaxRequestHeadersTotalSize = limits.MaxHeaderBytes;
        options.Limits.MaxRequestHeaderCount = 32;
        options.Limits.MaxRequestLineSize = 2048;
        options.Limits.MaxRequestBufferSize = 2 * limits.MaxHeaderBytes;
        options.Limits.MaxRequestBodySize = 0;
        options.Limits.RequestHeadersTimeout = limits.HeadersTimeout;
        options.Limits.KeepAliveTimeout = limits.KeepAliveTimeout;
        return options;
    }

    /// <summary>
    /// The sender's check once more, inside Kestrel (S7). The same code as at the accept, so no second layer: it only sees
    /// a sender that may no longer connect since then. It counts nothing.
    /// </summary>
    private static Task CheckAgainAsync(ConnectionContext connection, ConnectionDelegate next, SenderCheck check)
    {
        if (check.Allows(connection.RemoteEndPoint))
            return next(connection);
        connection.Abort();
        return Task.CompletedTask;
    }

    private static HttpContext Metered(HttpContext context, IClock clock, ListenerLimits limits)
    {
        if (context.Features.Get<IHttpUpgradeFeature>() is { } upgrade)
            context.Features.Set<IHttpUpgradeFeature>(new FrameMeter.Upgrade(upgrade, clock, limits));
        return context;
    }

    private void Bound(IPAddress address)
    {
        var bound = _kestrel.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        Port = new Uri(bound).Port;
        Address = address;
        Host = HostHeader(address, Port);
    }

    private sealed class Application(RequestDelegate handle) : IHttpApplication<HttpContext>
    {
        public HttpContext CreateContext(IFeatureCollection contextFeatures) => new DefaultHttpContext(contextFeatures);

        public Task ProcessRequestAsync(HttpContext context) => handle(context);

        public void DisposeContext(HttpContext context, Exception? exception)
        {
        }
    }
}
