#if DEBUG
using System.Globalization;

namespace Umbrapen.Network.Tests;

/// <summary>
/// The page for Safari, which only a development build serves (ADR 0011), and the reasons that its listener gives when it
/// refuses. <see cref="RequestTests"/> has what a release answers.
/// </summary>
public sealed class PageRequestTests : IDisposable
{
    private readonly MadeUpPage _page = new();
    private readonly Listening _listening;

    public PageRequestTests() => _listening = new Listening(page: _page.Read());

    private static int Status(string response) =>
        response.Length < 12 ? 0 : int.Parse(response.AsSpan(9, 3), CultureInfo.InvariantCulture);

    public void Dispose()
    {
        _listening.Dispose();
        _page.Dispose();
    }

    [Theory]
    [InlineData("/", "text/html; charset=utf-8", "the page")]
    [InlineData("/index.html", "text/html; charset=utf-8", "the page")]
    [InlineData("/assets/app.js", "text/javascript; charset=utf-8", "// script")]
    [InlineData("/assets/app.css", "text/css; charset=utf-8", "body{}")]
    public async Task The_page_is_served_with_headers_that_shut_everything_else_out(
        string path, string type, string content)
    {
        var response = await _listening.GetAsync(path);

        Assert.Equal(200, Status(response));
        Assert.Contains(content, response);
        Assert.Contains($"Content-Type: {type}\r\n", response);
        Assert.Contains(
            "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; "
            + $"connect-src ws://{_listening.Listener.Host}; base-uri 'none'; form-action 'none'; "
            + "frame-ancestors 'none'\r\n",
            response);
        Assert.Contains("X-Frame-Options: DENY\r\n", response);
        Assert.Contains("X-Content-Type-Options: nosniff\r\n", response);
        Assert.Contains("Cache-Control: no-store\r\n", response);
        Assert.Contains("Referrer-Policy: no-referrer\r\n", response);
        Assert.Contains("Cross-Origin-Resource-Policy: same-origin\r\n", response);
        Assert.DoesNotContain("Server:", response);
        Assert.DoesNotContain("Access-Control", response);
    }

    [Theory]
    [InlineData("/assets/app.js.map")]
    [InlineData("/outside.html")]
    [InlineData("/../outside.html")]
    [InlineData("/assets/..%2f..%2foutside.html")]
    [InlineData("/%2e%2e/outside.html")]
    [InlineData("/assets/..\\..\\outside.html")]
    [InlineData("/assets/")]
    [InlineData("/later.html")]
    public async Task Nothing_but_the_files_read_at_the_start_is_served(string path)
    {
        await File.WriteAllTextAsync(Path.Combine(_page.Folder, "later.html"), "added later", Listening.Patience());

        var response = await _listening.GetAsync(path);

        Assert.Equal(404, Status(response));
        Assert.DoesNotContain("outside the folder", response);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Only_reading_is_allowed(string method)
    {
        var response = await _listening.ExchangeAsync(
            $"{method} / HTTP/1.1\r\nHost: {_listening.Listener.Host}\r\nConnection: close\r\n\r\n");

        Assert.Equal(404, Status(response));
    }

    [Theory]
    [InlineData("localhost:{port}")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:1")]
    [InlineData("evil.example:{port}")]
    [InlineData("127.0.0.1.evil.example:{port}")]
    public async Task Another_host_name_is_refused(string host)
    {
        host = host.Replace("{port}", $"{_listening.Listener.Port}", StringComparison.Ordinal);

        var file = await _listening.GetAsync("/", host);
        var socket = await _listening.UpgradeAsync(host, _listening.Listener.Origin);

        Assert.Equal(403, Status(file));
        Assert.DoesNotContain("the page", file);
        Assert.Equal(403, Status(socket.Head));
    }

    [Fact]
    public async Task Another_origin_is_refused_and_the_pages_own_opens_the_socket()
    {
        Assert.Equal(403, Status((await _listening.UpgradeAsync(origin: "http://evil.example")).Head));
        Assert.Equal(101, Status((await _listening.UpgradeAsync()).Head));
    }

    [Fact]
    public async Task What_is_no_WebSocket_is_told_so() =>
        Assert.Equal(400, Status(await _listening.GetAsync("/pen", extra: $"Origin: {_listening.Listener.Origin}\r\n")));

    [Theory]
    [InlineData("Content-Length: 5\r\n", "hello")]
    [InlineData("Transfer-Encoding: chunked\r\n", "5\r\nhello\r\n0\r\n\r\n")]
    public async Task A_request_body_is_refused(string header, string body)
    {
        var response = await _listening.ExchangeAsync(
            $"GET / HTTP/1.1\r\nHost: {_listening.Listener.Host}\r\n{header}\r\n{body}");

        Assert.Equal(400, Status(response));
        Assert.DoesNotContain("the page", response);
    }

    [Theory]
    [InlineData(1, 4)] // Kestrel's own limit.
    [InlineData(8, 1)] // Ours, for each address.
    public async Task Without_a_free_place_the_page_is_told_so(int inAll, int perAddress)
    {
        using var listening = new Listening(
            new ListenerLimits { MaxWebSockets = inAll, MaxWebSocketsPerAddress = perAddress }, page: _page.Read());

        Assert.Equal(101, Status((await listening.UpgradeAsync()).Head));
        Assert.Equal(503, Status((await listening.UpgradeAsync()).Head));
    }

    [Fact]
    public void A_folder_without_a_page_is_an_error() =>
        Assert.Throws<FileNotFoundException>(() => PageAnswers.Read(Path.Combine(_page.Folder, "assets")));
}
#endif
