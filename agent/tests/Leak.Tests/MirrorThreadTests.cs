#if DEBUG
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using Umbrapen.App;
using Umbrapen.App.Tests.Capture;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>
/// Whatever ends the pictures, only their own thread calls the monitor and the graphics card, and that thread leaves nothing
/// of the screen there (ADR 0023, "No old square stays"). Over the real picture connection; the monitor is a texture with
/// made-up pixels.
/// </summary>
public sealed class MirrorThreadTests : IDisposable
{
    private static readonly PenRegion Monitor = new(0, 0, 320, 200);
    private static readonly DesktopRect Corner = new() { Right = 20, Bottom = 20 };

    private readonly CancellationTokenSource _deadline = new(TimeSpan.FromSeconds(30));
    private readonly ManualResetEventSlim _waits = new();
    private readonly ManualResetEventSlim _returns = new();
    private readonly byte[] _packet = new byte[PictureChannel.MaxFromAgentBytes];
    private readonly byte[] _inside = new byte[PictureCodec.MaxBytes];
    private readonly LoopbackPort _port;
    private readonly TestClient _pen = new(LoopbackPort.Id, LoopbackPort.Key) { RemoteAddress = LoopbackPort.IPad };
    private FakeDesktop? _desktop;
    private ScreenPictures? _pictures;
    private uint _shown;
    private (bool Own, bool Cut)? _areEmpty;

    public MirrorThreadTests()
    {
        _port = new LoopbackPort(Monitor, _deadline.Token);
        _port.World.Reach = new MirrorScope(new MonitorPlace("one", Monitor, 0), Monitor);
        _port.Server.EnableMirroring(
            agreed => _pictures = new ScreenPictures(agreed, _ => _desktop = Desktop(), () => _port.Pen.View),
            () => _port.World.Reach, signSaysSeen: () => true, failed: error => Assert.Fail(error.Message));
        _port.World.Activate(_port.Server, _pen);
        _pen.Send(_port.Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 640));
    }

    public static TheoryData<string, bool> Ends
    {
        get
        {
            var ends = new TheoryData<string, bool>();
            foreach (var end in (string[])["stop", "lock", "another area", "the listener", "a lost connection", "a wrong packet"])
            {
                ends.Add(end, false);
                ends.Add(end, true);
            }

            return ends;
        }
    }

    public void Dispose()
    {
        _returns.Set();
        _port.Dispose();
        _pen.Dispose();
        _deadline.Dispose();
        _waits.Dispose();
        _returns.Dispose();
    }

    [Theory]
    [MemberData(nameof(Ends))]
    public void At_every_end_only_the_pictures_own_thread_reaches_the_card_and_leaves_it_empty(string end, bool hangs)
    {
        Assert.True(_port.Server.AnswerMirroring(_port.Server.AskToMirror()!, show: true));
        var offer = _pen.Messages().OfType<Message.MirrorOffer>().Single();
        var mirroring = _port.Server.CurrentMirroring!;
        using var channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        using var socket = _port.Socket("/mirror");
        Answer(channel, socket);
        Receive(channel, socket);
        // Only a corner is read, so the card keeps the whole picture from here on. The wait after it doesn't return by itself.
        var desktop = _desktop!;
        var own = _pictures!.Capture.Own;
        desktop.WhileWaiting = HoldOnce;
        Answer(channel, socket);
        UntilItWaits();
        Assert.False(desktop.IsEmpty(own));
        Assert.Single(desktop.Threads);

        // One that returns just as it ends is the usual case.
        if (!hangs)
            _returns.Set();
        End(end, socket);
        if (hangs)
        {
            // Our own memory is cleared at once, and the card's isn't touched.
            Assert.True(SpinWait.SpinUntil(IsOurMemoryEmpty, TimeSpan.FromSeconds(20)));
            Assert.Null(_areEmpty);
            Assert.Single(desktop.Threads);
            Assert.False(desktop.IsEmpty(own));
            _returns.Set();
        }

        Assert.True(SpinWait.SpinUntil(() => _areEmpty is not null, TimeSpan.FromSeconds(20)));
        Assert.Equal((true, true), _areEmpty);
        Assert.True(mirroring.IsEnded);
        Assert.Single(desktop.Threads);

        bool IsOurMemoryEmpty() => !_pictures.Area.AsSpan().ContainsAnyExcept((byte)0)
            && !mirroring.Buffers.Inside.AsSpan().ContainsAnyExcept((byte)0);
    }

    [Fact]
    public void A_second_mirroring_runs_while_the_first_one_hangs_and_neither_touches_the_other()
    {
        Assert.True(_port.Server.AnswerMirroring(_port.Server.AskToMirror()!, show: true));
        var offer = _pen.Messages().OfType<Message.MirrorOffer>().Single();
        using var channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        using var socket = _port.Socket("/mirror");
        Answer(channel, socket);
        Receive(channel, socket);
        var (first, own) = (_desktop!, _pictures!.Capture.Own);
        first.WhileWaiting = HoldOnce;
        Answer(channel, socket);
        UntilItWaits();
        _port.Server.StopPictures();
        socket.Abort();
        _port.Later(200, _pen);

        // The second one, with a monitor that looks different at each wait.
        FakeDesktop? second = null;
        _port.Server.EnableMirroring(
            agreed => new ScreenPictures(agreed, _ => second = Changing(), () => _port.Pen.View),
            () => _port.World.Reach, signSaysSeen: () => true, failed: error => Assert.Fail(error.Message));
        Assert.True(_port.Server.AnswerMirroring(_port.Server.AskToMirror()!, show: true));
        offer = _pen.Messages().OfType<Message.MirrorOffer>().Single();
        var mirroring = _port.Server.CurrentMirroring!;
        using var secondChannel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        using var secondSocket = _port.Socket("/mirror");
        _shown = 0;
        Answer(secondChannel, secondSocket);
        ReceivePicture(secondChannel, secondSocket);
        Answer(secondChannel, secondSocket);
        ReceivePicture(secondChannel, secondSocket);
        // The first one still hangs, and nothing reached its card meanwhile.
        Assert.Null(_areEmpty);
        Assert.False(first.IsEmpty(own));
        var firstThread = Assert.Single(first.Threads).Key;

        _returns.Set();

        Assert.True(SpinWait.SpinUntil(() => _areEmpty is not null, TimeSpan.FromSeconds(20)));
        Assert.Equal((true, true), _areEmpty);
        // Its end left the second one alone, which goes on.
        Answer(secondChannel, secondSocket);
        ReceivePicture(secondChannel, secondSocket);
        Assert.False(mirroring.IsEnded);
        Assert.Equal(0, second!.Ends);
        Assert.Equal(firstThread, Assert.Single(first.Threads).Key);
        Assert.NotEqual(firstThread, Assert.Single(second.Threads).Key);

        _port.Server.StopPictures();
        Assert.True(SpinWait.SpinUntil(() => second.Ends > 0, TimeSpan.FromSeconds(20)));
        Assert.Single(second.Threads);

        static FakeDesktop Changing()
        {
            var desktop = new FakeDesktop(Monitor.Width, Monitor.Height) { Dirty = [Corner] };
            var shade = 0u;
            desktop.WhileWaiting = () =>
            {
                shade = (shade + 40) % 256;
                desktop.Paint((_, _) => 0xFF00_0000 | (shade << 8));
            };
            return desktop;
        }
    }

    [Theory]
    [InlineData("a pause")]
    [InlineData("a hidden sign")]
    public void A_pause_and_a_hidden_sign_leave_the_card_empty_too(string why)
    {
        var isSeen = true;
        _port.Server.EnableMirroring(
            agreed => _pictures = new ScreenPictures(agreed, _ => _desktop = Desktop(), () => _port.Pen.View),
            () => _port.World.Reach, signSaysSeen: () => Volatile.Read(ref isSeen),
            failed: error => Assert.Fail(error.Message));
        Assert.True(_port.Server.AnswerMirroring(_port.Server.AskToMirror()!, show: true));
        var offer = _pen.Messages().OfType<Message.MirrorOffer>().Single();
        using var channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        using var socket = _port.Socket("/mirror");
        Answer(channel, socket);
        Receive(channel, socket);
        var desktop = _desktop!;
        desktop.WhileWaiting = HoldOnce;
        Answer(channel, socket);
        UntilItWaits();
        Assert.False(desktop.IsEmpty(_pictures!.Capture.Own));

        if (why == "a pause")
            MirrorLeakTests.LongAgo(_port.Server.CurrentMirroring!.Agreement, _port.World.NowMicros);
        else
            Volatile.Write(ref isSeen, false);
        _returns.Set();

        Assert.True(SpinWait.SpinUntil(() => _areEmpty is not null, TimeSpan.FromSeconds(20)));
        Assert.Equal((true, true), _areEmpty);
        Assert.Single(desktop.Threads);
    }

    private void End(string end, WebSocket socket)
    {
        switch (end)
        {
            case "stop":
                _port.Server.StopPictures();
                break;
            case "lock":
                _port.World.IsOpen = false;
                _port.Server.Tick();
                break;
            case "another area":
                _port.World.Reach = null;
                _port.Server.Tick();
                break;
            case "the listener":
                _port.Listener.Dispose();
                break;
            case "a lost connection":
                socket.Abort();
                break;
            case "a wrong packet":
                _port.Send(socket, [5, 1, 2, 3]);
                break;
            default:
                Assert.Fail(end);
                break;
        }
    }

    private FakeDesktop Desktop()
    {
        var desktop = new FakeDesktop(Monitor.Width, Monitor.Height) { Dirty = [Corner] };
        desktop.Paint((x, y) => 0xFF00_0001u | (uint)(x << 12) | (uint)(y << 4));
        desktop.WhileEnding = () =>
        {
            var capture = _pictures!.Capture;
            // The capture has let go of its textures by now, and the test holds them.
            _areEmpty = (desktop.IsEmpty(_held.Own), desktop.IsEmpty(_held.Cut));
            Assert.Equal((0, 0), (capture.Own, capture.Cut));
            Marshal.Release(_held.Own);
            Marshal.Release(_held.Cut);
        };
        return desktop;
    }

    private (nint Own, nint Cut) _held;

    // The first wait after the picture in parts. Before it, the test makes sure that the textures outlive the capture.
    private void HoldOnce()
    {
        var capture = _pictures!.Capture;
        if (_waits.IsSet || _desktop!.IsEmpty(capture.Own))
            return;
        _held = (capture.Own, capture.Cut);
        Marshal.AddRef(_held.Own);
        Marshal.AddRef(_held.Cut);
        _waits.Set();
        _returns.Wait(TimeSpan.FromSeconds(25));
    }

    /// <summary>Each step makes another picture due.</summary>
    private void UntilItWaits()
    {
        while (!_waits.Wait(10, _deadline.Token))
            _port.Later(20, _pen);
    }

    private void Receive(PictureChannel channel, WebSocket socket)
    {
        var packet = _port.Receive(socket, _packet);
        Assert.NotNull(packet);
        Assert.True(channel.TryOpen(packet, _inside, out _));
    }

    /// <summary>The next packet with a picture. The clock goes on until it comes.</summary>
    private void ReceivePicture(PictureChannel channel, WebSocket socket)
    {
        while (true)
        {
            var packet = _port.Receive(socket, _packet, () => _port.Later(20, _pen));
            Assert.NotNull(packet);
            Assert.True(channel.TryOpen(packet, _inside, out var length));
            Assert.True(PictureCodec.TryDecode(_inside.AsSpan(0, length), out var picture, out _, out _));
            if (picture is not null)
                return;
        }
    }

    private void Answer(PictureChannel channel, WebSocket socket)
    {
        Span<byte> message = stackalloc byte[Codec.MaxMessageBytes];
        var length = Codec.Encode(new Message.PictureShown(_shown, _shown), message);
        _shown++;
        var packet = new byte[Datagram.MaxBytes];
        Assert.True(channel.TrySeal(message[..length], packet, out var sealedLength));
        _port.Send(socket, packet[..sealedLength]);
    }
}
#endif
