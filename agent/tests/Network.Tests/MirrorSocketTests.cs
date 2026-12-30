using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
#if DEBUG
using Umbrapen.Core.Delay;
#endif
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>The picture connection at <c>/mirror</c>, over loopback, with made-up pictures and a simulated clock.</summary>
public sealed partial class MirrorSocketTests
{
    private const long Ms = World.Ms;

    // Long enough for the sender to have made whatever it was going to make; no test waits on it to pass.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task Pictures_arrive()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();

        var first = await mirror.ReceiveAsync();

        Assert.True(PictureCodec.TryDecode(first, out var picture, out var jpeg, out _));
        Assert.Equal(new PictureHeader(1, 64, 48, 0, 0, 1, 1), picture);
        Assert.Equal(FakePictures.Jpeg, jpeg.ToArray());
        await mirror.AnswerAsync();
        mirror.Later(20);
        await mirror.ReceiveAsync();
        Assert.Equal(2, mirror.Pictures.Made);
    }

    [Fact]
    public async Task A_reader_that_does_not_answer_gets_two_and_the_pen_still_draws()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        mirror.Later(20);
        await mirror.ReceiveAsync();

        for (var i = 0; i < 5; i++)
        {
            mirror.Later(400);
            await mirror.DrawAsync();
            await Task.Delay(Settle, Listening.Patience());
        }

        Assert.Equal(2, mirror.Pictures.Made);
        await mirror.AnswerAsync();
        // An answer that lands between the look for a picture and the one for a keep-alive lets a keep-alive go first. That
        // takes the only place, and the picture goes after the next answer.
        if (PictureCodec.IsKeepAlive(await mirror.ReceiveAsync()))
        {
            await mirror.AnswerAsync();
            Assert.False(PictureCodec.IsKeepAlive(await mirror.ReceiveAsync()));
        }

        Assert.Equal(3, mirror.Pictures.Made);
    }

    [Fact]
    public async Task A_still_picture_stays_on()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.IsStill = true;
        await mirror.OpenAsync();

        for (var i = 0; i < 15; i++)
        {
            await mirror.BeatAsync(1_000);
            var packet = await mirror.ReceiveAsync();
            Assert.Equal([2], packet);
            await mirror.AnswerAsync();
        }

        Assert.False(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task Three_seconds_without_an_answer_close_the_connection()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();

        await mirror.BeatAsync(1_500);
        await mirror.BeatAsync(1_501);
        mirror.Listening.Server.Tick();

        await mirror.ClosedAsync();
        Assert.True(mirror.Mirroring.IsEnded);
        await Listening.Eventually(() => mirror.Mirroring.IsWiped && mirror.Pictures.IsDisposed);
    }

    [Fact]
    public async Task Pause_closes_the_picture_connection()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        // Pictures are being made. Before the first packet has arrived, a pause leaves none to dispose.
        await mirror.ReceiveAsync();

        mirror.Listening.Server.Pause();

        await mirror.ClosedAsync();
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("new code")]
    [InlineData("lock")]
    [InlineData("sleep")]
    [InlineData("remove")]
    [InlineData("dispose")]
    public async Task Every_other_end_on_the_PC_closes_it_too(string end)
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        var server = mirror.Listening.Server;

        Action act = end switch
        {
            "stop" => server.StopPictures,
            "new code" => () => server.ShowPairingCode(),
            "lock" => server.SessionChanged,
            "sleep" => server.Suspending,
            "remove" => () => server.Remove(Listening.Id),
            _ => server.Dispose,
        };
        act();

        await mirror.ClosedAsync();
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
    }

    [Fact]
    public async Task Removing_the_iPad_closes_the_pictures_and_the_pen_and_frees_both_places()
    {
        // No other limit can close them in the time of this test.
        using var mirror = await Mirror.StartAsync(new ListenerLimits { IdleTimeout = TimeSpan.FromMinutes(5) });
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        var server = mirror.Listening.Server;

        server.Removing(Listening.Id);
        mirror.Listening.World.Devices.Clear();
        server.Remove(Listening.Id);

        await mirror.ClosedAsync();
        var last = (await mirror.RestOfPenAsync())[^1];
        Assert.Equal((byte)ByeReason.DeviceRemoved, Assert.IsType<Message.Bye>(last).Reason);
        Assert.Equal(1, mirror.Listening.World.Ends);
        // Neither path takes it back.
        Assert.StartsWith("HTTP/1.1 404", (await mirror.Listening.UpgradeAsync(path: "/mirror")).Head);
        for (var i = 0; i < new ListenerLimits().MaxWebSocketsPerAddress; i++)
            await Listening.Eventually(() => mirror.Listening.UpgradeAsync().Result.Head.Contains(" 101 "));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lift_that_throws_or_hangs_does_not_keep_the_connection(bool hangs)
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        var (server, world) = (mirror.Listening.Server, mirror.Listening.World);
        using var release = new ManualResetEventSlim();
        world.OnLift = () =>
        {
            if (hangs)
                release.Wait(Listening.Patience());
            else
                throw new InvalidOperationException("The pen broke");
        };

        var pause = Task.Run(() => Record.Exception(server.Pause), TestContext.Current.CancellationToken);
        await mirror.ClosedAsync();

        // Closed while the lift was still hanging.
        Assert.False(hangs && pause.IsCompleted);
        world.OnLift = null;
        release.Set();
        Assert.Equal(hangs, await pause is null);
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
    }

    [Fact]
    public async Task A_capture_that_hangs_does_not_keep_the_connection_and_its_picture_is_never_sent()
    {
        using var mirror = await Mirror.StartAsync();
        using var hanging = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        mirror.Pictures.WhileMaking = () =>
        {
            hanging.Set();
            release.Wait(Listening.Patience());
        };
        mirror.Later(20);
        await Listening.Eventually(() => hanging.IsSet);
        var made = mirror.Pictures.Made;

        mirror.Listening.Server.StopPictures();
        await mirror.ClosedAsync();
        Assert.False(mirror.Pictures.IsDisposed);

        release.Set();
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        // It was finished, but only after the end, and nothing of it is left.
        Assert.Equal(made + 1, mirror.Pictures.Made);
        AssertEmpty(mirror.Mirroring.Buffers);
    }

    [Fact]
    public async Task The_buffers_hold_a_picture_while_it_runs_and_nothing_after_the_end()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        Assert.True(mirror.Mirroring.Buffers.Inside.AsSpan().IndexOf(FakePictures.Jpeg) > 0);
        Assert.True(mirror.Mirroring.Buffers.Packet.AsSpan().ContainsAnyExcept((byte)0));

        mirror.Listening.Server.StopPictures();

        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        AssertEmpty(mirror.Mirroring.Buffers);
    }

    [Fact]
    public async Task The_sender_stops_by_itself_when_the_ticks_stop()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();

        // No tick, no packet: nobody else could end it.
        mirror.Listening.World.NowMicros += 1_001 * Ms;

        await Listening.Eventually(() => mirror.Mirroring.IsEnded && mirror.Pictures.IsDisposed);
        await mirror.ClosedAsync();
    }

    [Fact]
    public async Task A_send_that_a_slow_reader_holds_up_stops_too_when_the_ticks_stop()
    {
        using var mirror = await Mirror.StartAsync();
        // As much as a packet holds, and nobody reads it.
        mirror.Pictures.IsLarge = true;
        await mirror.OpenSocketAsync(receiveBytes: 4_096);
        await mirror.AnswerAsync();
        await Listening.Eventually(() => mirror.Pictures.Made == 1);
        mirror.Later(20);
        await Listening.Eventually(() => mirror.Pictures.Made == 2);
        await Task.Delay(Settle, Listening.Patience());
#if DEBUG
        // Windows took the first one whole. The second is still being sent.
        Assert.Matches("\nMake: [^\n]* 2\n(.*\n)*Send: [^\n]* 1(\n|$)", mirror.Timings.Text());
#endif

        mirror.Listening.World.NowMicros += 1_001 * Ms;

        await Listening.Eventually(() => mirror.Mirroring.IsEnded && mirror.Pictures.IsDisposed);
    }

    [Fact]
    public async Task While_paused_the_screen_is_let_go_and_a_touch_opens_it_again()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.IsStill = true;
        await mirror.OpenAsync();
        // The first keep-alive goes out at once. Unread, it would leave every later answer one packet behind.
        Assert.Equal([2], await mirror.ReceiveAsync());
        await mirror.AnswerAsync();
        for (var second = 1; second < 10 * 60; second++)
        {
            await mirror.BeatAsync(1_000, touches: false);
            Assert.Equal([2], await mirror.ReceiveAsync());
            await mirror.AnswerAsync();
        }

        Assert.False(mirror.Pictures.IsDisposed);
        mirror.Later(1_000);

        // The source is gone before the iPad hears of the pause, and nobody asks it for anything while it lasts.
        Assert.Equal([3], await mirror.ReceiveAsync());
        Assert.True(mirror.Pictures.IsDisposed);
        // Emptied before "paused" is written into them, and once more after it has gone, which may be after it came here.
        await Listening.Eventually(() => IsEmpty(mirror.Mirroring.Buffers));
        await mirror.AnswerAsync();
        var asked = mirror.Pictures.Asked;
        mirror.Pictures.IsStill = false;
        for (var second = 0; second < 3; second++)
        {
            mirror.Later(1_000);
            await mirror.PongAsync();
            Assert.Equal([3], await mirror.ReceiveAsync());
            await mirror.AnswerAsync();
        }

        Assert.Equal((asked, 1, 0), (mirror.Pictures.Asked, mirror.Pictures.Opened, mirror.Pictures.Made));

        await mirror.TouchAsync();

        Assert.Equal(1, (await mirror.ReceiveAsync())[0]);
        Assert.Equal(2, mirror.Pictures.Opened);
        Assert.False(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task Nothing_is_captured_unless_the_sign_says_that_the_iPad_sees_the_screen()
    {
        var (asked, says) = (0, false);
        using var mirror = await Mirror.StartAsync(signSaysSeen: () =>
        {
            Interlocked.Increment(ref asked);
            return Volatile.Read(ref says);
        });
        await mirror.OpenAsync();

        await Listening.Eventually(() => Volatile.Read(ref asked) > 3 || mirror.Pictures.Opened > 0);
        Assert.Equal(0, mirror.Pictures.Opened);
        Volatile.Write(ref says, true);

        Assert.Equal(1, (await mirror.ReceiveAsync())[0]);
        Assert.Equal(1, mirror.Pictures.Opened);
        // It may go back to "Paused" before the sender has noticed the pause.
        Volatile.Write(ref says, false);
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        Assert.False(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task A_lost_connection_ends_the_pictures_and_not_the_agreement()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        await Listening.Eventually(() => mirror.Mirroring.Agreement.HasShown);

        mirror.Socket.Abort();

        await Listening.Eventually(() => mirror.Mirroring.IsEnded && mirror.Pictures.IsDisposed);
        Assert.False(mirror.Mirroring.Agreement.IsEnded);
        Assert.Equal(1, mirror.Pictures.Opened);
        // The next tick offers a new one, once the lost one's place is back, which happens in real time.
        await Listening.Eventually(() => !mirror.Mirroring.HoldsPlace);
        mirror.Later(1_000);
        Assert.NotSame(mirror.Mirroring, mirror.Listening.Server.CurrentMirroring);
        Assert.True(mirror.Listening.Server.CurrentMirroring!.CanBind);
    }

    private static void AssertEmpty(PictureBuffers buffers) => Assert.True(IsEmpty(buffers));

    private static bool IsEmpty(PictureBuffers buffers) =>
        !buffers.Inside.AsSpan().ContainsAnyExcept((byte)0) && !buffers.Packet.AsSpan().ContainsAnyExcept((byte)0);

    [Fact]
    public async Task Closing_the_listener_closes_the_picture_connection()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        // Bound: a connection that isn't yet ends nothing.
        await mirror.ReceiveAsync();
        var closed = mirror.ClosedAsync();

        mirror.Listening.Listener.Dispose();

        await closed;
        await Listening.Eventually(() => mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task A_lost_picture_connection_ends_the_mirroring_and_leaves_the_pen()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();

        mirror.Socket.Abort();

        await Listening.Eventually(() => mirror.Mirroring.IsEnded && mirror.Pictures.IsDisposed);
        await mirror.DrawAsync();
        var (_, head) = await mirror.Listening.UpgradeAsync(path: "/mirror");
        Assert.StartsWith("HTTP/1.1 404", head);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_replayed_or_altered_packet_closes_the_connection(bool replayed)
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        var answer = mirror.Answer();
        if (replayed)
            await Listening.SendAsync(mirror.Socket, answer);
        else
            answer[^1] ^= 1;

        await Listening.SendAsync(mirror.Socket, answer);

        await mirror.ClosedAsync();
        Assert.True(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task A_second_connection_never_reaches_the_channel()
    {
        using var mirror = await Mirror.StartAsync();
        // Open before the first packet binds: the upgrade alone takes nothing.
        var second = await mirror.Listening.OpenAsync(path: "/mirror");
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();

        // Even the right next packet of the channel closes only the connection that isn't bound.
        var answer = mirror.Answer();
        await Listening.SendAsync(second, answer);

        Assert.Empty(await Listening.DrainAsync(second));
        Assert.False(mirror.Mirroring.IsEnded);
        await Listening.SendAsync(mirror.Socket, answer);
        mirror.Later(20);
        await mirror.ReceiveAsync();
        var (_, head) = await mirror.Listening.UpgradeAsync(path: "/mirror");
        Assert.StartsWith("HTTP/1.1 404", head);
    }

    [Fact]
    public async Task A_stranger_is_closed_at_its_first_packet_and_leaves_the_offer()
    {
        using var mirror = await Mirror.StartAsync();
        var stranger = await mirror.Listening.OpenAsync(path: "/mirror");

        await Listening.SendAsync(stranger, new byte[40]);

        Assert.Empty(await Listening.DrainAsync(stranger));
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
    }

    [Fact]
    public async Task A_silent_connection_is_closed()
    {
        using var mirror = await Mirror.StartAsync(
            new ListenerLimits { ProofTimeout = TimeSpan.FromMilliseconds(300) });
        var silent = await mirror.Listening.OpenAsync(path: "/mirror");

        Assert.Empty(await Listening.DrainAsync(silent));

        Assert.True(mirror.Mirroring.CanBind);
    }

    [Fact]
    public async Task First_packets_over_the_unproven_budget_are_not_opened()
    {
        using var mirror = await Mirror.StartAsync(
            // The pen session's two packets before it is proven, and nothing more.
            new ListenerLimits { UnprovenBurstPerAddress = 2, UnprovenPerSecondPerAddress = 0 });

        await mirror.OpenSocketAsync();
        await Listening.SendAsync(mirror.Socket, mirror.Answer());

        await mirror.ClosedAsync();
        Assert.True(mirror.Mirroring.CanBind);
    }

    [Fact]
    public async Task A_picture_that_cannot_be_made_is_told_apart_from_a_problem_with_the_pen()
    {
        var pen = new ConcurrentQueue<Exception>();
        var mirroring = new ConcurrentQueue<Exception>();
        using var mirror = await Mirror.StartAsync(onError: pen.Enqueue, failed: mirroring.Enqueue);
        mirror.Pictures.Fails = true;

        await mirror.OpenAsync();
        await mirror.ClosedAsync();

        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        // The connection is cut first and the failure told after it, so the iPad can see the end before the report.
        await Listening.Eventually(() => !mirroring.IsEmpty || !pen.IsEmpty);
        Assert.IsType<InvalidOperationException>(Assert.Single(mirroring));
        Assert.Empty(pen);
        Assert.True(mirror.Mirroring.Agreement.IsEnded);
    }

    /// <summary>What a source does as its thread's last call may fail. By then the mirroring is over.</summary>
    [Theory]
    [InlineData("a picture fails", false)]
    [InlineData("a picture fails", true)]
    [InlineData("the source stays", false)]
    [InlineData("the source stays", true)]
    [InlineData("the connection is cut", false)]
    [InlineData("the connection is cut", true)]
    public async Task The_threads_last_call_comes_after_every_end_and_hides_nothing(string end, bool throws)
    {
        var failed = new ConcurrentQueue<Exception>();
        // One for the pen and one for the pictures.
        using var mirror = await Mirror.StartAsync(new() { MaxWebSocketsPerAddress = 2 }, failed: failed.Enqueue);
        var calls = new ConcurrentQueue<(bool IsEnded, bool IsDisposed)>();
        mirror.Pictures.Fails = end == "a picture fails";
        mirror.Pictures.StaysOpen = end == "the source stays";
        mirror.Pictures.AtThreadsEnd = () =>
        {
            calls.Enqueue((mirror.Mirroring.IsEnded, mirror.Pictures.IsDisposed));
            if (throws)
                throw new NotSupportedException("The last call broke");
        };

        await mirror.OpenAsync();
        if (!mirror.Pictures.Fails)
            await mirror.ReceiveAsync();
        if (mirror.Pictures.StaysOpen)
        {
            mirror.Pictures.Loses = PictureLoss.Unknown;
            await mirror.AnswerAsync();
            mirror.Later(100);
        }
        else if (!mirror.Pictures.Fails)
        {
            mirror.Socket.Abort();
        }

        await Listening.Eventually(() => !calls.IsEmpty);
        Assert.Equal((true, true), Assert.Single(calls));
        // The place is free again.
        var head = "";
        var patience = Listening.Patience();
        while (!head.StartsWith("HTTP/1.1 101", StringComparison.Ordinal))
        {
            await Task.Delay(10, patience);
            (var tcp, head) = await mirror.Listening.UpgradeAsync();
            using (tcp)
            {
            }
        }

        Assert.DoesNotContain(failed, failure => failure is NotSupportedException);
        if (mirror.Pictures.Fails)
            Assert.Equal("No encoder.", Assert.Single(failed).Message);
    }

    [Fact]
    public async Task A_slow_picture_does_not_put_off_the_next_one()
    {
        using var mirror = await Mirror.StartAsync();
        var world = mirror.Listening.World;
        mirror.Pictures.WhileMaking = () => world.NowMicros += 10 * Ms;
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();

        // 17 ms after the first was begun, 7 ms after it was sealed: 60 a second counts from the beginning.
        world.NowMicros += 7 * Ms;

        await mirror.ReceiveAsync();
        Assert.Equal(2, mirror.Pictures.Made);
    }

    [Fact]
    public async Task A_screen_that_changes_only_outside_the_area_is_read_60_times_a_second_at_most()
    {
        using var mirror = await Mirror.StartAsync();
        // It says each time that there may be something new, and then that there isn't.
        mirror.Pictures.IsStill = true;
        await mirror.OpenAsync();
        await Listening.Eventually(() => mirror.Pictures.Asked > 0);

        for (var reads = 1; reads < 5; reads++)
        {
            // The clock stands still, and the sender has many turns.
            await Task.Delay(Settle, Listening.Patience());
            Assert.Equal(reads, mirror.Pictures.Asked);
            mirror.Later(16);
            await Task.Delay(Settle, Listening.Patience());
            Assert.Equal(reads, mirror.Pictures.Asked);
            mirror.Later(1);
            await Listening.Eventually(() => mirror.Pictures.Asked > reads);
        }
    }

    [Fact]
    public async Task A_change_in_the_area_goes_out_at_the_next_read_and_nothing_puts_that_off()
    {
        using var mirror = await Mirror.StartAsync();
        var isEven = true;
        // Every second read finds something new in the area.
        mirror.Pictures.WhileDrawing = () => mirror.Pictures.IsStill = isEven = !isEven;
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();

        for (var pictures = 1; pictures < 5; pictures++)
        {
            Assert.Equal(pictures, mirror.Pictures.Made);
            mirror.Later(17);
            await Listening.Eventually(() => mirror.Pictures.Asked == 2 * pictures);
            await Task.Delay(Settle, Listening.Patience());
            // Nothing new, and no second read in the same turn.
            Assert.Equal((2 * pictures, pictures), (mirror.Pictures.Asked, mirror.Pictures.Made));

            // 17 ms after the read, not after more than that.
            mirror.Later(17);
            await mirror.ReceiveAsync();
            await mirror.AnswerAsync();
        }
    }

    [Fact]
    public async Task A_change_after_a_quiet_time_goes_out_at_once()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        mirror.Pictures.HasNothingNew = true;
        mirror.Later(100);
        await Task.Delay(Settle, Listening.Patience());

        // The clock stands still from here.
        mirror.Pictures.HasNothingNew = false;

        await mirror.ReceiveAsync();
        Assert.Equal(2, mirror.Pictures.Asked);
    }

    [Fact]
    public async Task The_given_timer_paces_the_pictures_and_goes_with_the_connection()
    {
        using var turns = new AutoResetEvent(false);
        using var mirror = await Mirror.StartAsync(turns: () => turns);
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();

        mirror.Listening.Server.Pause();

        await Listening.Eventually(() => turns.SafeWaitHandle.IsClosed);
    }

    [Theory]
    [InlineData((int)PictureLoss.Unknown)]
    [InlineData((int)PictureLoss.ModeChanged)]
    [InlineData((int)PictureLoss.FullScreenProgram)]
    [InlineData((int)PictureLoss.AdministratorPrompt)]
    [InlineData((int)PictureLoss.NotStarted)]
    public async Task A_source_that_loses_its_access_ends_it_whatever_the_reason(int reason)
    {
        var lost = new ConcurrentQueue<PictureLoss>();
        var failed = new ConcurrentQueue<Exception>();
        using var mirror = await Mirror.StartAsync(failed: failed.Enqueue, lost: lost.Enqueue);
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        var made = mirror.Pictures.Made;
        var told = new ConcurrentQueue<Core.LogEvent>();
        mirror.Listening.Server.Happened = told.Enqueue;

        mirror.Pictures.Loses = (PictureLoss)reason;
        mirror.Later(20);

        await mirror.ClosedAsync();
        // The reason comes after the end, because it looks at the monitor first.
        await Listening.Eventually(() => !lost.IsEmpty);
        Assert.Equal([Core.LogEvent.ScreenTaken], told);
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        Assert.True(mirror.Mirroring.IsEnded);
        Assert.InRange(mirror.Pictures.Made, made, made + 1);
        Assert.Equal([(PictureLoss)reason], lost);
        Assert.Empty(failed);
        // It isn't asked again, and access that comes back starts nothing. The pen goes on.
        var asked = mirror.Pictures.Asked;
        mirror.Pictures.Loses = null;
        mirror.Later(1_000);
        Assert.Equal(asked, mirror.Pictures.Asked);
        Assert.Null(mirror.Listening.Server.CurrentMirroring);
        await mirror.DrawAsync();
    }

    [Theory]
    [InlineData("while drawing")]
    [InlineData("while waiting")]
    [InlineData("while catching up")]
    public async Task A_loss_with_another_monitor_is_that_monitors_and_waits_for_no_look_at_it(string when)
    {
        var lost = new ConcurrentQueue<PictureLoss>();
        var changes = new ConcurrentQueue<bool>();
        var told = new ConcurrentQueue<Core.LogEvent>();
        using var isAsked = new ManualResetEventSlim();
        using var answers = new ManualResetEventSlim();
        using var mirror = await Mirror.StartAsync(lost: lost.Enqueue, monitorChanged: changes.Enqueue);
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        // Sent isn't read: before that the PC doesn't know that the iPad showed the picture, and says so rightly.
        await Listening.Eventually(() => mirror.Mirroring.Agreement.HasShown);
        var (server, world) = (mirror.Listening.Server, mirror.Listening.World);
        server.Happened = told.Enqueue;
        mirror.WhileReaching = () =>
        {
            isAsked.Set();
            Assert.True(answers.Wait(TimeSpan.FromSeconds(30)));
        };
        world.Reach = world.Reach!.Value with { Monitor = world.Reach.Value.Monitor with { Device = "two" } };

        switch (when)
        {
            case "while drawing":
                mirror.Pictures.Loses = PictureLoss.ModeChanged;
                world.NowMicros += 20 * Ms;
                break;
            case "while waiting":
                mirror.Pictures.LosesWaiting = PictureLoss.ModeChanged;
                world.NowMicros += 20 * Ms;
                break;
            default:
                // At the next turn. No picture is due, which would look at the monitor itself.
                mirror.Pictures.LosesCatchingUp = PictureLoss.Unknown;
                break;
        }

        Assert.True(isAsked.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

        // Windows hasn't answered yet, and all has ended: the yes, the connection and the source.
        Assert.False(server.IsMirroringAgreed);
        Assert.True(mirror.Mirroring.IsEnded);
        Assert.True(mirror.Pictures.IsDisposed);
        await mirror.ClosedAsync();
        Assert.Empty(told);
        // Nor does a reason that comes meanwhile take its place.
        server.StopPictures();
        answers.Set();

        await Listening.Eventually(() => !changes.IsEmpty);
        Assert.Equal([Core.LogEvent.ScreenMonitorChanged], told);
        Assert.Equal([true], changes);
        Assert.Empty(lost);
    }

    /// <summary>As with an administrator prompt: the picture is gone, and Windows says nothing about the monitor.</summary>
    [Fact]
    public async Task A_loss_with_a_monitor_that_cannot_be_read_keeps_its_own_reason()
    {
        var lost = new ConcurrentQueue<PictureLoss>();
        var changes = new ConcurrentQueue<bool>();
        var told = new ConcurrentQueue<Core.LogEvent>();
        using var mirror = await Mirror.StartAsync(lost: lost.Enqueue, monitorChanged: changes.Enqueue);
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        mirror.Listening.Server.Happened = told.Enqueue;

        // In this order: no picture is due before the time goes on, and the source is asked for one before the monitor is.
        // Without a tick, which would look at the monitor first.
        mirror.Pictures.Loses = PictureLoss.AdministratorPrompt;
        mirror.Listening.World.Reach = null;
        mirror.Listening.World.NowMicros += 20 * Ms;

        await Listening.Eventually(() => !lost.IsEmpty || !changes.IsEmpty);
        Assert.Equal([PictureLoss.AdministratorPrompt], lost);
        Assert.Equal([Core.LogEvent.ScreenTaken], told);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task A_loss_after_another_end_is_no_news()
    {
        var lost = new ConcurrentQueue<PictureLoss>();
        using var mirror = await Mirror.StartAsync(lost: lost.Enqueue);
        mirror.Pictures.WhileDrawing = () =>
        {
            mirror.Listening.Server.StopPictures();
            mirror.Pictures.Loses = PictureLoss.Unknown;
        };

        await mirror.OpenAsync();

        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        Assert.Empty(lost);
    }

    [Theory]
    [InlineData(0f, 0f, 1f, 1f)]
    [InlineData(0.2f, 0.25f, 0.75f, 0.75f)]
    [InlineData(0.25f, 0.25f, 0.75f, 0.76f)]
    public async Task A_picture_from_outside_the_agreed_area_is_never_sent(
        float left, float top, float right, float bottom)
    {
        var failed = new ConcurrentQueue<Exception>();
        var monitor = new PenRegion(0, 0, 1920, 1080);
        var agreed = new MirrorScope(new MonitorPlace("one", monitor, 0), new PenRegion(480, 270, 960, 540));
        using var mirror = await Mirror.StartAsync(failed: failed.Enqueue, agreed: agreed);
        mirror.Pictures.Header = agreed.Header(1, agreed.Area, 64, 48);
        await mirror.OpenAsync();
        Assert.True(PictureCodec.TryDecode(await mirror.ReceiveAsync(), out var picture, out _, out _));
        Assert.Equal(new PictureHeader(1, 64, 48, 0.25f, 0.25f, 0.75f, 0.75f), picture);
        Assert.Equal(agreed, mirror.Pictures.Agreed);

        mirror.Pictures.Header = new PictureHeader(1, 64, 48, left, top, right, bottom);
        await mirror.AnswerAsync();
        mirror.Later(20);

        await mirror.NoPictureUntilClosedAsync();
        await Listening.Eventually(() => !failed.IsEmpty);
        Assert.True(mirror.Mirroring.IsEnded);
    }

    [Theory]
    [InlineData("another resolution")]
    [InlineData("another place")]
    [InlineData("a rotation")]
    [InlineData("another monitor")]
    [InlineData("a smaller area")]
    [InlineData("unknown")]
    [InlineData("a lock")]
    public async Task A_picture_that_was_being_made_when_the_screen_changed_is_never_sent(string change)
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        var made = mirror.Pictures.Made;
        var world = mirror.Listening.World;
        var agreed = world.Reach!.Value;
        var monitor = agreed.Monitor;
        // While it is compressed. No tick comes after it that would look at the screen.
        mirror.Pictures.WhileMaking = () =>
        {
            world.IsOpen = change != "a lock";
            world.Reach = change switch
            {
                "another resolution" => agreed with { Monitor = monitor with { Edges = new PenRegion(0, 0, 1280, 720) } },
                "another place" => agreed with { Monitor = monitor with { Edges = new PenRegion(1, 0, 1920, 1080) } },
                "a rotation" => agreed with { Monitor = monitor with { RotationDeg = 180 } },
                "another monitor" => agreed with { Monitor = monitor with { Device = "two" } },
                "a smaller area" => agreed with { Area = new PenRegion(0, 0, 960, 540) },
                "unknown" => null,
                _ => agreed,
            };
        };

        mirror.Later(20);

        await mirror.NoPictureUntilClosedAsync();
        Assert.Equal(made + 1, mirror.Pictures.Made);
        Assert.True(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task A_source_with_nothing_new_is_not_asked_to_draw_and_the_connection_stays()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.HasNothingNew = true;
        await mirror.OpenAsync();

        await mirror.BeatAsync(1_000);

        Assert.Equal([2], await mirror.ReceiveAsync());
        Assert.Equal(0, mirror.Pictures.Asked);
        Assert.False(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task A_source_that_loses_its_access_while_it_waits_ends_it_too()
    {
        var lost = new ConcurrentQueue<PictureLoss>();
        using var mirror = await Mirror.StartAsync(lost: lost.Enqueue);
        mirror.Pictures.WhileWaiting = () => mirror.Pictures.LosesWaiting = PictureLoss.ModeChanged;

        await mirror.OpenAsync();

        await mirror.ClosedAsync();
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        // The reason comes after the end.
        await Listening.Eventually(() => !lost.IsEmpty);
        Assert.Equal([PictureLoss.ModeChanged], lost);
        Assert.Equal(0, mirror.Pictures.Asked);
        Assert.True(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task While_answers_are_awaited_the_source_still_looks_for_what_was_missed()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        mirror.Later(20);
        await mirror.ReceiveAsync();
        var before = mirror.Pictures.CaughtUp;

        // Two answers are open, so no picture is made.
        await Listening.Eventually(() => mirror.Pictures.CaughtUp > before + 2);

#if DEBUG
        Assert.DoesNotContain("Full reads", mirror.Timings.Text(), StringComparison.Ordinal);
        mirror.Pictures.Finds = true;
        await Listening.Eventually(
            () => mirror.Timings.Text().Contains("had not named: 100 %", StringComparison.Ordinal));
#endif
        Assert.Equal(2, mirror.Pictures.Made);
    }

    [Fact]
    public async Task A_source_that_loses_its_access_while_it_looks_again_ends_it_too()
    {
        var lost = new ConcurrentQueue<PictureLoss>();
        using var mirror = await Mirror.StartAsync(lost: lost.Enqueue);
        mirror.Pictures.LosesCatchingUp = PictureLoss.Unknown;

        await mirror.OpenAsync();

        // The one picture may still arrive, but nothing promises it: the connection is cut at once, not closed politely.
        await mirror.ClosedAsync();
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        // The reason comes after the end.
        await Listening.Eventually(() => !lost.IsEmpty);
        Assert.Equal([PictureLoss.Unknown], lost);
        Assert.Equal(1, mirror.Pictures.Made);
        Assert.True(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task A_wait_that_hangs_keeps_no_picture_in_memory_after_the_end()
    {
        using var mirror = await Mirror.StartAsync();
        using var hanging = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        mirror.Pictures.WhileWaiting = () =>
        {
            hanging.Set();
            release.Wait(Listening.Patience());
        };
        mirror.Later(20);
        await Listening.Eventually(() => hanging.IsSet);
        Assert.True(mirror.Mirroring.Buffers.Packet.AsSpan().ContainsAnyExcept((byte)0));
        Assert.Equal(0, mirror.Pictures.Cleared);
        var asked = mirror.Pictures.Asked;

        mirror.Listening.Server.StopPictures();

        await mirror.ClosedAsync();
        await Listening.Eventually(() => mirror.Pictures.Cleared > 0);
        AssertEmpty(mirror.Mirroring.Buffers);
        Assert.False(mirror.Pictures.IsDisposed);
        // What Windows gives after all is not drawn.
        release.Set();
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        Assert.Equal(asked, mirror.Pictures.Asked);
        AssertEmpty(mirror.Mirroring.Buffers);
    }

    [Fact]
    public async Task Waiting_for_the_screen_is_not_time_that_a_picture_took()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.WhileWaiting = () => mirror.Listening.World.NowMicros += 50 * Ms;

        await mirror.OpenAsync();

        await mirror.ReceiveAsync();
#if DEBUG
        await Listening.Eventually(() => mirror.Timings.Text().Contains("Send", StringComparison.Ordinal));
        var make = mirror.Timings.Text().Split('\n').Single(line => line.StartsWith("Make", StringComparison.Ordinal));
        Assert.Contains("p95 0.", make, StringComparison.Ordinal);
#endif
        // And 60 a second counts from when it was there, not from when the waiting began. The clock stands still since.
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(1, mirror.Pictures.Asked);
    }

    [Fact]
    public async Task The_first_backdrop_goes_right_after_the_first_picture_though_the_view_keeps_changing()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.Header = View;
        mirror.Pictures.Need = BackdropNeed.Missing;
        await mirror.OpenAsync();
        // Not before a picture of the view: the source says so.
        Assert.Equal(View, await mirror.PictureAsync());

        mirror.Later(17);

        Assert.Equal(Whole, await mirror.PictureAsync());
        // Two are on their way, so nothing more.
        mirror.Later(17);
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal((1, 1), (mirror.Pictures.Made, mirror.Pictures.Backdrops));
        await mirror.AnswerAsync();
        Assert.Equal(View, await mirror.PictureAsync());
        await mirror.AnswerAsync();
        await mirror.AnswerAsync();
        await Listening.Eventually(mirror.IsAnswered);
#if DEBUG
        // The iPad's answer to a backdrop is no answer to a picture.
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(2, mirror.Timings.CountOf(MirrorStage.Answered));
#endif
    }

    [Theory]
    [InlineData(true)] // Windows tells of a change, and it is outside the view.
    [InlineData(false)] // Nothing changes any more.
    public async Task A_newer_backdrop_goes_only_when_the_view_has_nothing_new_and_nothing_waits(bool isAsked)
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.Header = View;
        mirror.Pictures.Need = BackdropNeed.Stale;
        await mirror.OpenAsync();
        // Later() moves the clock by 100 ms at a time, and each step may bring a picture. So one step, then one picture.
        for (var i = 0; i < 15; i++)
        {
            Assert.Equal(View, await mirror.PictureAsync());
            await mirror.AnswerAsync();
            mirror.Later(100);
        }

        Assert.Equal(View, await mirror.PictureAsync());
        Assert.Equal(0, mirror.Pictures.Backdrops);
        (mirror.Pictures.IsStill, mirror.Pictures.HasNothingNew) = (isAsked, !isAsked);
        mirror.Later(100);
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(0, mirror.Pictures.Backdrops);

        await mirror.AnswerAsync();
        // Else the look at 20 ms can come before the answer, and this clock never brings another. A backdrop that is due at
        // once is on its way already.
        await Listening.Eventually(() => mirror.IsAnswered() || mirror.Pictures.Backdrops > 0);
        // The last look took a turn only if there was something to look at. Without one the backdrop is due at once.
        if (isAsked)
            mirror.Later(20);

        Assert.Equal(Whole, await mirror.PictureAsync());
        await mirror.AnswerAsync();
        mirror.Later(480);
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(1, mirror.Pictures.Backdrops);
        mirror.Later(20);
        Assert.Equal(Whole, await mirror.PictureAsync());
        mirror.Pictures.Need = BackdropNeed.None;
        await mirror.AnswerAsync();
        mirror.Later(600);
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(2, mirror.Pictures.Backdrops);
    }

    [Theory]
    [InlineData("a lock")]
    [InlineData("another monitor")]
    [InlineData("the end")]
    [InlineData("outside the agreed area")]
    public async Task A_backdrop_is_held_back_by_all_that_holds_back_a_picture(string change)
    {
        using var mirror = await Mirror.StartAsync(failed: _ => { });
        var world = mirror.Listening.World;
        mirror.Pictures.Header = View;
        await mirror.OpenAsync();
        await mirror.PictureAsync();
        await mirror.AnswerAsync();
        mirror.Pictures.HasNothingNew = true;
        mirror.Pictures.WhileMakingBackdrop = () =>
        {
            world.IsOpen = change != "a lock";
            if (change == "another monitor")
                world.Reach = null;
            if (change == "the end")
                mirror.Mirroring.Mark();
            if (change == "outside the agreed area")
                mirror.Pictures.BackdropHeader = Whole with { Right = 1.5f };
        };
        mirror.Pictures.Need = BackdropNeed.Stale;

        mirror.Later(20);

        await mirror.NoPictureUntilClosedAsync();
        Assert.Equal(1, mirror.Pictures.Backdrops);
        Assert.True(mirror.Mirroring.IsEnded);
        await Listening.Eventually(() => mirror.Pictures.IsDisposed);
        AssertEmpty(mirror.Mirroring.Buffers);
    }

    [Fact]
    public async Task A_picture_of_no_view_is_not_sent()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.Header = View with { View = 0 };
        await mirror.OpenAsync();
        await Listening.Eventually(() => mirror.Pictures.Made > 0);

        mirror.Later(1_000);

        Assert.Equal([2], await mirror.ReceiveAsync());
        Assert.False(mirror.Mirroring.Agreement.HasShown);
        Assert.False(mirror.Mirroring.IsEnded);
    }

    [Fact]
    public async Task Newer_backdrops_wait_for_the_pen_and_the_first_one_does_not()
    {
        using var mirror = await Mirror.StartAsync();
        var world = mirror.Listening.World;
        world.Pressing01 = 0.5f;
        world.LastInputUs = world.NowMicros;
        mirror.Pictures.Header = View;
        mirror.Pictures.Need = BackdropNeed.Missing;
        await mirror.OpenAsync();
        Assert.Equal(View, await mirror.PictureAsync());
        await mirror.AnswerAsync();
        mirror.Pictures.HasNothingNew = true;
        mirror.Later(20);
        Assert.Equal(Whole, await mirror.PictureAsync());
        await mirror.AnswerAsync();
        mirror.Pictures.Need = BackdropNeed.Stale;

        // It rests on the glass, and nothing was told to Windows for a while.
        world.LastInputUs = world.NowMicros - (5_000 * Ms);
        mirror.Later(600);
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(1, mirror.Pictures.Backdrops);
        // It is raised.
        (world.Pressing01, world.LastInputUs) = (null, world.NowMicros);
        mirror.Later(300);
        await Task.Delay(Settle, Listening.Patience());
        Assert.Equal(1, mirror.Pictures.Backdrops);

        mirror.Later(700);

        Assert.Equal(Whole, await mirror.PictureAsync());
    }

    [Fact]
    public async Task The_pen_stays_held_after_a_pause_until_the_iPad_has_shown_the_view_and_not_a_backdrop()
    {
        using var mirror = await Mirror.StartAsync();
        var agreement = mirror.Mirroring.Agreement;
        var world = mirror.Listening.World;
        mirror.Pictures.Header = View;
        await mirror.OpenAsync();
        Assert.Equal(View, await mirror.PictureAsync());
        await mirror.AnswerAsync();
        mirror.Pictures.HasNothingNew = true;
        for (var second = 0; second < 10 * 60 && !agreement.IsPaused(world.NowMicros + (1_000 * Ms)); second++)
        {
            await mirror.BeatAsync(1_000, touches: false);
            Assert.Equal([2], await mirror.ReceiveAsync());
            await mirror.AnswerAsync();
        }

        mirror.Later(1_000);
        Assert.Equal([3], await mirror.ReceiveAsync());
        await mirror.AnswerAsync();
        // The touch must come after the PC knows that the iPad is dark, and that is another connection.
        await Task.Delay(Settle, Listening.Patience());
        mirror.Pictures.Need = BackdropNeed.Stale;
        await mirror.PongAsync();
        await mirror.TouchAsync();

        // A mistake of the source, which gives no picture of the view first.
        Assert.Equal(Whole, await mirror.PictureAsync());
        mirror.Pictures.Need = BackdropNeed.None;
        await mirror.AnswerAsync();
        await Listening.Eventually(mirror.IsAnswered);

        Assert.True(agreement.HoldsInput(world.NowMicros));
        mirror.Pictures.HasNothingNew = false;
        mirror.Later(20);
        Assert.Equal(View, await mirror.PictureAsync());
        await mirror.AnswerAsync();
        await Listening.Eventually(() => !agreement.HoldsInput(world.NowMicros));
    }

    private static readonly PictureHeader View = new(3, 64, 48, 0.25f, 0.25f, 0.75f, 0.75f);
    private static readonly PictureHeader Whole = new(0, 32, 24, 0, 0, 1, 1);

    /// <summary>Pictures without a screen or a drawing: eight bytes that stand for a JPEG.</summary>
    private sealed class FakePictures : INamedPictureSource
    {
        private int _cleared;

        public bool HasNothingNew { get; set; }

#if DEBUG
        public PictureFacts Facts { get; set; }

        public bool KnowsView { get; set; } = true;
#endif

        public Action? WhileWaiting { get; set; }

        /// <summary>As <see cref="Loses"/>, while it waits.</summary>
        public PictureLoss? LosesWaiting { get; set; }

        public int Cleared => Volatile.Read(ref _cleared);

        public bool WaitForChange(out PictureLoss? loss)
        {
            WhileWaiting?.Invoke();
            loss = LosesWaiting;
            return loss is null && !HasNothingNew;
        }

        private int _caughtUp;

        /// <summary>How often it was asked to look at all of the last picture again.</summary>
        public int CaughtUp => Volatile.Read(ref _caughtUp);

        /// <summary>As <see cref="Loses"/>, while it looks again after a picture was made.</summary>
        public PictureLoss? LosesCatchingUp { get; set; }

        /// <summary>What it found, or null when it wasn't due.</summary>
        public bool? Finds { get; set; }

        public bool? CatchUp(long nowUs, out PictureLoss? loss)
        {
            Interlocked.Increment(ref _caughtUp);
            loss = Made > 0 ? LosesCatchingUp : null;
            return Finds;
        }

        public void Clear() => Interlocked.Increment(ref _cleared);

        public static string WhatItShows => "Eight bytes.";

        public static readonly byte[] Jpeg = [0xFF, 0xD8, 1, 2, 3, 4, 0xFF, 0xD9];

        private volatile bool _isStill;
        private volatile bool _isDisposed;
        private int _made;
        private int _asked;

        public bool IsStill
        {
            get => _isStill;
            set => _isStill = value;
        }

        public bool IsDisposed => _isDisposed;

        public int Made => Volatile.Read(ref _made);

        public bool Fails { get; set; }

        public bool IsLarge { get; set; }

        /// <summary>How often a source was made.</summary>
        public int Opened { get; set; }

        public Action? WhileMaking { get; set; }

        /// <summary>What the source was made for.</summary>
        public MirrorScope? Agreed { get; set; }

        /// <summary>What the pictures claim to be, or null for one of the whole monitor.</summary>
        public PictureHeader? Header { get; set; }

        /// <summary>Why the source has lost its access, or null while it has it.</summary>
        public PictureLoss? Loses { get; set; }

        public Action? WhileDrawing { get; set; }

        public int Asked => Volatile.Read(ref _asked);

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            Interlocked.Increment(ref _asked);
            WhileDrawing?.Invoke();
            loss = Loses;
            return loss is null && !IsStill;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
        {
            if (Fails)
                throw new InvalidOperationException("No encoder.");
            WhileMaking?.Invoke();
            Interlocked.Increment(ref _made);
            picture = Header ?? new PictureHeader(1, 64, 48, 0, 0, 1, 1);
            jpeg = IsLarge ? new byte[PictureSizes.MaxJpegBytes] : Jpeg;
            return true;
        }

        private int _backdrops;
        private volatile BackdropNeed _need;

        /// <summary>What it says once it has made a picture.</summary>
        public BackdropNeed Need
        {
            get => _need;
            set => _need = value;
        }

        public int Backdrops => Volatile.Read(ref _backdrops);

        public Action? WhileMakingBackdrop { get; set; }

        public PictureHeader BackdropHeader { get; set; } = Whole;

        public BackdropNeed Backdrop => Made > 0 ? Need : BackdropNeed.None;

        public bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
        {
            WhileMakingBackdrop?.Invoke();
            if (Need == BackdropNeed.Missing)
                Need = BackdropNeed.None;
            (picture, jpeg) = (BackdropHeader, Jpeg);
            Interlocked.Increment(ref _backdrops);
            return true;
        }

        // Each mirroring has its own thread, and the tests run side by side.
        [ThreadStatic]
        private static FakePictures? _onThisThread;

        /// <summary>The thread's last call.</summary>
        public Action? AtThreadsEnd { get; set; }

        /// <summary>It can't be disposed.</summary>
        public bool StaysOpen { get; set; }

        public void OpenHere() => _onThisThread = this;

        public static void EndThread() => _onThisThread?.AtThreadsEnd?.Invoke();

        public void Dispose()
        {
            _isDisposed = true;
            if (StaysOpen)
                throw new InvalidOperationException("It stays.");
        }
    }

    /// <summary>A pen session that was offered a mirroring, and the iPad's end of the picture connection.</summary>
    private sealed class Mirror : IDisposable
    {
        private readonly PictureChannel _channel;
        private ClientWebSocket _pen;
        private readonly TestClient _client;
        private readonly byte[] _buffer = new byte[PictureChannel.MaxFromAgentBytes];
        private ulong _received;
        private uint _seq;

        private Mirror(
            Listening listening, ClientWebSocket pen, TestClient client, Message.MirrorOffer offer,
            FakePictures pictures)
        {
            (Listening, _pen, _client, Pictures) = (listening, pen, client, pictures);
            _channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
            Mirroring = listening.Server.CurrentMirroring!;
        }

        public Listening Listening { get; }

        public FakePictures Pictures { get; }

#if DEBUG
        public MirrorTimings Timings => Listening.Server.MirrorTimings!;
#endif

        public Mirroring Mirroring { get; }

        /// <summary>Runs while the monitor is read.</summary>
        public Action? WhileReaching { get; set; }

        public ClientWebSocket Socket { get; private set; } = null!;

        public static async Task<Mirror> StartAsync(
            ListenerLimits? limits = null, Action<Exception>? onError = null, Action<Exception>? failed = null,
            Func<WaitHandle>? turns = null, Action<PictureLoss>? lost = null, MirrorScope? agreed = null,
            Func<bool>? signSaysSeen = null, TiledPictures? tiled = null, bool takesTiles = true,
            Func<bool>? isWatched = null, Action<bool>? monitorChanged = null)
        {
            var listening = new Listening(limits, onError: onError, isWatched: isWatched);
            var pictures = new FakePictures();
            Mirror? mirror = null;
#if DEBUG
            listening.Server.MirrorTimings = new MirrorTimings();
#endif
            listening.World.Reach = agreed ?? listening.World.Reach;
            listening.Server.EnableMirroring(
                scope =>
                {
                    pictures.OpenHere();
                    pictures.Agreed = scope;
                    pictures.Opened++;
                    return pictures;
                },
                () =>
                {
                    mirror?.WhileReaching?.Invoke();
                    return listening.World.Reach;
                },
                signSaysSeen, failed, turns, lost, monitorChanged);
            if (tiled is not null)
            {
                // For a test that asks for a header before it is opened.
                tiled.Agreed = listening.World.Reach!.Value;
                listening.Server.EnableMirroring(
                    scope =>
                    {
                        tiled.Agreed = scope;
                        return tiled;
                    },
                    () => listening.World.Reach, signSaysSeen, failed, turns, lost);
            }

            var capabilities = tiled is not null && takesTiles ? Message.Hello.TakesTiles : default;
            // Past the first second, during which the pen is withheld and nothing is offered.
            for (var i = 0; i < 20; i++)
                listening.Server.Tick();
            var (pen, client) = await listening.ActivateAsync();
            await Listening.SendAsync(pen, client.Seal(seq => new Message.Hello(
                seq, 0, 0, ClientKind.Web, capabilities, 1024, 768)));
            _ = await MessageAsync<Message.HelloAck>();
            Assert.True(listening.Server.AnswerMirroring(listening.Server.AskToMirror()!, show: true));
            var offer = await MessageAsync<Message.MirrorOffer>();
            return mirror = new Mirror(listening, pen, client, offer, pictures);

            async Task<T> MessageAsync<T>()
                where T : Message
            {
                while (true)
                {
                    client.Send((await Listening.ReceiveAsync(pen))!);
                    if (client.Messages().OfType<T>().SingleOrDefault() is { } message)
                        return message;
                }
            }
        }

        public async Task OpenSocketAsync(int? receiveBytes = null, IPAddress? from = null) =>
            Socket = await Listening.OpenAsync(from, "/mirror", receiveBytes);

        /// <summary>The pen's session goes on over another connection. Returns once the server has heard it there.</summary>
        /// <returns>The packet that said so.</returns>
        public async Task<byte[]> MoveAsync(IPAddress to)
        {
            _pen = await Listening.OpenAsync(to);
            var now = (ulong)Listening.World.NowMicros;
            var ping = _client.Seal(seq => new Message.Ping(seq, now));
            await Listening.SendAsync(_pen, ping);
            Assert.IsType<Message.Pong>(_client.Open((await Listening.ReceiveAsync(_pen))!));
            return ping;
        }

        /// <summary>The iPad says something over the pen's connection.</summary>
        public Task SayAsync(Func<uint, Message> create) => Listening.SendAsync(_pen, _client.Seal(create));

        public void LosePen() => _pen.Abort();

        public async Task OpenAsync()
        {
            await OpenSocketAsync();
            await AnswerAsync();
        }

        /// <summary>The next <c>PictureShown</c>: 0 to open, then one more for each received packet.</summary>
        public byte[] Answer()
        {
            Span<byte> message = stackalloc byte[Codec.MaxMessageBytes];
            var shown = _seq++;
            Assert.True(shown <= _received, "An answer to a packet that didn't come");
            var length = Codec.Encode(new Message.PictureShown(shown, shown), message);
            var packet = new byte[Datagram.MaxBytes];
            Assert.True(_channel.TrySeal(message[..length], packet, out var sealedLength));
            return packet[..sealedLength];
        }

        public Task AnswerAsync() => Listening.SendAsync(Socket, Answer());

        public async Task<byte[]> ReceiveAsync()
        {
            var length = 0;
            while (true)
            {
                var part = await Socket.ReceiveAsync(_buffer.AsMemory(length), Listening.Patience());
                Assert.Equal(WebSocketMessageType.Binary, part.MessageType);
                length += part.Count;
                if (part.EndOfMessage)
                    break;
            }

            var inside = new byte[PictureCodec.MaxBytes];
            Assert.True(_channel.TryOpen(_buffer.AsSpan(0, length), inside, out var insideLength));
            _received++;
            return inside[..insideLength];
        }

        /// <summary>What the pen's connection still gets until it closes.</summary>
        public async Task<List<Message>> RestOfPenAsync()
        {
            foreach (var packet in await Listening.DrainAsync(_pen))
                _client.Send(packet);
            return _client.Messages();
        }

        /// <summary>The next picture's header. Keep-alives before it are answered.</summary>
        public async Task<PictureHeader> PictureAsync()
        {
            while (true)
            {
                Assert.True(PictureCodec.TryDecode(await ReceiveAsync(), out var picture, out _, out _));
                if (picture is { } header)
                    return header;
                await AnswerAsync();
            }
        }

        /// <summary>Reads until the connection is gone, and fails at the first picture that still comes.</summary>
        public async Task NoPictureUntilClosedAsync()
        {
            try
            {
                while (true)
                {
                    var inside = await ReceiveAsync();
                    // At once: a connection that sends what it mustn't may stay open as well.
                    if (TilesCodec.IsTiles(inside))
                        Assert.Fail("Tiles were sent though a check before the sealing had to refuse them");
                    Assert.True(PictureCodec.TryDecode(inside, out var picture, out _, out _));
                    if (picture is not null)
                        Assert.Fail("A picture was sent though a check before the sealing had to refuse it");
                }
            }
            catch (WebSocketException)
            {
                // Closed, as it should be.
            }
        }

        /// <summary>Reads until the connection is gone.</summary>
        public async Task ClosedAsync()
        {
            try
            {
                while ((await Socket.ReceiveAsync(_buffer.AsMemory(), Listening.Patience())).MessageType
                    != WebSocketMessageType.Close)
                {
                }
            }
            catch (WebSocketException)
            {
                // Aborted: closed all the same.
            }
        }

        /// <summary>Time passes, with the ticks of the app: a second without one would count as a sleep.</summary>
        public void Later(long ms)
        {
            for (var left = ms; left > 0; left -= 100)
            {
                Listening.World.NowMicros += Math.Min(left, 100) * Ms;
                Listening.Server.Tick();
                Listening.Server.SignSeen();
            }
        }

        /// <summary>Time passes, and the pen's session stays alive.</summary>
        public async Task BeatAsync(long ms, bool touches = true)
        {
            Later(ms);
            var now = (ulong)Listening.World.NowMicros;
            var before = Listening.Server.DroppedPackets;
            await Listening.SendAsync(_pen, _client.Seal(seq => new Message.Pong(seq, now, now, now)));
            // A frame after it shows that the server has handled both.
            await Listening.DrawAsync(_pen, _client, touches ? PenPhase.Move : PenPhase.Hover);
            Assert.Equal(before, Listening.Server.DroppedPackets);
        }

        /// <summary>
        /// The pen's session stays alive. It returns once the server has heard it: this clock doesn't wait for a packet that a
        /// busy PC hasn't read yet, and 3 s without one end the session. While paused no frame gets through that would show
        /// it, but a ping is answered.
        /// </summary>
        public async Task PongAsync()
        {
            var now = (ulong)Listening.World.NowMicros;
            await Listening.SendAsync(_pen, _client.Seal(seq => new Message.Pong(seq, now, now, now)));
            await Listening.SendAsync(_pen, _client.Seal(seq => new Message.Ping(seq, now)));
            while (true)
            {
                var packet = await Listening.ReceiveAsync(_pen);
                Assert.NotNull(packet);
                if (_client.Open(packet) is Message.Pong answer && answer.PingUs == now)
                    return;
            }
        }

        public Task TouchAsync()
        {
            var now = (ulong)Listening.World.NowMicros;
            return Listening.SendAsync(
                _pen, _client.Seal(seq => new Message.MirrorSignal(seq, now, MirrorSignalKind.Touch)));
        }

        public Task DrawAsync() => Listening.DrawAsync(_pen, _client);

        /// <summary>
        /// Whether no packet waits for its answer. Whatever is due by time is due by then, so only an open answer keeps a
        /// newer backdrop back.
        /// </summary>
        public bool IsAnswered() =>
            Mirroring.BackdropDue(Listening.World.NowMicros + (1_000 * Ms), BackdropNeed.Stale);

        public void Dispose()
        {
            _channel.Dispose();
            Listening.Dispose();
        }
    }
}
