using System.Net;
using System.Net.WebSockets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Umbrapen.Network;

/// <summary>
/// Answers one HTTP request: the pen's WebSocket, the pictures' one while an offer waits for this sender, or a refusal. In a
/// development build also the page, when it was given.
/// </summary>
internal sealed class PenRequests(
    PenListener listener
#if DEBUG
    , PageAnswers? page
#endif
    )
{
    public const string SocketPath = "/pen"; // The path that the app and the page ask for.
    public const string MirrorPath = "/mirror"; // The second one, for pictures (ADR 0016).

    public async Task HandleAsync(HttpContext context)
    {
        await AnswerAsync(context).ConfigureAwait(false);
#if DEBUG
        // Whoever works on the page is told the reason.
        if (page is not null)
            return;
#endif
        // Whatever didn't become a WebSocket.
        if (!context.Response.HasStarted)
            Refuse(context.Response);
    }

    private async Task AnswerAsync(HttpContext context)
    {
        var request = context.Request;
        // Letter by letter as it was sent: "/PEN", "/%70en" and "/pen?" are other paths.
        var target = context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget;
#if DEBUG
        if (page is not null)
        {
            SetHeaders(context.Response.Headers);
            PageAnswers.SetHeaders(context.Response.Headers, listener.Host);
        }
#endif

        // Exactly this address: a name that was made to point here (DNS rebinding) is refused.
        if (request.Headers.Host != listener.Host)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
        }
        else if (context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody != false)
        {
            context.Response.Headers.Connection = "close";
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
        }
        else if (target == SocketPath)
        {
            await AcceptAsync(context, RunPenAsync).ConfigureAwait(false);
        }
        // Only while an offer waits for its connection, and only for the iPad's address. Otherwise it is a path like any
        // other: not there. The connection can be older than the last look that ends an access, so that is asked again. All
        // of it comes before a place is taken.
        else if (target == MirrorPath && listener.IsWatched()
            && listener.Server is { Pictures: { } pictures } server
            && server.OfferFor(context.Connection.RemoteIpAddress!) is { } mirroring)
        {
            MirrorSocket? connection = null;
            try
            {
                await AcceptAsync(
                    context,
                    (socket, remote) => (connection = new MirrorSocket(listener, remote, mirroring, pictures)
                    {
                        Failed = server.MirrorFailed,
                        Turns = server.MirrorTurns,
                        EndThread = server.EndPictureThread,
                        Lost = server.PicturesLost,
                        HasMonitorChanged = server.IsAnother,
                        Look = server.LookBeforePicture,
                        SignSaysSeen = server.SignSaysSeen,
                        IsPenBusy = () => server.IsPenBusy,
                    })
                        .RunAsync(socket, context.RequestAborted)).ConfigureAwait(false);
            }
            finally
            {
                // Only here does its address have the place back. The next offer waits for this.
                if (connection is not null)
                    mirroring.PlaceIsBack(connection);
            }
        }
#if DEBUG
        else if (page is not null && await page.TryServeAsync(context).ConfigureAwait(false))
        {
            // The page's own file.
        }
#endif
        else
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }

        Task RunPenAsync(WebSocket socket, IPAddress remote) =>
            new PenSocket(listener, remote).RunAsync(socket, context.RequestAborted);
    }

    /// <summary>For a browser: it loads nothing, shows nothing in a frame and keeps nothing.</summary>
    private static void SetHeaders(IHeaderDictionary headers)
    {
        headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers.CacheControl = "no-store";
    }

    /// <summary>The same empty 404 for every reason, and the end of the connection.</summary>
    private static void Refuse(HttpResponse response)
    {
        // An upgrade that failed at the last moment has already set some.
        response.Headers.Clear();
        response.StatusCode = StatusCodes.Status404NotFound;
        // Said here, because Kestrel leaves it out of an answer to HEAD.
        response.ContentLength = 0;
        response.Headers.Connection = "close";
        SetHeaders(response.Headers);
    }

    private async Task AcceptAsync(HttpContext context, Func<WebSocket, IPAddress, Task> run)
    {
        // Another site's script could open this socket from a browser here: only the listener's own origin may, which
        // no page has that a release serves, because it serves none.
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

        // Kestrel's connections always have one; the accept has already refused any that didn't.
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
}
