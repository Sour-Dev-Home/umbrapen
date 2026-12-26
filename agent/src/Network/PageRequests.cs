using System.Collections.Frozen;
using System.Net;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Umbrapen.Network;

/// <summary>Answers one HTTP request: a file of the page, or the WebSocket.</summary>
internal sealed class PageRequests(
    PageListener listener, FrozenDictionary<string, (byte[] Bytes, string ContentType)> files)
{
    public const string SocketPath = "/pen"; // The path the page asks for.
#if DEBUG
    public const string MirrorPath = "/mirror"; // The second one, for pictures (ADR 0016).
#endif

    public async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        var response = context.Response;
        SetHeaders(response.Headers);

        // Exactly this address: a name that was made to point here (DNS rebinding) is refused.
        if (request.Headers.Host != listener.Host)
        {
            response.StatusCode = StatusCodes.Status403Forbidden;
        }
        else if (context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody != false)
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            response.Headers.Connection = "close";
        }
        else if (request.Path == SocketPath)
        {
            await AcceptAsync(context, RunPenAsync).ConfigureAwait(false);
        }
#if DEBUG
        // Only while an offer waits for its connection. Otherwise it is a path like any other: not there.
        else if (request.Path == MirrorPath
            && listener.Server is { Pictures: { } pictures, CurrentMirroring: { CanBind: true } mirroring })
        {
            var server = listener.Server;
            var (timings, failed, turns) = (server.MirrorTimings, server.MirrorFailed, server.MirrorTurns);
            await AcceptAsync(
                context,
                (socket, remote) => new MirrorSocket(listener, remote, mirroring, pictures, timings)
                {
                    Failed = failed,
                    Turns = turns,
                    EndThread = server.EndPictureThread,
                    Lost = server.PicturesLost,
                    Look = server.LookBeforePicture,
                    SignSaysSeen = server.SignSaysSeen,
                    IsPenBusy = () => server.IsPenBusy,
                }
                    .RunAsync(socket, context.RequestAborted)).ConfigureAwait(false);
        }
#endif
        else
        {
            await ServeAsync(context).ConfigureAwait(false);
        }

        Task RunPenAsync(WebSocket socket, IPAddress remote) =>
            new PageSocket(listener, remote).RunAsync(socket, context.RequestAborted);
    }

    /// <summary>The page runs its own scripts and styles and talks to this listener, and nothing else.</summary>
    private void SetHeaders(IHeaderDictionary headers)
    {
        headers.ContentSecurityPolicy =
            "default-src 'none'; script-src 'self'; style-src 'self'; "
            + $"connect-src ws://{listener.Host}; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "no-store";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
    }

    private async Task AcceptAsync(HttpContext context, Func<WebSocket, IPAddress, Task> run)
    {
        // Another site's script could open this socket from a browser here: only the page's own origin may.
        if (context.Request.Headers.Origin != listener.Origin)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // Kestrel's connections always have one; AdmitAsync has already refused any that didn't.
        var remote = context.Connection.RemoteIpAddress!;
        if (!listener.Remotes.TryOpenSocket(remote))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        try
        {
            await RunSocketAsync(context, remote, run).ConfigureAwait(false);
        }
        finally
        {
            listener.Remotes.SocketClosed(remote);
        }
    }

    private static async Task RunSocketAsync(
        HttpContext context, IPAddress remote, Func<WebSocket, IPAddress, Task> run)
    {
        WebSocket socket;
        try
        {
            // Compression stays off: WebSocketAcceptContext.DangerousEnableCompression is false by default.
            socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // Kestrel refuses the upgrade when MaxConcurrentUpgradedConnections is reached.
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        using (socket)
            await run(socket, remote).ConfigureAwait(false);
    }

    private async Task ServeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var read = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
        if (!read || !files.TryGetValue(context.Request.Path.Value ?? "", out var file))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.ContentType = file.ContentType;
        context.Response.ContentLength = file.Bytes.Length;
        if (HttpMethods.IsGet(method))
            await context.Response.Body.WriteAsync(file.Bytes, context.RequestAborted).ConfigureAwait(false);
    }
}
