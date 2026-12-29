using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>How soon an end closes the connection, and what a fault beside an end does to the user's yes.</summary>
public sealed partial class MirrorSocketTests
{
    private static readonly TimeSpan _atOnce = TimeSpan.FromSeconds(2);

    [Theory]
    [InlineData("a lock", false)]
    [InlineData("a lock", true)]
    [InlineData("pause", false)]
    [InlineData("pause", true)]
    [InlineData("the iPad is removed", false)]
    [InlineData("the iPad is removed", true)]
    [InlineData("stop", false)]
    [InlineData("stop", true)]
    public async Task An_end_closes_the_connection_at_once(string end, bool isTaken)
    {
        // A busy PC can hold up one try. An end that waits for a limit is late in every one.
        var took = TimeSpan.MaxValue;
        for (var tries = 0; tries < 3 && took > _atOnce; tries++)
        {
            using var mirror = await Mirror.StartAsync(_patient);
            if (isTaken)
                await SeesPicturesAsync(mirror);
            else
                await mirror.OpenSocketAsync();

            var watch = Stopwatch.StartNew();
            await EndAsync(mirror, end);
            await mirror.ClosedAsync();
            took = watch.Elapsed;
        }

        Assert.InRange(took, TimeSpan.Zero, _atOnce);
    }

    /// <summary>
    /// The connection is lost while a picture is made, and that then fails too. A fault alone would end the user's yes.
    /// </summary>
    [Fact]
    public async Task A_fault_after_a_lost_connection_does_not_end_the_yes()
    {
        var failed = new ConcurrentQueue<Exception>();
        using var mirror = await Mirror.StartAsync(failed: failed.Enqueue);
        using var isHandled = new ManualResetEventSlim();
        mirror.Pictures.AtThreadsEnd = isHandled.Set;
        mirror.Pictures.WhileMaking = () =>
        {
            // The last one to register is told first, so the socket's own cut hears of the end only after the fault.
            _ = mirror.Mirroring.Ended.Register(() => isHandled.Wait(TimeSpan.FromSeconds(30)));
            mirror.Mirroring.End();
            throw new InvalidOperationException("Its buffers are gone.");
        };

        await mirror.OpenAsync();
        await mirror.ClosedAsync();

        await Listening.Eventually(() => mirror.Pictures.IsDisposed && isHandled.IsSet);
        Assert.False(mirror.Mirroring.Agreement.IsEnded);
        Assert.Empty(failed);
    }

    /// <summary>Windows can refuse a thread. The offer is spent by then, so nothing else would end this mirroring soon.</summary>
    [Fact]
    public async Task Without_a_thread_the_mirroring_ends_and_the_yes_stays()
    {
        using var mirror = await Mirror.StartAsync();
        using var socket = new OnePacket(mirror.Answer());
        var connection = new MirrorSocket(
            mirror.Listening.Listener, Listening.IPad, mirror.Mirroring,
            _ => throw new InvalidOperationException("No thread, so no pictures."))
        {
            StartThread = _ => throw new InvalidOperationException("No thread."),
        };

        await connection.RunAsync(socket, CancellationToken.None);

        Assert.True(mirror.Mirroring.IsEnded);
        Assert.False(mirror.Mirroring.Agreement.IsEnded);
        Assert.Equal(WebSocketState.Aborted, socket.State);
    }

    /// <summary>A connection on which one packet arrives, and then nothing.</summary>
    private sealed class OnePacket(byte[] packet) : WebSocket
    {
        private bool _isRead;
        private WebSocketState _state = WebSocketState.Open;

        public override WebSocketState State => _state;

        public override WebSocketCloseStatus? CloseStatus => null;

        public override string? CloseStatusDescription => null;

        public override string? SubProtocol => null;

        public override async Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (_isRead)
                await Task.Delay(Timeout.Infinite, cancellationToken);
            _isRead = true;
            packet.CopyTo(buffer.AsSpan());
            return new WebSocketReceiveResult(packet.Length, WebSocketMessageType.Binary, endOfMessage: true);
        }

        public override Task SendAsync(
            ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public override Task CloseAsync(
            WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public override Task CloseOutputAsync(
            WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public override void Abort() => _state = WebSocketState.Aborted;

        public override void Dispose()
        {
        }
    }
}
