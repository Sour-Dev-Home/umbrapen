using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Umbrapen.Network.Tests;

/// <summary>
/// The one answer for every request that is refused, as a release gives it: a listener without the page. In both kinds of
/// build, because a development build without the page has to give the same.
/// </summary>
public sealed partial class RefusalTests
{
    private const string Upgrade = "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n"
        + "Sec-WebSocket-Key: AAAAAAAAAAAAAAAAAAAAAA==\r\n";

    // More than any refusal needs: each asks on a connection of its own.
    private const int MadeUpPaths = 300;

    private const int Seed = 20261229;

    // What the answer is, letter by letter. It names no program and tells no reason.
    private const string Refusal = "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\nDate: -\r\n"
        + "Cache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; frame-ancestors 'none'\r\n"
        + "X-Frame-Options: DENY\r\nX-Content-Type-Options: nosniff\r\n\r\n";

    [GeneratedRegex("(?<=\r\nDate: )[^\r]*")]
    private static partial Regex Date();

    /// <summary>Every kind of request that a refusal is for. {host} is the listener's own address and port.</summary>
    public static TheoryData<string, string> Refused { get; } = new()
    {
        { "a page", "GET / HTTP/1.1\r\nHost: {host}\r\n\r\n" },
        { "a page, and please stay", "GET / HTTP/1.1\r\nHost: {host}\r\nConnection: keep-alive\r\n\r\n" },
        { "a second request behind the first", "GET / HTTP/1.1\r\nHost: {host}\r\n\r\nGET / HTTP/1.1\r\nHost: {host}\r\n\r\n" },
        { "HEAD", "HEAD / HTTP/1.1\r\nHost: {host}\r\n\r\n" },
        { "HEAD at the pen's path", "HEAD /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\n\r\n" },
        { "OPTIONS", "OPTIONS * HTTP/1.1\r\nHost: {host}\r\n\r\n" },
        { "a question before a request from another site",
            "OPTIONS /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://a.example\r\nAccess-Control-Request-Method: GET\r\n\r\n" },
        { "DELETE", "DELETE /pen HTTP/1.1\r\nHost: {host}\r\n\r\n" },
        { "a method that nobody knows", "UMBRAPEN / HTTP/1.1\r\nHost: {host}\r\n\r\n" },
        { "HTTP/1.0 without a host", "GET / HTTP/1.0\r\n\r\n" },
        { "a name as the host", "GET /pen HTTP/1.1\r\nHost: localhost\r\n\r\n" },
        { "another site's name, as after DNS rebinding", "GET / HTTP/1.1\r\nHost: evil.example\r\n\r\n" },
        { "another site's name at the pen's path", "GET /pen HTTP/1.1\r\nHost: evil.example\r\nOrigin: http://{host}\r\n" + Upgrade + "\r\n" },
        { "a body", "POST / HTTP/1.1\r\nHost: {host}\r\nContent-Length: 3\r\n\r\nabc" },
        { "a body at the pen's path", "POST /pen HTTP/1.1\r\nHost: {host}\r\nContent-Length: 3\r\n\r\nabc" },
        { "a body in pieces", "POST / HTTP/1.1\r\nHost: {host}\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n0\r\n\r\n" },
        { "a body that never comes", "POST / HTTP/1.1\r\nHost: {host}\r\nContent-Length: 3\r\n\r\n" },
        { "a body that it is asked for first",
            "POST / HTTP/1.1\r\nHost: {host}\r\nExpect: 100-continue\r\nContent-Length: 3\r\n\r\n" },
        { "the pen's path without a WebSocket", "GET /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\n\r\n" },
        { "another site's page", "GET /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://evil.example\r\n" + Upgrade + "\r\n" },
        { "no origin", "GET /pen HTTP/1.1\r\nHost: {host}\r\n" + Upgrade + "\r\n" },
        { "an old WebSocket", "GET /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\n"
            + Upgrade.Replace("13", "8", StringComparison.Ordinal) + "\r\n" },
        { "a WebSocket without its key", "GET /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\n"
            + "Connection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\n\r\n" },
        { "another protocol", "GET /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\n"
            + "Connection: Upgrade, HTTP2-Settings\r\nUpgrade: h2c\r\nHTTP2-Settings: AAMAAABkAAQAoAAAAAIAAAAA\r\n\r\n" },
        { "a WebSocket with a body", "GET /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\nContent-Length: 3\r\n"
            + Upgrade + "\r\nabc" },
        { "a WebSocket with another method","POST /pen HTTP/1.1\r\nHost: {host}\r\nOrigin: http://{host}\r\n" + Upgrade + "\r\n" },
    };

    /// <summary>What isn't the pictures' path, also while an offer waits. Before the list that takes it in.</summary>
    internal static string[] NearTheMirrorsPath { get; } =
    [
        "/MIRROR", "/Mirror", "/mirror/", "/mirror/1", "/mirror?", "/mirror?a=1", "//mirror", "/%6Dirror", "/./mirror",
        "/pen/mirror",
    ];

    /// <summary>Paths that a development build knows, or that somebody could take for the pen's.</summary>
    public static TheoryData<string> OtherPaths { get; } =
    [
        "/", "/index.html", "/mirror", "/app.js", "/main.js", "/style.css", "/page/index.html", "/PEN", "/Pen", "/pen/",
        "/pen/1", "/pen?a=1", "//pen", "/%70en", "/./pen", "/a/../pen", "/pen%2F", "/favicon.ico", "/robots.txt",
        .. NearTheMirrorsPath,
    ];

    /// <summary>What Kestrel itself answers, before our code hears of the request.</summary>
    public static TheoryData<string, string, int> KestrelsOwn { get; } = new()
    {
        { "no request at all", "hello\r\n\r\n", 400 },
        { "a line without a version", "GET /\r\n\r\n", 400 },
        { "the start of TLS", "\u0016\u0003\u0001\u0002\0\u0001\0\u0001\r\n", 400 },
        { "a version that doesn't exist", "GET / HTTP/3.0\r\nHost: {host}\r\n\r\n", 505 },
        { "a zero in the path", "GET /pen%00 HTTP/1.1\r\nHost: {host}\r\n\r\n", 400 },
        { "no host", "GET / HTTP/1.1\r\n\r\n", 400 },
        { "two hosts", "GET / HTTP/1.1\r\nHost: {host}\r\nHost: {host}\r\n\r\n", 400 },
        { "a host that can't be one", "GET / HTTP/1.1\r\nHost: a b\r\n\r\n", 400 },
        { "two hosts that differ, one in the line", "GET http://evil.example/ HTTP/1.1\r\nHost: {host}\r\n\r\n", 400 },
        { "a length that is no number", "POST / HTTP/1.1\r\nHost: {host}\r\nContent-Length: a\r\n\r\n", 400 },
        { "a header without a colon", "GET / HTTP/1.1\r\nHost: {host}\r\nabc\r\n\r\n", 400 },
        { "a method with a wrong target", "GET * HTTP/1.1\r\nHost: {host}\r\n\r\n", 405 },
        { "a name and a port as the target", "GET a.example:80 HTTP/1.1\r\nHost: {host}\r\n\r\n", 405 },
        { "a long line", $"GET /{new string('a', 3_000)} HTTP/1.1\r\nHost: {{host}}\r\n\r\n", 414 },
        { "a long header", $"GET / HTTP/1.1\r\nHost: {{host}}\r\nX-A: {new string('a', 9_000)}\r\n\r\n", 431 },
        { "too many headers", $"GET / HTTP/1.1\r\nHost: {{host}}\r\n{string.Concat(Enumerable.Repeat("X-A: 1\r\n", 40))}\r\n", 431 },
        { "headers that never end", "GET / HTTP/1.1\r\nHost: {host}\r\n", 408 },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Every_refusal_is_the_same_empty_404_and_the_end(string what, string request)
    {
        using var listening = new Listening();

        // Returns only once the listener has closed the connection.
        IsRefusal(what, await AskAsync(listening, request));
    }

    [Theory]
    [MemberData(nameof(OtherPaths))]
    public async Task Every_path_but_the_pens_is_refused_the_same_way(string path)
    {
        using var listening = new Listening();

        IsRefusal(path, await AskAsync(listening, Page(path)));
        IsRefusal(path, await AskAsync(listening, Socket(path)));
        // The control: the same request with the pen's path gets in.
        Assert.StartsWith("HTTP/1.1 101 ", (await listening.UpgradeAsync()).Head);
    }

    [Fact]
    public async Task A_few_hundred_made_up_paths_are_refused_the_same_way()
    {
        using var listening = new Listening();
        var random = new Random(Seed);
        for (var i = 0; i < MadeUpPaths; i++)
        {
            var path = "/" + random.GetString("abcdefghijklmnopqrstuvwxyzPEN0123456789-_./~", random.Next(1, 40));

            IsRefusal(path, await AskAsync(listening, i % 2 == 0 ? Page(path) : Socket(path)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_free_WebSocket_is_the_same_refusal(bool isTheAddresssOwnLimit)
    {
        using var listening = new Listening(isTheAddresssOwnLimit
            ? new ListenerLimits { MaxWebSocketsPerAddress = 1 }
            : new ListenerLimits { MaxWebSockets = 1 });
        Assert.StartsWith("HTTP/1.1 101 ", (await listening.UpgradeAsync()).Head);

        IsRefusal("no place", await AskAsync(listening, Socket("/pen")));
    }

    /// <summary>What a stranger learns from an open WebSocket: the standard's own headers.</summary>
    [Fact]
    public async Task The_answer_that_opens_the_pens_WebSocket_says_nothing_else()
    {
        using var listening = new Listening();

        var (_, head) = await listening.UpgradeAsync();

        Assert.Equal(
            ["Connection", "Date", "Sec-WebSocket-Accept", "Upgrade"],
            head.Split("\r\n").Skip(1).Where(line => line != "").Select(line => line.Split(':')[0]).Order());
    }

    /// <summary>The list is in docs/protocol/spec-v0.md §6. None of them has a body or names a program.</summary>
    [Theory]
    [MemberData(nameof(KestrelsOwn))]
    public async Task Kestrels_own_answers_are_known(string what, string request, int status)
    {
        using var listening = new Listening(new ListenerLimits { HeadersTimeout = TimeSpan.FromSeconds(1) });

        var answer = await AskAsync(listening, request);

        Assert.True(answer.StartsWith($"HTTP/1.1 {status} ", StringComparison.Ordinal), $"{what}: {answer.ReplaceLineEndings(" | ")}");
        Assert.EndsWith("\r\n\r\n", answer, StringComparison.Ordinal);
        var names = answer.Split("\r\n").Skip(1).Where(line => line != "").Select(line => line.Split(':')[0]);
        Assert.Equal(["Connection", "Content-Length", "Date"], names.Where(name => name != "Allow").Order());
    }

    /// <summary>The one answer that isn't HTTP/1.1: HTTP/2's own way to say that it isn't spoken here.</summary>
    [Fact]
    public async Task HTTP_2_gets_its_own_goodbye()
    {
        using var listening = new Listening();

        var answer = await AskAsync(listening, "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n");

        // A frame with 8 bytes in it, GOAWAY (7), whose reason is "HTTP_1_1_REQUIRED" (13).
        Assert.Equal([0, 0, 8, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 13], answer.Select(c => (int)c));
    }

    /// <summary>The one end without any answer: a connection on which nothing was ever said.</summary>
    [Fact]
    public async Task A_silent_connection_is_closed_without_a_word()
    {
        using var listening = new Listening(new ListenerLimits { KeepAliveTimeout = TimeSpan.FromSeconds(1) });

        Assert.Equal("", await AskAsync(listening, ""));

        Assert.Equal(TimeSpan.FromSeconds(10), new ListenerLimits().KeepAliveTimeout);
    }

    /// <summary>Nobody waits for a body that a refused request promises.</summary>
    [Fact]
    public async Task A_refusal_does_not_wait_for_the_rest()
    {
        using var listening = new Listening();
        var took = Stopwatch.StartNew();

        await AskAsync(listening, "POST / HTTP/1.1\r\nHost: {host}\r\nContent-Length: 1000\r\n\r\n");

        // Kestrel's own patience with a slow body begins at 5 s.
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(4), $"{took.Elapsed}");
    }

    /// <summary>
    /// The right request for a WebSocket at this path gets the same bytes as one for a path that never existed. For
    /// <see cref="MirrorSocketTests"/>, which knows when the pictures' path isn't there.
    /// </summary>
    /// <param name="when">Named when it fails.</param>
    /// <param name="listening">The listener.</param>
    /// <param name="path">The path.</param>
    /// <param name="from">The address to ask from, the iPad's by default.</param>
    internal static async Task IsLikeAMadeUpPathAsync(
        string when, Listening listening, string path = "/mirror", IPAddress? from = null)
    {
        IsRefusal($"{when}, {path}", await AskAsync(listening, Socket(path), from));
        IsRefusal($"{when}, a made-up path", await AskAsync(listening, Socket("/a-made-up-path"), from));
    }

    /// <summary>The same for a request that was written by hand. {host} is the listener's own address and port.</summary>
    internal static async Task IsRefusedAsync(string what, Listening listening, string request) =>
        IsRefusal(what, await AskAsync(listening, request));

    /// <summary>What a listener that refused said on this connection.</summary>
    internal static void IsRefusal(string what, string answer) =>
        Assert.True(Date().Replace(answer, "-") == Refusal, $"{what}: {answer.ReplaceLineEndings(" | ")}");

    internal static string Socket(string path) =>
        $"GET {path} HTTP/1.1\r\nHost: {{host}}\r\nOrigin: http://{{host}}\r\n{Upgrade}\r\n";

    private static string Page(string path) => $"GET {path} HTTP/1.1\r\nHost: {{host}}\r\n\r\n";

    /// <summary>All that comes back until the listener closes the connection.</summary>
    private static Task<string> AskAsync(Listening listening, string request, IPAddress? from = null) =>
        listening.ExchangeAsync(
            request.Replace("{host}", listening.Listener.Host, StringComparison.Ordinal), from);
}
