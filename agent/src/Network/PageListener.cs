using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.AspNetCore.WebSockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Umbrapen.Core;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>
/// The agent's one open port (spec-v0 §6, "Listener"): the Safari page and its WebSocket, on one address, for senders
/// on the local subnet. Kestrel is used without a host, so no configuration from outside can change anything, and
/// with no logger, so nothing about a packet, key or address is written anywhere. The caller still calls
/// <see cref="SessionServer.Tick"/>.
/// </summary>
internal sealed class PageListener : IDisposable
{
    private static readonly TimeSpan StopWait = TimeSpan.FromMilliseconds(1500);

    private const long ReportEveryUs = 1_000_000;

    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _reporting = new();
    private readonly KestrelServer _kestrel;
    private readonly Action<Exception>? _onError;
    private long? _reportedUs;
    private long _dropped;
    private int _disposed;

    private PageListener(
        SessionServer server, IClock clock, ListenerLimits limits, RemoteBudgets remotes, KestrelServer kestrel,
        Action<Exception>? onError)
    {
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

    /// <summary>The only <c>Origin</c> that may open the WebSocket: the page's own.</summary>
    public string Origin => "http://" + Host;

    /// <summary>Messages that the limits kept from the server, for diagnostics.</summary>
    public long DroppedMessages => Interlocked.Read(ref _dropped);

    internal SessionServer Server { get; }

    internal IClock Clock { get; }

    internal ListenerLimits Limits { get; }

    internal RemoteBudgets Remotes { get; }

    internal CancellationToken Stopping { get; }

    /// <summary>Starts to listen. The files are read now; later changes to the folder have no effect.</summary>
    /// <param name="address">One address of this PC, never a wildcard.</param>
    /// <param name="port">0 lets Windows choose; <see cref="Port"/> says which.</param>
    /// <param name="subnet">Who may connect.</param>
    /// <param name="onError">
    /// Told when handling a packet threw, such as a pen that couldn't be lifted: at most once a second, on a thread of
    /// the listener's. That connection closes; the listener goes on.
    /// </param>
    /// <exception cref="ArgumentException">The address doesn't name one adapter address.</exception>
    /// <exception cref="IOException">The port is taken.</exception>
    public static PageListener Start(
        IPAddress address, int port, LocalSubnet subnet, string pageFolder, SessionServer server, IClock clock,
        ListenerLimits? limits = null, Action<Exception>? onError = null) =>
        Start(new IPEndPoint(address, port), subnet, pageFolder, server, clock, limits, onError);

    /// <summary>The same, on an end point that a test can use to hold up an accept.</summary>
    internal static PageListener Start(
        IPEndPoint endPoint, LocalSubnet subnet, string pageFolder, SessionServer server, IClock clock,
        ListenerLimits? limits = null, Action<Exception>? onError = null)
    {
        var address = endPoint.Address;
        if (!IsOneAddress(address))
            throw new ArgumentException("Listen on one address, not on all of them.", nameof(endPoint));

        limits ??= new ListenerLimits();
        var files = PageFiles.Read(pageFolder);
        var remotes = new RemoteBudgets(clock, limits);
        var options = Configure(limits);
        options.Listen(endPoint, listen =>
        {
            listen.Protocols = HttpProtocols.Http1;
            // Before anything of the request is read.
            listen.Use(next => connection => AdmitAsync(connection, next, subnet, remotes));
        });

        var transport = new SocketTransportFactory(
            Options.Create(new SocketTransportOptions()), NullLoggerFactory.Instance);
        var kestrel = new KestrelServer(Options.Create(options), transport, NullLoggerFactory.Instance);
        var listener = new PageListener(server, clock, limits, remotes, kestrel, onError);
        try
        {
            var requests = new PageRequests(listener, files);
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

    /// <summary>False for wildcard, broadcast and multicast addresses, which would open more than one.</summary>
    internal static bool IsOneAddress(IPAddress address)
    {
        var plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (plain.Equals(IPAddress.Broadcast))
            return false;
        // Bytes, because a scope id makes "::%3" differ from the wildcard while it still opens every address.
        var bytes = plain.GetAddressBytes();
        if (!bytes.AsSpan().ContainsAnyExcept((byte)0))
            return false;
        return plain.AddressFamily == AddressFamily.InterNetworkV6 ? !plain.IsIPv6Multicast : (bytes[0] & 0xF0) != 0xE0;
    }

    /// <summary>
    /// Ends the pen session, which lifts the pen, says goodbye and closes every connection. A client that doesn't
    /// answer holds this up for about 2 s at most.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        try
        {
            try
            {
                Server.Disconnect(ByeReason.Finished);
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
            Server.Disconnect(ByeReason.Finished);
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

    /// <summary>Lets a connection through for a local sender that doesn't have too many.</summary>
    private static async Task AdmitAsync(
        ConnectionContext connection, ConnectionDelegate next, LocalSubnet subnet, RemoteBudgets remotes)
    {
        if (connection.RemoteEndPoint is not IPEndPoint remote || !subnet.Contains(remote.Address)
            || !remotes.TryConnect(remote.Address))
        {
            connection.Abort();
            return;
        }

        try
        {
            await next(connection).ConfigureAwait(false);
        }
        finally
        {
            remotes.Disconnected(remote.Address);
        }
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
