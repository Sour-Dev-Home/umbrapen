#if DEBUG
using System.Globalization;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>
/// The user's yes on the PC, and the iPad's end of the picture connection, which isn't the pen session's to open. The
/// one picture is made up, and it goes from hand to hand without a socket.
/// </summary>
internal sealed partial class CoreAndAgent
{
    /// <summary>The user says yes to mirroring, and the agent makes its first offer.</summary>
    public async Task AgreeToMirrorAsync()
    {
        Server.EnableMirroring<NoSource>(
            _ => throw new InvalidOperationException("No pictures here."), () => World.Reach, signSaysSeen: null);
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

    private sealed class NoSource : INamedPictureSource
    {
        public static string WhatItShows => "Nothing.";

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            loss = null;
            return false;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
            throw new InvalidOperationException("No pictures here.");

        public void Clear()
        {
        }

        public void Dispose()
        {
        }
    }
}
#endif
