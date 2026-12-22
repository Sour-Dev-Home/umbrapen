using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Umbrapen.Network.Tests;

/// <summary>What the listener answers over plain HTTP, and who it answers.</summary>
public sealed class PageRequestTests
{
    private static int Status(string response) => response.Length < 12 ? 0 : int.Parse(response.AsSpan(9, 3), CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("/", "text/html; charset=utf-8", "the page")]
    [InlineData("/index.html", "text/html; charset=utf-8", "the page")]
    [InlineData("/assets/app.js", "text/javascript; charset=utf-8", "// script")]
    [InlineData("/assets/app.css", "text/css; charset=utf-8", "body{}")]
    public async Task The_page_is_served_with_headers_that_shut_everything_else_out(
        string path, string type, string content)
    {
        using var listening = new Listening();

        var response = await listening.GetAsync(path);

        Assert.Equal(200, Status(response));
        Assert.Contains(content, response);
        Assert.Contains($"Content-Type: {type}\r\n", response);
        Assert.Contains(
            "Content-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self'; "
            + $"connect-src ws://{listening.Listener.Host}; base-uri 'none'; form-action 'none'; "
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
        using var listening = new Listening();
        File.WriteAllText(Path.Combine(listening.PageFolder, "later.html"), "added later");

        var response = await listening.GetAsync(path);

        Assert.Equal(404, Status(response));
        Assert.DoesNotContain("outside the folder", response);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Only_reading_is_allowed(string method)
    {
        using var listening = new Listening();

        var response = await listening.ExchangeAsync(
            $"{method} / HTTP/1.1\r\nHost: {listening.Listener.Host}\r\nConnection: close\r\n\r\n");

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
        using var listening = new Listening();
        host = host.Replace("{port}", $"{listening.Listener.Port}", StringComparison.Ordinal);

        var file = await listening.GetAsync("/", host);
        var socket = await listening.UpgradeAsync(host, listening.Listener.Origin);

        Assert.Equal(403, Status(file));
        Assert.DoesNotContain("the page", file);
        Assert.Equal(403, Status(socket.Head));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("http://evil.example")]
    [InlineData("http://localhost:{port}")]
    [InlineData("https://127.0.0.1:{port}")]
    [InlineData("http://127.0.0.1:{port}/")]
    public async Task Only_the_pages_own_origin_opens_the_socket(string origin)
    {
        using var listening = new Listening();

        var refused = await listening.UpgradeAsync(
            origin: origin.Replace("{port}", $"{listening.Listener.Port}", StringComparison.Ordinal));
        var accepted = await listening.UpgradeAsync();

        Assert.Equal(403, Status(refused.Head));
        Assert.Equal(101, Status(accepted.Head));
    }

    [Fact]
    public async Task Compression_is_never_agreed_on()
    {
        using var listening = new Listening();

        var (_, head) = await listening.UpgradeAsync(
            extra: "Sec-WebSocket-Extensions: permessage-deflate; client_max_window_bits\r\n");

        Assert.Equal(101, Status(head));
        Assert.DoesNotContain("Sec-WebSocket-Extensions", head, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Content-Length: 5\r\n", "hello")]
    [InlineData("Transfer-Encoding: chunked\r\n", "5\r\nhello\r\n0\r\n\r\n")]
    public async Task A_request_body_is_refused(string header, string body)
    {
        using var listening = new Listening();

        var response = await listening.ExchangeAsync(
            $"GET / HTTP/1.1\r\nHost: {listening.Listener.Host}\r\n{header}\r\n{body}");

        Assert.Equal(400, Status(response));
        Assert.DoesNotContain("the page", response);
    }

    [Fact]
    public async Task Large_headers_are_refused()
    {
        using var listening = new Listening();

        var response = await listening.GetAsync("/", extra: $"X-Filler: {new string('a', 9000)}\r\n");

        Assert.Equal(431, Status(response));
    }

    [Fact]
    public async Task A_client_that_never_finishes_its_headers_is_cut_off()
    {
        using var listening = new Listening(new ListenerLimits { HeadersTimeout = TimeSpan.FromSeconds(1) });

        // Returns only when the listener closes the connection. Kestrel's own default is 30 s.
        var took = Stopwatch.StartNew();
        var response = await listening.ExchangeAsync("GET / HTTP/1.1\r\nHost: ");

        Assert.True(took.Elapsed < TimeSpan.FromSeconds(20), $"Cut off after {took.Elapsed}");
        Assert.DoesNotContain("the page", response);
    }

    [Fact]
    public async Task Connections_are_limited()
    {
        using var listening = new Listening(new ListenerLimits { MaxConnections = 2 });
        for (var i = 0; i < 2; i++)
        {
            var tcp = await listening.ConnectAsync();
            await tcp.GetStream().WriteAsync(
                Encoding.ASCII.GetBytes($"GET / HTTP/1.1\r\nHost: {listening.Listener.Host}\r\n\r\n"),
                Listening.Patience());
            Assert.True(await tcp.GetStream().ReadAsync(new byte[4096], Listening.Patience()) > 0);
        }

        var response = await listening.GetAsync("/");

        Assert.Equal("", response);
    }

    [Fact]
    public async Task WebSockets_are_limited()
    {
        using var listening = new Listening(new ListenerLimits { MaxWebSockets = 1 });

        var first = await listening.UpgradeAsync();
        var second = await listening.UpgradeAsync();

        Assert.Equal(101, Status(first.Head));
        Assert.Equal(503, Status(second.Head));
    }

    [Fact]
    public async Task A_sender_outside_the_subnet_is_dropped_before_it_has_said_anything()
    {
        // Both timeouts are longer than the test's patience, so that neither can be what closes the connection.
        var never = TimeSpan.FromMinutes(1);
        using var listening = new Listening(
            new ListenerLimits { HeadersTimeout = never, KeepAliveTimeout = never },
            new LocalSubnet([(IPAddress.Parse("192.0.2.1"), 24)]));
        using var tcp = await listening.ConnectAsync();

        // Nothing is sent: the connection closes without a request.
        var response = await Listening.ReadToEndAsync(tcp);

        Assert.Equal("", response);
    }

    [Theory]
    [InlineData("192.168.1.10", 8080, "192.168.1.10:8080")]
    [InlineData("192.168.1.10", 80, "192.168.1.10")]
    [InlineData("::1", 80, "[::1]")]
    public void The_host_header_is_the_one_a_browser_sends(string address, int port, string expected) =>
        Assert.Equal(expected, PageListener.HostHeader(IPAddress.Parse(address), port));

    [Fact]
    public async Task The_ipv6_loopback_address_works_too()
    {
        using var listening = new Listening(address: IPAddress.IPv6Loopback);

        var response = await listening.GetAsync("/");

        Assert.Equal($"[::1]:{listening.Listener.Port}", listening.Listener.Host);
        Assert.Equal(200, Status(response));
    }

    [Fact]
    public void A_folder_without_a_page_is_an_error()
    {
        using var listening = new Listening();
        var subnet = new LocalSubnet([]);

        Assert.Throws<FileNotFoundException>(() => PageListener.Start(
            IPAddress.Loopback, 0, subnet, Path.Combine(listening.PageFolder, "assets"), listening.Server,
            listening.World));
    }

    /// <summary>The check alone: nothing here may try to listen on these.</summary>
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::", false)]
    [InlineData("::%3", false)]
    [InlineData("::ffff:0.0.0.0", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("ff02::1", false)]
    public void It_listens_on_one_address_and_never_on_all_of_them(string address, bool allowed) =>
        Assert.Equal(allowed, PageListener.IsOneAddress(IPAddress.Parse(address)));

    [Fact]
    public async Task Nothing_in_the_environment_moves_or_adds_a_port()
    {
        // Held for the whole test: a listener that went there would fail to start, and no parallel test can take it.
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var port = ((IPEndPoint)other.LocalEndpoint).Port;
        var variables = new Dictionary<string, string>
        {
            ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}",
            ["DOTNET_URLS"] = $"http://127.0.0.1:{port}",
            ["ASPNETCORE_HTTP_PORTS"] = $"{port}",
            ["Kestrel__Endpoints__Other__Url"] = $"http://127.0.0.1:{port}",
            ["ASPNETCORE_Kestrel__Limits__MaxRequestHeadersTotalSize"] = "100000",
        };
        try
        {
            foreach (var (name, value) in variables)
                Environment.SetEnvironmentVariable(name, value);
            using var listening = new Listening();

            Assert.NotEqual(port, listening.Listener.Port);
            Assert.Equal(200, Status(await listening.GetAsync("/")));
            Assert.Equal(431, Status(await listening.GetAsync("/", extra: $"X-A: {new string('a', 9000)}\r\n")));
        }
        finally
        {
            foreach (var name in variables.Keys)
                Environment.SetEnvironmentVariable(name, null);
        }
    }
}
