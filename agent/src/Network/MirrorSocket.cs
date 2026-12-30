using System.Net;
using System.Net.WebSockets;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>
/// One connection at <c>/mirror</c> (spec-v0 §5, "Mirroring"). It gets nothing until a packet of its own opens with the
/// mirroring's key; a first one that doesn't closes it. Then a thread of its own makes, seals and sends the pictures, one
/// after the other, so a slow reader holds up only that thread. Nothing here takes the server's lock or a lock of the
/// pen's.
/// </summary>
internal sealed partial class MirrorSocket(
    PenListener listener, IPAddress remote, Mirroring mirroring, Func<MirrorScope, IPictureSource> pictures)
{
    // How long the sender waits when there is nothing to do; an answer wakes it sooner.
    private const int IdleWaitMs = 4;

    // While paused. The longest that a touch waits for the screen to be opened again.
    private const int PausedWaitMs = 50;

    // How often a send that is held up looks whether it must stop.
    private const int LookEveryMs = 100;

    // Held while pictures are made, sealed and sent, but never while waiting for the screen: the one wait that can hang
    // without anybody being able to end it.
    private readonly Lock _memory = new();
    private IPictureSource? _source;

    // A loss that ended the pictures and whose reason isn't said yet. For the sending thread only.
    private (PictureLoss Why, bool IsNews)? _owed;

    // Under the same lock.
    private readonly PictureWriter _writer = new(mirroring.Agreed, mirroring.TakesTiles, mirroring.Buffers.Inside);

    /// <summary>
    /// Looks at the screen once more before a picture is sealed, and ends the mirroring when it isn't the agreed one.
    /// </summary>
    public Action? Look { get; init; }

    /// <summary>Whether the sign on the PC says that the iPad sees the screen. It must not wait.</summary>
    public Func<bool>? SignSaysSeen { get; init; }

    /// <summary>Whether a newer backdrop has to wait for the pen. It must not wait itself.</summary>
    public Func<bool>? IsPenBusy { get; init; }

    /// <summary>Told when a failure stopped the pictures, so that it isn't reported as one of the pen's.</summary>
    public Action<Exception>? Failed { get; init; }

    /// <summary>Told that the source lost its access and that this ended the pictures.</summary>
    public Action<PictureLoss>? Lost { get; init; }

    /// <summary>
    /// Whether Windows shows another monitor than the agreed one, or a change of it; no when it doesn't say. Asked after a
    /// loss, once the pictures have ended, because it may wait for Windows.
    /// </summary>
    public Func<MirrorScope, bool>? HasMonitorChanged { get; init; }

    /// <summary>Paces the waiting instead of <see cref="IdleWaitMs"/>, which Windows rounds up to its own tick.</summary>
    public Func<WaitHandle>? Turns { get; init; }

    /// <summary>The last call on the thread of the pictures, after the mirroring has ended. It may throw.</summary>
    public Action? EndThread { get; init; }

    /// <summary>Starts the thread of the pictures. Only a test gives another, which fails as Windows can.</summary>
    public Action<Thread> StartThread { get; init; } = thread => thread.Start();

    /// <summary>Returns when the connection is over. It doesn't throw.</summary>
    public async Task RunAsync(WebSocket socket, CancellationToken requestAborted)
    {
        using var proof = new CancellationTokenSource(listener.Limits.ProofTimeout);
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(
            proof.Token, mirroring.Ended, listener.Stopping, requestAborted);
        // Also ends a send that waits for a reader that doesn't read.
        using var cut = abort.Token.Register(socket.Abort);
        var isBound = false;
        Task? sending = null;
        try
        {
            // One byte more than the largest packet, to see that a message is too long.
            var buffer = new byte[PictureChannel.MaxFromClientBytes + 1];
            int length;
            while ((length = await ReadAsync(socket, buffer, abort.Token).ConfigureAwait(false)) > 0)
            {
                // A first packet is opened only while the looks that end an access go on, as for a pen session that would
                // begin, and within the budget of those who haven't proven anything.
                if ((sending is null && !(listener.IsWatched() && listener.Remotes.TryTakeUnproven(remote)))
                    || !mirroring.TryReceive(buffer.AsSpan(0, length), this))
                {
                    break;
                }

                isBound = true;
                if (sending is null)
                {
                    proof.CancelAfter(Timeout.InfiniteTimeSpan);
                    sending = StartSending(socket, abort.Token);
                }
            }
        }
        catch (Exception)
        {
            // Whatever went wrong belongs to this connection alone.
        }

        // A lost connection ends its mirroring, and the server may offer a new one for a minute (ADR 0016). A connection
        // that never bound ends nothing. One that did can still be without its thread, when Windows gave none.
        if (isBound)
            mirroring.End();
        socket.Abort();
        if (sending is not null)
            await sending.ConfigureAwait(false);
    }

    /// <summary>The length of the next binary message, or 0 when there is none to take.</summary>
    private static async Task<int> ReadAsync(WebSocket socket, byte[] buffer, CancellationToken abort)
    {
        var length = 0;
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(length), abort).ConfigureAwait(false);
            length += part.Count;
            if (part.MessageType != WebSocketMessageType.Binary || length >= buffer.Length)
                return 0;
            if (part.EndOfMessage)
                return length;
        }
    }

    private Task StartSending(WebSocket socket, CancellationToken abort)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Send(socket, abort);
            }
            catch (Exception failure)
            {
                // The thread's one handler. A connection that was cut is no news; a picture that can't be made is.
                // After that nothing goes on without a new question. The mirroring is asked too: the cut hears of its end
                // on another thread, a moment later.
                if (!abort.IsCancellationRequested && !mirroring.IsEnded && failure is not WebSocketException)
                {
                    mirroring.Stop();
                    (Failed ?? listener.Report)(failure);
                }
            }
            finally
            {
                // First, so that the user's yes and the sign never wait for the thread's last call.
                mirroring.End();
                try
                {
                    SayLoss();
                }
                catch (Exception failure)
                {
                    // The pictures have ended all the same, and the log has a reason.
                    (Failed ?? listener.Report)(failure);
                }

                try
                {
                    EndThread?.Invoke();
                }
                catch (Exception)
                {
                    // It costs a few handles, and is no news beside what ended the pictures.
                }
                finally
                {
                    done.SetResult();
                }
            }
        })
        {
            IsBackground = true,
            Name = "mirroring",
            // The pen comes first.
            Priority = ThreadPriority.BelowNormal,
        };
        StartThread(thread);
        return done.Task;
    }

    private void Send(WebSocket socket, CancellationToken abort)
    {
        WaitHandle? turns = null;
        // At the end, another thread clears what a wait for the screen that hangs would keep, but for the graphics card's.
        // Not a task: nobody waits for it, so an error in it would never be heard of.
        using var clearing = abort.Register(() => ThreadPool.QueueUserWorkItem(_ => Clear()));
        try
        {
            turns = Turns?.Invoke();
            WaitHandle[] waits = turns is null ? [mirroring.Wake] : [mirroring.Wake, turns];
            while (!mirroring.IsEnded && !abort.IsCancellationRequested)
            {
                var nowUs = listener.Clock.NowMicros;
                if (mirroring.MustStop(nowUs))
                    return;
                if (mirroring.Agreement.IsPaused(nowUs))
                {
                    LetGo();
                    TellPaused(nowUs, socket, abort);
                    mirroring.Wake.WaitOne(PausedWaitMs);
                    continue;
                }

                // The sign catches up meanwhile. A picture under the wrong words would be a lie, so nothing is captured.
                if (SignSaysSeen?.Invoke() == false)
                {
                    LetGo();
                    mirroring.Wake.WaitOne(IdleWaitMs);
                    continue;
                }

                var source = _source ?? Open();
                PictureLoss? loss = null;
                var turnUs = listener.Clock.NowMicros;
                var isTurn = mirroring.MayMakePicture(turnUs);
                // A missing backdrop takes this turn, before the screen is asked, so it holds up nothing that is known.
                var isMissing = isTurn && source.Backdrop == BackdropNeed.Missing
                    && mirroring.BackdropDue(turnUs, BackdropNeed.Missing);
                var isNew = isTurn && !isMissing && source.WaitForChange(out loss);
                if (IsLost(loss))
                    return;
                MeasureTurn(source, turnUs, isTurn, hasNothingNew: isTurn && !isMissing && !isNew);
                if (!TakeTurn(source, isTurn, isNew, socket, abort))
                    WaitHandle.WaitAny(waits, IdleWaitMs);
            }
        }
        finally
        {
            turns?.Dispose();
            LetGo();
        }
    }

    private IPictureSource Open()
    {
        var source = pictures(mirroring.Agreed);
        lock (_memory)
            return _source = source;
    }

    /// <summary>Gives the screen back and clears what was read of it. A pause isn't only a picture less.</summary>
    private void LetGo()
    {
        lock (_memory)
        {
            mirroring.Buffers.Clear();
            _writer.Forget();
            _source?.Dispose();
            _source = null;
        }
    }

    private void TellPaused(long nowUs, WebSocket socket, CancellationToken abort)
    {
        lock (_memory)
        {
            if (!mirroring.PausedDue(nowUs))
                return;
            var length = PictureCodec.EncodePaused(mirroring.Buffers.Inside);
            SealAndSend(socket, mirroring.Buffers.Inside.AsSpan(0, length), mirroring.Buffers.Packet, null, abort);
            // A packet that says nothing of the screen, but a paused mirroring keeps no bytes at all.
            mirroring.Buffers.Clear();
        }
    }

    /// <summary>
    /// Sends a picture, a backdrop or a keep-alive, if one is due. False when nothing was sent. A backdrop goes only when
    /// the view was looked at in this turn and has nothing new, or when it is missing.
    /// </summary>
    private bool TakeTurn(
        IPictureSource source, bool isTurn, bool isNew, WebSocket socket, CancellationToken abort)
    {
        var (inside, packet) = (mirroring.Buffers.Inside, mirroring.Buffers.Packet);
        lock (_memory)
        {
            // After a wait that took long, it may have ended and been cleared.
            if (mirroring.IsEnded)
                return false;
            // The time after the wait and before it is made: 60 a second counts from there, however long the making took.
            var nowUs = listener.Clock.NowMicros;
            // The pause may have begun during the wait too.
            isTurn = isTurn && mirroring.MayMakePicture(nowUs);
            var length = isTurn && isNew ? Make(source, nowUs) : 0;
            var isPicture = length > 0;
            if (!isPicture && isTurn && mirroring.BackdropDue(nowUs, NeedNow(source)))
                length = MakeBackdrop(source, nowUs);
            if (length > 0)
                Look?.Invoke();
            // Tiles don't say what they are of. Over another view they would show what isn't there.
            if (isPicture && _writer.WroteTiles && !source.ShowsPresentView)
            {
                Tell(source, isSealed: false);
                (length, isPicture) = (0, false);
            }

            if (length == 0 && mirroring.KeepAliveDue(nowUs))
                length = PictureCodec.EncodeKeepAlive(inside);
            var isSent = length > 0
                && SealAndSend(socket, inside.AsSpan(0, length), packet, isPicture ? nowUs : null, abort);
            // After an end the source is cleared, and has nothing to go on with.
            if (isPicture && !mirroring.IsEnded)
                Tell(source, isSent);
            if (isPicture && isSent && mirroring.TakesTiles)
                MeasureSent();
            // After the packet, so that it holds up no picture that is ready. An end clears what it would read.
            if (!mirroring.IsEnded)
            {
                // Not inside the call below: a release leaves that out, with all that is worked out for it.
                var hasFound = source.CatchUp(nowUs, out var loss);
                MeasureFullRead(hasFound);
                _ = IsLost(loss);
            }

            return isSent;
        }
    }

    /// <summary>Both keep which picture the iPad has, and after one that wasn't sealed neither counts on it.</summary>
    private void Tell(IPictureSource source, bool isSealed)
    {
        source.Sealed(isSealed);
        _writer.Sealed(isSealed);
    }

    private void Clear()
    {
        lock (_memory)
        {
            mirroring.Buffers.Clear();
            _source?.Clear();
        }
    }

    /// <summary>Ends the mirroring when the source lost the screen.</summary>
    private bool IsLost(PictureLoss? loss)
    {
        if (loss is not { } reason)
            return false;
        // Whatever the reason (ADR 0016, "When unsure, it ends"). After another end, such as a lock, it is no news.
        var isNews = !mirroring.IsEnded;
        if (mirroring.Agreement.TryEnd())
            _owed = (reason, isNews);
        mirroring.End();
        return true;
    }

    /// <summary>
    /// Says why the source lost the screen: when the monitor changed, that is the reason, whoever noticed it first. Only
    /// once the source and what was read of the screen are gone, because Windows may be slow to say how its monitors are.
    /// </summary>
    private void SayLoss()
    {
        if (_owed is not { } owed)
            return;
        _owed = null;
        var isMonitor = false;
        try
        {
            isMonitor = HasMonitorChanged?.Invoke(mirroring.Agreed) == true;
        }
        finally
        {
            mirroring.Agreement.Say(isMonitor ? LogEvent.ScreenMonitorChanged : LogEvent.ScreenTaken);
        }

        if (!isMonitor && owed.IsNews)
            Lost?.Invoke(owed.Why);
    }

    /// <summary>The bytes of a new picture, whole or in tiles, or 0 when there is none.</summary>
    private int Make(IPictureSource source, long nowUs)
    {
        mirroring.Drawing(nowUs);
        var fromUs = listener.Clock.NowMicros;
        var isDrawn = source.Draw(nowUs, out var loss);
        if (IsLost(loss))
            return 0;
        if (!isDrawn)
        {
            MeasureNothingNew(source);
            return 0;
        }

        var drawnUs = listener.Clock.NowMicros;
        var length = _writer.HasCanvas && !mirroring.Agreement.NeedsWholePicture
            && source.TryCompressTiles(out var picture, out var pieces, out var data)
                ? _writer.Tiles(picture, pieces.Span, data.Span)
                : 0;
        // View 0 is a backdrop's. The iPad wouldn't show a picture with that number, so none goes.
        if (length == 0 && source.TryCompress(out picture, out var jpeg) && picture.View != 0)
            length = _writer.Whole(picture, jpeg.Span);
        if (length > 0)
            MeasureMade(source, fromUs, drawnUs);
        return length;
    }

    /// <summary>A newer backdrop waits while the pen is in use, so that no picture of a stroke queues behind it.</summary>
    private BackdropNeed NeedNow(IPictureSource source) =>
        source.Backdrop is var need && need == BackdropNeed.Stale && IsPenBusy?.Invoke() == true
            ? BackdropNeed.None
            : need;

    /// <summary>The same for a backdrop. It isn't timed: the figures are of the pictures of the view.</summary>
    private int MakeBackdrop(IPictureSource source, long nowUs)
    {
        mirroring.DrawingBackdrop(nowUs);
        return source.TryMakeBackdrop(out var picture, out var jpeg) ? _writer.Backdrop(picture, jpeg.Span) : 0;
    }

    private bool SealAndSend(
        WebSocket socket, ReadOnlySpan<byte> inside, byte[] packet, long? pictureFromUs, CancellationToken abort)
    {
        var fromUs = listener.Clock.NowMicros;
        if (!mirroring.TrySeal(inside, packet, pictureFromUs, out var length))
            return false;
        var sealedUs = listener.Clock.NowMicros;
        var sending = socket.SendAsync(packet.AsMemory(0, length), WebSocketMessageType.Binary, true, abort).AsTask();
        // A reader that doesn't read holds this up, and the ticks that would notice may have stopped.
        while (Task.WaitAny([sending], LookEveryMs, CancellationToken.None) < 0)
        {
            if (mirroring.MustStop(listener.Clock.NowMicros))
                mirroring.End();
        }

        sending.GetAwaiter().GetResult();
        if (pictureFromUs is not null)
            MeasureGone(fromUs, sealedUs);
        return true;
    }

    // For the figures. Gone from a release (MirrorSocket.Measuring.cs), and their arguments aren't worked out there either:
    // nothing that does something may stand in one.
    partial void MeasureTurn(IPictureSource source, long turnUs, bool isTurn, bool hasNothingNew);

    partial void MeasureNothingNew(IPictureSource source);

    partial void MeasureMade(IPictureSource source, long fromUs, long drawnUs);

    partial void MeasureGone(long fromUs, long sealedUs);

    partial void MeasureSent();

    partial void MeasureFullRead(bool? hasFound);
}
