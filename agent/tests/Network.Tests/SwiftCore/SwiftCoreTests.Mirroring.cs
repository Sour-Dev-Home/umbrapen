using System.Net;
using System.Net.WebSockets;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>Mirroring (ADR 0016) with the Swift core on the iPad's side. The code of a release runs these too.</summary>
public sealed partial class SwiftCoreTests
{
    /// <summary>The whole way: the yes, the offer, <c>/mirror</c> on the agent's real listener, and the pictures.</summary>
    [Theory(Explicit = true)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pictures_come_through_the_listener_until_an_end_closes_the_connection(bool endsOnIPad)
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync(ofRelease: true);
        await both.IsRefusedAsync("before the yes");
        await both.AgreeToMirrorAsync(Jpeg);
        await both.IsRefusedAsync("for somebody else", from: IPAddress.Parse("127.0.0.3"));

        using var pictures = await both.ConnectPicturesAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("picture 1 64 48 26", await both.SeePictureAsync(pictures));
            await both.PassAsync(50);
        }

        Assert.True(both.Server.CurrentMirroring!.Agreement.HasShown);
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, Assert.Single(both.Pen.Strokes));

        if (endsOnIPad)
            Assert.Equal("signalled true", (await both.TellAsync("stopMirroring")).Single());
        else
            both.Server.StopPictures();

        await ReadToTheEndAsync(pictures);
        await both.PassAsync(3_000);
        Assert.False(both.Server.IsMirroring);
        // The closed connection is what tells the app. No new offer follows.
        Assert.Single(both.MirrorNotices);
        await both.IsRefusedAsync("after the end");
    }

    /// <summary>Whatever was on its way, and then the close.</summary>
    private static async Task ReadToTheEndAsync(ClientWebSocket socket)
    {
        var buffer = new byte[2_000];
        try
        {
            while ((await socket.ReceiveAsync(buffer.AsMemory(), Listening.Patience())).MessageType
                != WebSocketMessageType.Close)
            {
            }
        }
        catch (WebSocketException)
        {
            // Closed without a goodbye.
        }
    }

    [Fact(Explicit = true)]
    public async Task A_touch_ends_the_pause_of_mirroring()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        both.ShowPicture();
        // Longer steps than elsewhere, for ten minutes. The server takes up to a second for a sleep.
        await both.PassAsync(600_000, stepMs: 500);
        Assert.Equal(MirrorState.Paused, both.Server.MirrorState);

        Assert.Equal("signalled true", (await both.TellAsync("touch")).Single());
        Assert.Equal(MirrorState.Running, both.Server.MirrorState);
        Assert.Single(both.MirrorNotices);
    }

    [Theory(Explicit = true)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mirroring_comes_back_without_a_question_after_a_drop_and_after_the_app_was_hidden(bool isHidden)
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        var first = both.ShowPicture();
        await DrawStrokeAsync(both);
        Assert.Single(both.Pen.Strokes);

        if (isHidden)
        {
            await both.TellAsync("suspend");
            await both.PassAsync(40_000);
            Assert.Equal(MirrorState.Away, both.Server.MirrorState);
            await both.TellAsync("connect");
        }
        else
        {
            await both.LoseConnectionAsync(silently: true);
        }

        await both.PassUntilAsync(() => both.MirrorNotices.Count == 3, 10_000);
        Assert.Equal("lost", both.MirrorNotices[1]);
        Assert.False(both.Server.IsAskingToMirror);
        // The pen waits for the picture.
        await DrawStrokeAsync(both);
        Assert.Single(both.Pen.Strokes);
        Assert.NotEqual(first, both.ShowPicture());
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, both.Pen.Strokes[1]);
    }

    [Fact(Explicit = true)]
    public async Task Leaving_with_a_goodbye_ends_mirroring_for_good()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        both.ShowPicture();

        await both.TellAsync("stop");
        await both.PassAsync(50);
        Assert.False(both.Server.IsMirroring);
        Assert.Equal("ended", both.MirrorNotices[^1]);
        await ExpectNoOfferAsync(both);
    }

    [Fact(Explicit = true)]
    public async Task A_stop_while_the_app_has_no_connection_ends_mirroring_with_the_next_one()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        both.ShowPicture();
        await both.TellAsync("suspend");
        await both.PassAsync(5_000);
        Assert.Equal("signalled false", (await both.TellAsync("stopMirroring")).Single());
        Assert.Equal(MirrorState.Away, both.Server.MirrorState);

        await ExpectNoOfferAsync(both);
        Assert.False(both.Server.IsMirroring);
    }

    /// <summary>
    /// The Swift core's own <c>PictureReader</c> on the other end, where the tests above answer for it. What it answers
    /// is what gives the pen back, so the agent must take each answer for what it is.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task The_Swift_picture_reader_shows_pauses_and_ends_with_the_agents_own_mirroring()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        var connection = await both.OpenPicturesAsync();
        var mirroring = both.Server.CurrentMirroring!;

        // Two on their way, and no third. An answer comes only once the app has drawn.
        Assert.Equal(["picture 3 64 48 26"], await both.ShowAsync(Picture(view: 3), connection, isPicture: true));
        Assert.Empty(await both.ShowAsync(Picture(view: 0), connection));
        Assert.False(mirroring.TrySeal(KeepAlive, new byte[64], null, out _));
        Assert.False(mirroring.Agreement.HasShown);
        Assert.Equal(["picture 0 64 48 26"], await both.HandledAsync(connection));
        Assert.True(mirroring.Agreement.HasShown);
        Assert.Empty(await both.HandledAsync(connection));

        for (var second = 0; second < 600; second++)
        {
            Assert.Empty(await both.ShowAsync(KeepAlive, connection));
            await both.PassAsync(1_000, stepMs: 500);
        }

        Assert.Equal(MirrorState.Paused, both.Server.MirrorState);
        Assert.Equal(["paused"], await both.ShowAsync(Paused, connection));
        Assert.Empty(await both.HandledAsync(connection));

        // The touch that ends the pause gives the pen back only with the next picture.
        await both.TellAsync("touch");
        await DrawStrokeAsync(both);
        Assert.Empty(both.Pen.Strokes);
        Assert.Single(await both.ShowAsync(Picture(view: 3), connection, isPicture: true));
        Assert.Empty(await both.HandledAsync(connection));
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, Assert.Single(both.Pen.Strokes));

        // A picture that the app was still decoding when it was hidden isn't answered any more.
        Assert.Single(await both.ShowAsync(Picture(view: 3), connection, isPicture: true));
        await both.TellAsync("suspend");
        Assert.Empty(await both.TellAsync("handled"));
    }

    private static byte[] KeepAlive => Encoded(PictureCodec.EncodeKeepAlive);

    private static byte[] Paused => Encoded(PictureCodec.EncodePaused);

    private delegate int Encoder(Span<byte> destination);

    private static byte[] Encoded(Encoder encode)
    {
        var bytes = new byte[1];
        Assert.Equal(1, encode(bytes));
        return bytes;
    }

    /// <summary>
    /// The markers of a baseline JPEG of 64 by 48 pixels, as in <c>MadeUpJpeg</c> of the Swift tests: the reader compares
    /// that size with the header's.
    /// </summary>
    private static byte[] Jpeg =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0, 7, .. "JFIF"u8, 0, 0xFF, 0xC0, 0, 11, 8, 0, 48, 0, 64, 1, 1, 0x11, 0, 0xFF, 0xD9,
    ];

    private static byte[] Picture(byte view)
    {
        var picture = new byte[PictureCodec.HeaderBytes + Jpeg.Length];
        _ = PictureCodec.Encode(new PictureHeader(view, 64, 48, 0, 0, 1, 1), Jpeg, picture);
        return picture;
    }

    /// <summary>The app comes back. The pen draws at once, because it waits for no picture.</summary>
    private static async Task ExpectNoOfferAsync(CoreAndAgent both)
    {
        var told = both.MirrorNotices.Count;
        both.Statuses.Clear();
        await both.TellAsync("connect");
        await both.PassUntilAsync(() => both.Status == "connected", 5_000);
        await both.PassAsync(3_000);
        Assert.Equal(told, both.MirrorNotices.Count);
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, both.Pen.Strokes[^1]);
    }
}
