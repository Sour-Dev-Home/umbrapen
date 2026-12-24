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
