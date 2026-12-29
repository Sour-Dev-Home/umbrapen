using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>
/// The user's yes on the PC, and the iPad's end of the picture connection, which isn't the pen session's to open. Every
/// picture is made up. It goes from hand to hand, or through the listener's <c>/mirror</c> when there is a source.
/// </summary>
internal sealed partial class CoreAndAgent
{
    /// <summary>The user says yes to mirroring, and the agent makes its first offer.</summary>
    /// <param name="jpeg">What the source for <c>/mirror</c> shows, or null for none.</param>
    public async Task AgreeToMirrorAsync(byte[]? jpeg = null)
    {
        Server.EnableMirroring(
            _ => new MadeUpSource(jpeg ?? throw new InvalidOperationException("No pictures here.")),
            () => World.Reach, signSaysSeen: null);
        // After a pairing the pen is withheld for a moment, and nothing is offered.
        await PassAsync(1_500);
        var question = Server.AskToMirror();
        Assert.NotNull(question);
        Assert.True(Server.AnswerMirroring(question, show: true));
        await PassAsync(StepMs);
    }

    /// <summary>Opens the picture connection with what the Swift core handed on, and shows one picture.</summary>
    /// <returns>The offer's number.</returns>
    public string ShowPicture()
    {
        // offered, the address, the number and the two keys.
        var offer = MirrorNotices[^1].Split(' ');
        Assert.Equal(["offered", _listening.Listener.Host], offer[..2]);
        using var channel = PictureChannel.ForClient(
            uint.Parse(offer[2], CultureInfo.InvariantCulture), Convert.FromHexString(offer[3]),
            Convert.FromHexString(offer[4]));
        var mirroring = Server.CurrentMirroring!;
        var connection = new object();
        Assert.True(mirroring.TryReceive(Shown(channel, 0), connection));
        Assert.True(mirroring.TrySeal(World.Picture(), new byte[64], World.NowMicros, out _));
        Assert.True(mirroring.TryReceive(Shown(channel, 1), connection));
        Assert.Equal(MirrorState.Running, Server.MirrorState);
        return offer[2];
    }

    /// <summary>The Swift core's own <c>PictureReader</c> takes the offer, and the agent its first packet.</summary>
    /// <returns>The picture connection, for the calls below.</returns>
    public async Task<object> OpenPicturesAsync()
    {
        var connection = new object();
        Assert.Empty(await CarryAnswersAsync("openPictures", connection));
        Assert.True(Server.CurrentMirroring!.IsConnected);
        return connection;
    }

    /// <summary>What anybody at this address gets who asks for <c>/mirror</c> now.</summary>
    public Task IsRefusedAsync(string when, IPAddress? from = null) =>
        RefusalTests.IsLikeAMadeUpPathAsync(when, _listening, from: from);

    /// <summary>
    /// Opens <c>/mirror</c> where the offer says, from the address of the pen's connection, and carries the first packet of
    /// the Swift core's <c>PictureReader</c> there.
    /// </summary>
    public async Task<ClientWebSocket> ConnectPicturesAsync()
    {
        // Never anywhere else, whatever the program says.
        Assert.Equal(["offered", _listening.Listener.Host], MirrorNotices[^1].Split(' ')[..2]);
        var socket = await _listening.OpenAsync(path: "/mirror");
        Assert.Empty(await CarryAnswersAsync("openPictures", socket));
        return socket;
    }

    /// <summary>Carries what comes from <c>/mirror</c> to the Swift core until that has a picture, and says it is drawn.</summary>
    /// <returns>The picture as the app gets it.</returns>
    public async Task<string> SeePictureAsync(ClientWebSocket socket)
    {
        var buffer = new byte[PictureChannel.MaxFromAgentBytes];
        while (true)
        {
            var length = 0;
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(length), Listening.Patience());
                Assert.Equal(WebSocketMessageType.Binary, part.MessageType);
                length += part.Count;
            }
            while (!part.EndOfMessage);

            var said = await CarryAnswersAsync("pictures " + Convert.ToHexString(buffer.AsSpan(..length)), socket);
            if (said.Count == 0)
                continue;
            Assert.Empty(await CarryAnswersAsync("handled", socket));
            return Assert.Single(said);
        }
    }

    /// <returns>Everything but the answers, which go to the agent through the socket.</returns>
    private async Task<List<string>> CarryAnswersAsync(string command, ClientWebSocket socket)
    {
        const string Answer = "answer ";
        var said = await TellAsync(command);
        foreach (var line in said.Where(line => line.StartsWith(Answer, StringComparison.Ordinal)))
            await Listening.SendAsync(socket, Convert.FromHexString(line.AsSpan(Answer.Length)));
        return [.. said.Where(line => !line.StartsWith(Answer, StringComparison.Ordinal))];
    }

    /// <summary>The agent seals this, and the Swift core opens it. Its answers go back to the agent.</summary>
    /// <param name="inside">What the packet holds.</param>
    /// <param name="connection">The picture connection.</param>
    /// <param name="isPicture">A picture of the view.</param>
    /// <returns>What the app must do now.</returns>
    public async Task<List<string>> ShowAsync(byte[] inside, object connection, bool isPicture = false)
    {
        var packet = new byte[inside.Length + PictureChannel.OverheadBytes];
        Assert.True(Server.CurrentMirroring!.TrySeal(
            inside, packet, isPicture ? World.NowMicros : null, out var length));
        return await CarryAnswersAsync("pictures " + Convert.ToHexString(packet.AsSpan(..length)), connection);
    }

    /// <summary>The app has drawn the picture, or wiped it for "paused".</summary>
    public Task<List<string>> HandledAsync(object connection) => CarryAnswersAsync("handled", connection);

    /// <returns>Everything but the answers, which the agent must take.</returns>
    private async Task<List<string>> CarryAnswersAsync(string command, object connection)
    {
        const string Answer = "answer ";
        var said = await TellAsync(command);
        foreach (var line in said.Where(line => line.StartsWith(Answer, StringComparison.Ordinal)))
        {
            Assert.True(Server.CurrentMirroring!.TryReceive(
                Convert.FromHexString(line.AsSpan(Answer.Length)), connection));
        }

        return [.. said.Where(line => !line.StartsWith(Answer, StringComparison.Ordinal))];
    }

    private static byte[] Shown(PictureChannel channel, uint count)
    {
        Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
        var packet = new byte[Datagram.MaxBytes];
        Assert.True(channel.TrySeal(
            shown[..Codec.Encode(new Message.PictureShown(count, count), shown)], packet, out var length));
        return packet[..length];
    }

    /// <summary>Shows the same picture anew each time.</summary>
    private sealed class MadeUpSource(byte[] shown) : INamedPictureSource
    {
        public static string WhatItShows => "A made-up picture.";

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            loss = null;
            return true;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
        {
            picture = new PictureHeader(1, 64, 48, 0, 0, 1, 1);
            jpeg = shown;
            return true;
        }

        public void Clear()
        {
        }

        public void Dispose()
        {
        }
    }
}
