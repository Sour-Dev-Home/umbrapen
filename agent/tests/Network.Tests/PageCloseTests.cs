using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>Closing the listener.</summary>
public sealed class PageCloseTests
{
    // The listener aims at 2 s. The room is for a slow CI machine; waiting for a silent client would take a minute.
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(1);

    private static ListenerLimits Patient => new() { IdleTimeout = Never, HeadersTimeout = Never };

    [Fact]
    public async Task Closing_ends_the_pen_session_and_says_goodbye()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();
        await listening.DrawAsync(socket, client);
        var reading = Listening.DrainAsync(socket);

        listening.Listener.Dispose();

        Assert.Equal(1, listening.World.Ends);
        foreach (var packet in await reading)
            client.Send(packet);
        var bye = Assert.Single(client.Messages().OfType<Message.Bye>());
        Assert.Equal((byte)ByeReason.Finished, bye.Reason);
    }

    /// <summary>For an iPad that came a second too early (ADR 0018): it takes this for a lost connection.</summary>
    [Fact]
    public async Task Closing_without_a_goodbye_ends_the_session_and_the_connection_only()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();
        var late = listening.NewClient();
        listening.Listener.Stopping.Register(() => listening.World.Activate(listening.Server, late));
        var reading = Listening.DrainAsync(socket);

        listening.Listener.Close(ByeReason.None);

        Assert.Equal(2, listening.World.Ends);
        foreach (var packet in await reading)
            client.Send(packet);
        Assert.Empty(client.Messages().OfType<Message.Bye>());
        Assert.Empty(late.Messages().OfType<Message.Bye>());
    }

    [Fact]
    public async Task Quitting_sends_back_soon_before_the_port_closes()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();
        var reading = Listening.DrainAsync(socket);

        // The app's order.
        listening.Server.Dispose();
        listening.Listener.Dispose();

        foreach (var packet in await reading)
            client.Send(packet);
        var bye = Assert.Single(client.Messages().OfType<Message.Bye>());
        Assert.Equal((byte)ByeReason.BackSoon, bye.Reason);
    }

    [Fact]
    public async Task Closing_does_not_wait_for_clients_that_do_not_answer()
    {
        // A loopback address of its own, so that no parallel test can take the port once it is free again.
        using var listening = new Listening(Patient, address: IPAddress.Parse("127.0.0.7"));
        var (silent, head) = await listening.UpgradeAsync();
        Assert.StartsWith("HTTP/1.1 101", head);
        using var half = await listening.ConnectAsync();
        await half.GetStream().WriteAsync(Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\n"), Listening.Patience());
        var port = listening.Listener.Port;

        var took = Stopwatch.StartNew();
        await Task.Run(listening.Listener.Dispose, Listening.Patience()).WaitAsync(Listening.Patience());

        Assert.True(took.Elapsed < Soon, $"Closing took {took.Elapsed}");
        await Listening.ReadToEndAsync(silent);
        await Listening.ReadToEndAsync(half);
        using var late = new TcpClient();
        await Assert.ThrowsAsync<SocketException>(
            async () => await late.ConnectAsync(listening.Address, port, Listening.Patience()));
    }

    [Fact]
    public async Task Closing_ends_a_connection_whose_accept_was_still_being_finished()
    {
        using var listening = new Listening();
        // A loopback address of its own, so that no parallel test can take the port once it is free again.
        var address = IPAddress.Parse("127.0.0.9");
        using var endPoint = new HeldEndPoint(address);
        using var listener = PageListener.Start(
            endPoint, Listening.Check(address), listening.PageFolder, listening.Server, listening.World, Patient);
        endPoint.HoldNextAccept();
        using var client = new TcpClient(new IPEndPoint(Listening.IPad, 0));
        await client.ConnectAsync(address, listener.Port, Listening.Patience());
        await endPoint.Held.WaitAsync(Listening.Patience());

        var closing = Task.Run(listener.Dispose, Listening.Patience());
        try
        {
            await RefusedAsync(address, listener.Port);
        }
        finally
        {
            endPoint.Release();
        }

        await closing.WaitAsync(Listening.Patience());

        await Listening.ReadToEndAsync(client);
    }

    [Fact]
    public async Task The_same_port_opens_again_right_after_closing()
    {
        // A loopback address of its own, so that no parallel test can take the port once it is free again.
        using var listening = new Listening(address: IPAddress.Parse("127.0.0.8"));
        var (socket, client) = await listening.ActivateAsync();
        await listening.DrawAsync(socket, client);
        var port = listening.Listener.Port;
        await Task.Run(listening.Listener.Dispose, Listening.Patience());

        using var again = PageListener.Start(
            new IPEndPoint(listening.Address, port), Listening.Check(listening.Address), listening.PageFolder,
            listening.Server, listening.World);

        using var tcp = new TcpClient();
        await tcp.ConnectAsync(listening.Address, port, Listening.Patience());
        Assert.True(tcp.Connected);
    }

    [Fact]
    public async Task Closing_during_a_flood_does_not_deadlock()
    {
        using var listening = new Listening(Patient);
        var (socket, client) = await listening.ActivateAsync();
        var frames = Enumerable.Range(0, 300).Select(_ => client.Seal(listening.World.PenFrame)).ToList();
        var sending = Task.Run(
            async () =>
            {
                try
                {
                    foreach (var frame in frames)
                        await Listening.SendAsync(socket, frame);
                }
                catch (System.Net.WebSockets.WebSocketException)
                {
                    // The listener closed.
                }
            },
            Listening.Patience());
        await Listening.Eventually(() => listening.World.Input.Count > 0);

        await Task.Run(listening.Listener.Dispose, Listening.Patience()).WaitAsync(Listening.Patience());

        await sending.WaitAsync(Listening.Patience());
        Assert.Equal(1, listening.World.Ends);
    }

    [Fact]
    public async Task Closing_from_a_window_thread_does_not_wait_for_that_thread()
    {
        using var listening = new Listening(Patient);
        await listening.UpgradeAsync();
        var closed = new TaskCompletionSource();
        var window = new Thread(() =>
        {
            // A context that runs nothing while its thread is busy, as a window's does.
            SynchronizationContext.SetSynchronizationContext(new Stuck());
            listening.Listener.Dispose();
            closed.SetResult();
        })
        { IsBackground = true };

        window.Start();

        await closed.Task.WaitAsync(Listening.Patience());
    }

    [Fact]
    public void A_session_that_becomes_active_while_the_listener_closes_is_ended_too()
    {
        using var listening = new Listening();
        var client = listening.NewClient();
        // Runs in the middle of closing, after the first goodbye.
        listening.Listener.Stopping.Register(() => listening.World.Activate(listening.Server, client));

        listening.Listener.Dispose();

        Assert.Equal(1, listening.World.Ends);
    }

    [Fact]
    public async Task A_listener_that_cannot_start_leaves_the_running_session_alone()
    {
        using var listening = new Listening();
        var (socket, client) = await listening.ActivateAsync();

        Assert.Throws<IOException>(() => PageListener.Start(
            new IPEndPoint(IPAddress.Loopback, listening.Listener.Port), Listening.Check(IPAddress.Loopback),
            listening.PageFolder, listening.Server, listening.World));

        Assert.Equal(0, listening.World.Ends);
        await listening.DrawAsync(socket, client);
    }

    [Fact]
    public void Closing_twice_is_allowed()
    {
        using var listening = new Listening();

        listening.Listener.Dispose();
        listening.Listener.Dispose();

        Assert.Equal(0, listening.World.Ends);
    }

    /// <summary>Returns once nothing listens there any more.</summary>
    private static async Task RefusedAsync(IPAddress address, int port)
    {
        var patience = Listening.Patience();
        while (true)
        {
            using var probe = new TcpClient();
            try
            {
                await probe.ConnectAsync(address, port, patience);
            }
            catch (SocketException)
            {
                return;
            }

            await Task.Delay(10, patience);
        }
    }

    /// <summary>
    /// Holds up an accept after Windows has connected the client and before .NET hands out the socket: .NET then asks
    /// the listening socket's end point for its bytes (FinishOperationSyncSuccess in SocketAsyncEventArgs.cs,
    /// dotnet/runtime v10.0.16).
    /// </summary>
    private sealed class HeldEndPoint(IPAddress address) : IPEndPoint(address, 0), IDisposable
    {
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _release = new();
        private volatile bool _hold;

        public Task Held => _held.Task;

        public void HoldNextAccept() => _hold = true;

        public void Release() => _release.Set();

        public override SocketAddress Serialize()
        {
            if (_hold)
            {
                _hold = false;
                _held.SetResult();
                // A time, not a token: an exception on this thread would end the test process.
                _release.Wait(TimeSpan.FromSeconds(30));
            }

            return base.Serialize();
        }

        public void Dispose() => _release.Dispose();
    }

    private sealed class Stuck : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }
}
