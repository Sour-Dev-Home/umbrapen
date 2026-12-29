#if DEBUG
using System.Collections.Frozen;
using Microsoft.AspNetCore.Http;

namespace Umbrapen.Network;

/// <summary>
/// Everything that the listener does for the Safari page, which is a tool for development (ADR 0011). A release is built
/// without this file, so no switch can bring it back (ADR 0020).
/// </summary>
/// <param name="files">Path of a request to the file behind it.</param>
internal sealed class PageAnswers(FrozenDictionary<string, (byte[] Bytes, string ContentType)> files)
{
    /// <summary>The files are read now; later changes to the folder have no effect.</summary>
    /// <exception cref="FileNotFoundException">The folder has no index.html.</exception>
    public static PageAnswers Read(string folder) => new(PageFiles.Read(folder));

    /// <summary>The page runs its own scripts and styles and talks to this listener, and nothing else.</summary>
    public static void SetHeaders(IHeaderDictionary headers, string host)
    {
        headers.ContentSecurityPolicy =
            "default-src 'none'; script-src 'self'; style-src 'self'; "
            + $"connect-src ws://{host}; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
    }

    /// <summary>Answers with a file, or does nothing when there is none.</summary>
    public async Task<bool> TryServeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var read = HttpMethods.IsGet(method) || HttpMethods.IsHead(method);
        if (!read || !files.TryGetValue(context.Request.Path.Value ?? "", out var file))
            return false;

        context.Response.ContentType = file.ContentType;
        context.Response.ContentLength = file.Bytes.Length;
        if (HttpMethods.IsGet(method))
            await context.Response.Body.WriteAsync(file.Bytes, context.RequestAborted).ConfigureAwait(false);
        return true;
    }
}
#endif
