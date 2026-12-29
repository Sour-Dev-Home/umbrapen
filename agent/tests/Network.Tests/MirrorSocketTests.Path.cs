using System.Net;
using System.Text;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>
/// When <c>/mirror</c> is there, and for whom (docs/release-listener-plan.md, "The second path, /mirror"). In every other
/// case it gives the same bytes as a path that never existed, in both kinds of build.
/// </summary>
public sealed partial class MirrorSocketTests
{
    /// <summary>On the PC's network, and not the iPad.</summary>
    private static readonly IPAddress _stranger = IPAddress.Parse("127.0.0.3");

    private static readonly IPAddress _iPadsNext = IPAddress.Parse("127.0.0.4");

    // So long that only an end can close a connection in these tests.
    private static readonly ListenerLimits _patient =
        new() { ProofTimeout = TimeSpan.FromMinutes(5), IdleTimeout = TimeSpan.FromMinutes(5) };

    [Fact]
    public async Task Without_an_offer_the_path_is_like_one_that_never_existed()
    {
        using var listening = new Listening();
        await RefusalTests.IsLikeAMadeUpPathAsync("nothing turned mirroring on", listening);
        var made = 0;
        listening.Server.EnableMirroring(
            _ =>
            {
                Interlocked.Increment(ref made);
                return new FakePictures();
            },
            () => listening.World.Reach, signSaysSeen: null);
        for (var i = 0; i < 20; i++)
            listening.Server.Tick();
        await RefusalTests.IsLikeAMadeUpPathAsync("no iPad is there", listening);
        var (pen, client) = await listening.ActivateAsync();
        await RefusalTests.IsLikeAMadeUpPathAsync("an iPad is connected", listening);

        // Nothing that an iPad can say makes an offer.
        foreach (var kind in Enum.GetValues<MirrorSignalKind>())
            await SayAsync(seq => new Message.MirrorSignal(seq, (ulong)listening.World.NowMicros, kind));
        await SayAsync(seq => new Message.MirrorOffer(seq, 1, new byte[32], new byte[32]));
        await SayAsync(seq => new Message.PictureShown(seq, 0));
        await SayAsync(seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0xFFFF, 1024, 768));
        await listening.DrawAsync(pen, client);
        await RefusalTests.IsLikeAMadeUpPathAsync("the iPad said all that it can", listening);

        var question = listening.Server.AskToMirror();
        Assert.NotNull(question);
        await RefusalTests.IsLikeAMadeUpPathAsync("the question is open", listening);
        Assert.False(listening.Server.AnswerMirroring(question, show: false));
        await RefusalTests.IsLikeAMadeUpPathAsync("the answer was no", listening);
        Assert.Equal(0, made);

        Task SayAsync(Func<uint, Message> create) => Listening.SendAsync(pen, client.Seal(create));
    }

    [Fact]
    public async Task While_an_offer_waits_only_the_right_request_gets_further()
    {
        const string Get = "GET /mirror HTTP/1.1\r\nHost: {host}\r\n";
        const string Origin = "Origin: http://{host}\r\n";
        using var mirror = await Mirror.StartAsync();
        var right = RefusalTests.Socket("/mirror");

        foreach (var path in RefusalTests.NearTheMirrorsPath)
            await RefusalTests.IsLikeAMadeUpPathAsync("while an offer waits", mirror.Listening, path);
        foreach (var (what, request) in new[]
        {
            ("a page", Get + "\r\n"),
            ("no WebSocket", Get + Origin + "\r\n"),
            ("another site's page", right.Replace("Origin: http://{host}", "Origin: http://evil.example", StringComparison.Ordinal)),
            ("no origin", right.Replace(Origin, "", StringComparison.Ordinal)),
            ("another host", right.Replace("Host: {host}", "Host: evil.example", StringComparison.Ordinal)),
            ("another method", right.Replace("GET", "POST", StringComparison.Ordinal)),
            ("a body", right.Replace(Origin, Origin + "Content-Length: 3\r\n", StringComparison.Ordinal) + "abc"),
            ("an old WebSocket", right.Replace("Version: 13", "Version: 8", StringComparison.Ordinal)),
        })
        {
            Assert.NotEqual(right, request);
            await RefusalTests.IsRefusedAsync(what, mirror.Listening, request);
        }

        Assert.True(mirror.Mirroring.CanBind);
        await SeesPicturesAsync(mirror);
    }

    [Fact]
    public async Task Once_it_is_taken_the_path_is_gone_for_everybody()
    {
        using var mirror = await Mirror.StartAsync();
        await SeesPicturesAsync(mirror);

        await RefusalTests.IsLikeAMadeUpPathAsync("while pictures run", mirror.Listening);
        await RefusalTests.IsLikeAMadeUpPathAsync("while pictures run", mirror.Listening, from: _stranger);

        await mirror.AnswerAsync();
        mirror.Later(20);
        Assert.Equal(1, (await mirror.ReceiveAsync())[0]);
    }

    public static TheoryData<string, string> EndsAndStates
    {
        get
        {
            var all = new TheoryData<string, string>();
            foreach (var end in (string[])[
                "stop", "pause", "a new code", "a lock", "a sleep", "a wake", "the iPad is removed", "the program quits",
                "the port closes for it", "another monitor", "the iPad's stop", "the iPad's goodbye", "the pen's connection is lost"])
            {
                foreach (var state in (string[])["offered", "open", "taken"])
                    all.Add(end, state);
            }

            return all;
        }
    }

    [Theory]
    [MemberData(nameof(EndsAndStates))]
    public async Task After_every_end_the_path_is_gone_and_its_connection_closed(string end, string state)
    {
        using var mirror = await Mirror.StartAsync(_patient);
        if (state == "open")
            await mirror.OpenSocketAsync(); // It has said nothing yet.
        if (state == "taken")
            await SeesPicturesAsync(mirror);

        await EndAsync(mirror, end);

        await Listening.Eventually(() => mirror.Mirroring.IsEnded);
        await RefusalTests.IsLikeAMadeUpPathAsync(end, mirror.Listening);
        await RefusalTests.IsLikeAMadeUpPathAsync(end, mirror.Listening, from: _stranger);
        if (state != "offered")
            await mirror.ClosedAsync();
    }

    private static Task EndAsync(Mirror mirror, string end)
    {
        var (server, world) = (mirror.Listening.Server, mirror.Listening.World);
        switch (end)
        {
            case "stop":
                server.StopPictures();
                break;
            case "pause":
                server.Pause();
                break;
            case "a new code":
                _ = server.ShowPairingCode();
                break;
            case "a lock":
                server.SessionChanged();
                break;
            case "a sleep":
                server.Suspending();
                break;
            case "a wake":
                server.Resumed();
                break;
            case "the iPad is removed":
                server.Removing(Listening.Id);
                world.Devices.Clear();
                server.Remove(Listening.Id);
                break;
            case "the program quits":
                server.Dispose();
                break;
            case "the port closes for it":
                server.Disconnect(ByeReason.Finished);
                break;
            case "another monitor":
                world.Reach = null;
                server.ScreenChanged();
                break;
            case "the iPad's stop":
                return mirror.SayAsync(seq => new Message.MirrorSignal(
                    seq, (ulong)world.NowMicros, MirrorSignalKind.Stop));
            case "the iPad's goodbye":
                return mirror.SayAsync(seq => new Message.Bye(seq, 0));
            default:
                mirror.LosePen();
                mirror.Later(3_100);
                break;
        }

        return Task.CompletedTask;
    }

    [Fact]
    public async Task An_offer_that_nobody_took_is_gone_after_its_time()
    {
        using var mirror = await Mirror.StartAsync(_patient);
        await mirror.OpenSocketAsync();
        for (var second = 0; second < 10; second++)
            await mirror.BeatAsync(1_000);
        Assert.True(mirror.Mirroring.CanBind);

        await mirror.BeatAsync(100);

        await RefusalTests.IsLikeAMadeUpPathAsync("after 10 s", mirror.Listening);
        await mirror.ClosedAsync();
    }

    [Fact]
    public async Task An_offer_from_before_a_sleep_is_gone_before_any_tick_has_noticed()
    {
        using var mirror = await Mirror.StartAsync();

        mirror.Listening.World.NowMicros += 1_001 * Ms;

        await RefusalTests.IsLikeAMadeUpPathAsync("the ticks stopped", mirror.Listening);
    }

    [Fact]
    public async Task After_a_lost_connection_only_a_new_offer_brings_the_path_back_and_only_for_the_iPad()
    {
        using var mirror = await Mirror.StartAsync();
        await SeesPicturesAsync(mirror);
        await mirror.AnswerAsync();
        await Listening.Eventually(() => mirror.Mirroring.Agreement.HasShown);

        mirror.Socket.Abort();

        await Listening.Eventually(() => mirror.Mirroring.IsEnded);
        await RefusalTests.IsLikeAMadeUpPathAsync("the pictures' connection was lost", mirror.Listening);
        // The next offer waits for the lost connection's place, which is given back in real time.
        await Listening.Eventually(() => !mirror.Mirroring.HoldsPlace);
        mirror.Later(1_000);
        Assert.True(mirror.Listening.Server.CurrentMirroring!.CanBind);
        await RefusalTests.IsLikeAMadeUpPathAsync("a new offer waits", mirror.Listening, from: _stranger);
        Assert.StartsWith("HTTP/1.1 101 ", (await mirror.Listening.UpgradeAsync(path: "/mirror")).Head);
    }

    [Fact]
    public async Task Another_address_is_refused_while_an_offer_waits_and_uses_nothing_up()
    {
        // A place for the pen, one for the pictures and none to spare.
        using var mirror = await Mirror.StartAsync(new ListenerLimits { MaxWebSockets = 2, MaxWebSocketsPerAddress = 2 });

        for (var i = 0; i < 50; i++)
            await RefusalTests.IsLikeAMadeUpPathAsync("while an offer waits", mirror.Listening, from: _stranger);

        Assert.True(mirror.Mirroring.CanBind);
        await SeesPicturesAsync(mirror);
    }

    [Fact]
    public async Task The_address_is_the_one_of_the_sessions_last_valid_packet_also_after_it_changed()
    {
        using var mirror = await Mirror.StartAsync();
        var listening = mirror.Listening;

        var said = await mirror.MoveAsync(_iPadsNext);

        await RefusalTests.IsLikeAMadeUpPathAsync("the iPad's old address", listening);
        // A stranger who repeats the iPad's packet, or alters it, isn't the iPad.
        var stranger = await listening.OpenAsync(_stranger);
        foreach (var packet in new[] { said, [.. said[..^1], (byte)(said[^1] ^ 1)] })
        {
            var dropped = listening.Server.DroppedPackets;
            await Listening.SendAsync(stranger, packet);
            await Listening.Eventually(() => listening.Server.DroppedPackets > dropped);
        }

        await RefusalTests.IsLikeAMadeUpPathAsync("a stranger's packet", listening, from: _stranger);
        Assert.True(mirror.Mirroring.CanBind);
        await mirror.OpenSocketAsync(from: _iPadsNext);
        await mirror.AnswerAsync();
        Assert.Equal(1, (await mirror.ReceiveAsync())[0]);
    }

    [Fact]
    public async Task Nobody_from_another_network_and_nothing_on_the_PC_itself_gets_an_answer()
    {
        using var mirror = await Mirror.StartAsync();
        var request = RefusalTests.Socket("/mirror")
            .Replace("{host}", mirror.Listening.Listener.Host, StringComparison.Ordinal);

        Assert.Equal("", await mirror.Listening.ExchangeAsync(request, Listening.Outsider));
        Assert.Equal("", await mirror.Listening.ExchangeAsync(request, mirror.Listening.Address));

        Assert.Equal(2, mirror.Listening.Listener.TurnedAway);
        await SeesPicturesAsync(mirror);
    }

    /// <summary>
    /// While Windows takes too long to say whether the port may be open, nobody new is accepted. Somebody who was accepted
    /// before that gets no picture either.
    /// </summary>
    [Fact]
    public async Task While_nobody_looks_after_the_port_the_path_is_gone_also_on_an_older_connection()
    {
        var (isWatched, asked) = (true, 0);
        using var mirror = await Mirror.StartAsync(isWatched: () =>
        {
            Interlocked.Increment(ref asked);
            return Volatile.Read(ref isWatched);
        });
        var before = Volatile.Read(ref asked);
        using var older = await mirror.Listening.ConnectAsync();
        // Accepted, and it has said nothing.
        await Listening.Eventually(() => Volatile.Read(ref asked) > before);
        Volatile.Write(ref isWatched, false);

        var request = RefusalTests.Socket("/mirror")
            .Replace("{host}", mirror.Listening.Listener.Host, StringComparison.Ordinal);
        await older.GetStream().WriteAsync(Encoding.ASCII.GetBytes(request), Listening.Patience());

        RefusalTests.IsRefusal("nobody looks", await Listening.ReadToEndAsync(older));
        Assert.Equal("", await mirror.Listening.ExchangeAsync(request));
        Volatile.Write(ref isWatched, true);
        await SeesPicturesAsync(mirror);
    }

    [Fact]
    public async Task While_nobody_looks_after_the_port_no_open_connection_takes_the_offer()
    {
        var isWatched = true;
        using var mirror = await Mirror.StartAsync(isWatched: () => Volatile.Read(ref isWatched));
        await mirror.OpenSocketAsync();
        Volatile.Write(ref isWatched, false);

        await mirror.AnswerAsync();

        await mirror.ClosedAsync();
        Assert.True(mirror.Mirroring.CanBind);
        Assert.Equal(0, mirror.Pictures.Opened);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_a_free_place_it_is_the_same_refusal(bool isTheAddresssOwnLimit)
    {
        // The pen has the only one.
        using var mirror = await Mirror.StartAsync(isTheAddresssOwnLimit
            ? new ListenerLimits { MaxWebSocketsPerAddress = 1 }
            : new ListenerLimits { MaxWebSockets = 1 });

        await RefusalTests.IsLikeAMadeUpPathAsync("no place", mirror.Listening);

        Assert.True(mirror.Mirroring.CanBind);
    }

    private static async Task SeesPicturesAsync(Mirror mirror)
    {
        await mirror.OpenAsync();
        Assert.Equal(1, (await mirror.ReceiveAsync())[0]);
    }
}
