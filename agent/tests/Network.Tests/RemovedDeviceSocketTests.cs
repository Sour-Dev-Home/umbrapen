using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using Umbrapen.Core;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>What removing an iPad does to its WebSockets.</summary>
public sealed class RemovedDeviceSocketTests
{
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(5);

    // The connection is cut after 1 s. The room is for a slow CI machine; every other limit would take minutes.
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    private static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)0xB, 16)];
    private static readonly byte[] OtherKey = [.. Enumerable.Repeat((byte)2, 32)];

    private static ListenerLimits Patient => new() { IdleTimeout = Never, ProofTimeout = Never };

    [Fact]
    public async Task The_goodbye_arrives_and_every_connection_of_that_iPad_closes()
    {
        using var listening = new Listening(Patient);
        Assert.True(listening.World.TryAdd(OtherId, OtherKey, "other"));
        var (older, _) = await listening.ActivateAsync();
        var (newer, client) = await listening.ActivateAsync();
        var other = await listening.OpenAsync();
        var otherClient = listening.NewClient(OtherId, OtherKey);
        await ProveAsync(other, otherClient);
        otherClient.Send((await Listening.ReceiveAsync(other))!);
        Assert.Equal((byte)ByeReason.Busy, Assert.IsType<Message.Bye>(otherClient.Messages().Single()).Reason);

        Remove(listening);

        foreach (var packet in await Listening.DrainAsync(newer).WaitAsync(Soon, Listening.Patience()))
            client.Send(packet);
        var bye = Assert.Single(client.Messages().OfType<Message.Bye>());
        Assert.Equal((byte)ByeReason.DeviceRemoved, bye.Reason);
        await Listening.DrainAsync(older).WaitAsync(Soon, Listening.Patience());

        // The other iPad connects on the connection that it has.
        var again = listening.NewClient(OtherId, OtherKey);
        await Listening.ShakeAsync(other, again);
        await Listening.SendAsync(other, again.Seal(seq => new Message.Ping(seq, 1)));
        Assert.NotNull(await Listening.ReceiveAsync(other));
        Assert.Equal(OtherId, listening.Server.Status.ConnectedKeyId);
    }

    [Fact]
    public async Task The_places_of_an_iPad_that_does_nothing_are_free_again()
    {
        using var listening = new Listening(Patient);
        for (var i = 0; i < Patient.MaxWebSocketsPerAddress; i++)
            await listening.ActivateAsync();
        Assert.StartsWith("HTTP/1.1 503", (await listening.UpgradeAsync()).Head);

        // None of them reads, or answers the close.
        Remove(listening);

        var took = Stopwatch.StartNew();
        while (!(await listening.UpgradeAsync()).Head.StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
        {
            Assert.True(took.Elapsed < Soon, "The places are still taken");
            await Task.Delay(50, Listening.Patience());
        }
    }

    [Fact]
    public async Task A_removal_during_a_stroke_lifts_the_pen_and_no_later_frame_draws()
    {
        using var listening = new Listening(Patient);
        var (socket, client) = await listening.ActivateAsync();
        await listening.DrawAsync(socket, client, PenPhase.Down);
        var late = client.Seal(listening.World.PenFrame);

        Remove(listening);

        Assert.Equal(1, listening.World.Ends);
        await Listening.SendAsync(socket, late);
        await Listening.DrainAsync(socket).WaitAsync(Soon, Listening.Patience());
        Assert.Equal(["PenFrame"], listening.World.Input);
    }

    // Only "close" alone needs the cut. In the other two the closing port ends the connection by its own limit, and what
    // they show is that Close gets along with it.
    [Theory]
    [InlineData("close")]
    [InlineData("close, then the port closes")]
    [InlineData("the port closes, then close")]
    public async Task A_send_that_never_ends_is_cut(string order)
    {
        using var listening = new Listening(Patient);
        var peer = new PageSocket(listening.Listener, IPAddress.Loopback);
        using var stuck = new StuckSocket();
        var running = peer.RunAsync(stuck, CancellationToken.None);
        peer.Send(new byte[40]);
        await stuck.IsSending.WaitAsync(Listening.Patience());

        if (order.StartsWith("the port", StringComparison.Ordinal))
            listening.Listener.Dispose();
        var took = Stopwatch.StartNew();
        peer.Close();
        if (order.EndsWith("port closes", StringComparison.Ordinal))
            listening.Listener.Dispose();

        await running.WaitAsync(Soon, Listening.Patience());
        // A second is promised. The rest is room for a slow machine.
        if (order == "close")
            Assert.True(took.Elapsed < TimeSpan.FromSeconds(3), $"The cut took {took.Elapsed}");
        Assert.True(stuck.IsAborted);
        Assert.True(peer.IsClosed);
        // Once more, long after its end.
        peer.Close();
    }

    [Fact]
    public async Task A_connection_that_ended_by_itself_counts_as_closed()
    {
        using var listening = new Listening(Patient);
        var peer = new PageSocket(listening.Listener, IPAddress.Loopback);
        using var stuck = new StuckSocket();
        using var gone = new CancellationTokenSource();
        var running = peer.RunAsync(stuck, gone.Token);
        Assert.False(peer.IsClosed);

        await gone.CancelAsync();
        await running.WaitAsync(Soon, Listening.Patience());

        Assert.True(peer.IsClosed);
        peer.Close();
    }

    [Theory]
    [InlineData("closed by the iPad")]
    [InlineData("broken off")]
    [InlineData("silent")]
    [InlineData("the port closes")]
    [InlineData("removed")]
    public async Task A_connection_is_forgotten_when_it_ends_and_not_only_at_the_next_one(string end)
    {
        using var listening = new Listening(
            Patient with { IdleTimeout = end == "silent" ? TimeSpan.FromSeconds(2) : Never });
        // One that a second one with its key replaced, that one, and one that only proved a pairing code.
        var (replaced, _) = await listening.ActivateAsync();
        var (active, _) = await listening.ActivateAsync();
        var secret = listening.Server.ShowPairingCode();
        var code = await listening.OpenAsync();
        await ProveAsync(code, listening.NewClient(secret.KeyId, secret.Secret));
        await Listening.Eventually(() => listening.Server.Proofs == 3);

        foreach (var socket in new[] { replaced, active, code })
        {
            if (end == "closed by the iPad")
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, Listening.Patience());
            else if (end == "broken off")
                socket.Abort();
        }

        if (end == "the port closes")
            listening.Listener.Dispose();
        if (end == "removed")
        {
            Remove(listening);
            // The code was never this iPad's.
            Assert.Equal(1, listening.Server.Proofs);
            code.Abort();
        }

        // Nobody else connects.
        await Listening.Eventually(() => listening.Server.Proofs == 0);
    }

    /// <summary>The app's order.</summary>
    private static void Remove(Listening listening)
    {
        listening.Server.Removing(Listening.Id);
        listening.World.Devices.RemoveAll(d => d.KeyId.AsSpan().SequenceEqual(Listening.Id));
        listening.Server.Remove(Listening.Id);
    }

    private static async Task ProveAsync(WebSocket socket, TestClient client)
    {
        await Listening.ShakeAsync(socket, client);
        await Listening.SendAsync(socket, client.Seal(seq => new Message.Ping(seq, 1)));
    }

    /// <summary>A WebSocket whose client neither reads nor sends: every call waits until it is given up.</summary>
    private sealed class StuckSocket : WebSocket
    {
        private readonly TaskCompletionSource _sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _isAborted;

        public Task IsSending => _sending.Task;

        public bool IsAborted => _isAborted;

        public override WebSocketCloseStatus? CloseStatus => null;

        public override string? CloseStatusDescription => null;

        public override WebSocketState State => _isAborted ? WebSocketState.Aborted : WebSocketState.Open;

        public override string? SubProtocol => null;

        public override void Abort() => _isAborted = true;

        public override Task CloseAsync(
            WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        public override Task CloseOutputAsync(
            WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        public override async Task<WebSocketReceiveResult> ReceiveAsync(
            ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Nothing ever comes.");
        }

        public override Task SendAsync(
            ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage,
            CancellationToken cancellationToken)
        {
            _sending.TrySetResult();
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public override void Dispose()
        {
        }
    }
}
