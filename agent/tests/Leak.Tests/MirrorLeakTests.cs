#if DEBUG
using System.Net.WebSockets;
using System.Reflection;
using Umbrapen.App;
using Umbrapen.App.Tests.Capture;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>
/// Mirroring from the question to the end, over the real picture connection and with the real encoder. The monitor is a
/// texture with made-up pixels: nothing here reads a screen.
/// </summary>
public sealed class MirrorLeakTests
{
    private static readonly PenRegion Monitor = new(0, 0, 320, 200);

    [Fact]
    public void Mirroring_that_starts_pauses_and_stops_leaves_nothing_behind()
    {
        // Less than one picture of this small monitor, which is 256 KB, and it holds several.
        using var growth = new Growth(bytesEach: 5_000, nativeBytesEach: 200_000);
        using var port = new LoopbackPort(Monitor, growth.Deadline);
        port.World.Reach = new MirrorScope(new MonitorPlace("one", Monitor, 0), Monitor);
        var opened = 0;
        port.Server.MirrorTimings = new MirrorTimings();
        port.Server.EnableMirroring(
            agreed => growth.Watch(new ScreenPictures(agreed, _ => Desktop(), () => port.Pen.View)),
            () => port.World.Reach, signSaysSeen: () => true,
            failed: error => Assert.Fail(error.Message), turns: () => new WaitableTimer(1));
        using var pen = new TestClient(LoopbackPort.Id, LoopbackPort.Key) { RemoteAddress = LoopbackPort.IPad };
        port.World.Activate(port.Server, pen);
        pen.Send(port.Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 640));
        var times = 0;

        // Windows takes memory a few megabytes at a time: with fewer repetitions that looks like growth.
        growth.AssertNone(few: 12, _ =>
        {
            times++;
            Mirror(port, pen, growth);
        });

        // The control: each time once at the start, and once more after the pause.
        Assert.Equal(2 * times, opened);

        FakeDesktop Desktop()
        {
            Interlocked.Increment(ref opened);
            return growth.Watch(new FakeDesktop(Monitor.Width, Monitor.Height));
        }
    }

    private static void Mirror(LoopbackPort port, TestClient pen, Growth growth)
    {
        // Offers come at most once a second.
        port.Later(1_100, pen);
        Assert.True(port.Server.AnswerMirroring(port.Server.AskToMirror()!, show: true));
        var mirroring = growth.Watch(port.Server.CurrentMirroring!);
        var offer = pen.Messages().OfType<Message.MirrorOffer>().Single();
        using (var iPad = new Viewer(port, pen, offer))
        {
            iPad.WaitFor(picture => picture?.View == port.Pen.View!.Number);
            // The part that fingers chose, and then the whole monitor behind it.
            iPad.LookAt(size: 0.5f);
            iPad.WaitFor(picture => picture?.View == port.Pen.View!.Number);
            iPad.WaitFor(picture => picture?.View == 0);
            iPad.LookAt(size: 1);
            iPad.WaitFor(picture => picture?.View == port.Pen.View!.Number);

            LongAgo(mirroring.Agreement, port.World.NowMicros);
            iPad.WaitFor(picture => picture is null && port.Server.MirrorState == MirrorState.Paused);
            pen.Send(port.Server, seq => new Message.MirrorSignal(
                seq, (ulong)port.World.NowMicros, MirrorSignalKind.Touch));
            iPad.WaitFor(picture => picture?.View == port.Pen.View!.Number);

            port.Server.StopPictures();
            iPad.WaitForTheEnd();
        }

        Assert.True(SpinWait.SpinUntil(() => mirroring.IsWiped, TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    /// Ten minutes without a touch are 600 turns of everything. Only the time of the last touch is put back instead.
    /// </summary>
    internal static void LongAgo(MirrorAgreement agreement, long nowUs) =>
        typeof(MirrorAgreement).GetField("_touchUs", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(agreement, nowUs - MirrorAgreement.PauseAfterUs);

    /// <summary>The iPad's end of the picture connection.</summary>
    private sealed class Viewer : IDisposable
    {
        // Shared by all, so that the test's own large buffers don't count.
        private static readonly byte[] Packet = new byte[PictureChannel.MaxFromAgentBytes];
        private static readonly byte[] Inside = new byte[PictureCodec.MaxBytes];

        private readonly LoopbackPort _port;
        private readonly TestClient _pen;
        private readonly PictureChannel _channel;
        private readonly WebSocket _socket;
        private uint _shown;

        public Viewer(LoopbackPort port, TestClient pen, Message.MirrorOffer offer)
        {
            (_port, _pen, _socket) = (port, pen, port.Socket("/mirror"));
            _channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
            Answer();
        }

        public void LookAt(float size) => _pen.Send(
            _port.Server, seq => new Message.WantedView(seq, (ulong)_port.World.NowMicros, 0, 0, size));

        /// <summary>Takes and answers pictures until this one. Null is a packet without a picture.</summary>
        public void WaitFor(Func<PictureHeader?, bool> isIt)
        {
            while (true)
            {
                // The clock goes on: no two pictures are made at the same time.
                var packet = _port.Receive(_socket, Packet, meanwhile: () => _port.Later(20, _pen));
                Assert.NotNull(packet);
                Assert.True(_channel.TryOpen(packet, Inside, out var length));
                Assert.True(PictureCodec.TryDecode(Inside.AsSpan(0, length), out var picture, out _, out _));
                Answer();
                // The next picture is due.
                _port.Later(20, _pen);
                if (isIt(picture))
                    return;
            }
        }

        public void WaitForTheEnd()
        {
            while (_port.Receive(_socket, Packet) is not null)
            {
            }
        }

        public void Dispose()
        {
            _socket.Dispose();
            _channel.Dispose();
        }

        private void Answer()
        {
            Span<byte> message = stackalloc byte[Codec.MaxMessageBytes];
            var length = Codec.Encode(new Message.PictureShown(_shown, _shown), message);
            _shown++;
            var packet = new byte[Datagram.MaxBytes];
            Assert.True(_channel.TrySeal(message[..length], packet, out var sealedLength));
            _port.Send(_socket, packet[..sealedLength]);
        }
    }
}
#endif
