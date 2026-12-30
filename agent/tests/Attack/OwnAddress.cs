using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// Others behind the iPad's own address, who have no key. While an offer waits the PC opens the pictures' WebSocket for
/// them too. They take as many as they get and give none back: a third say nothing, a third send a made-up packet of
/// pictures, and a third the first packet of a handshake.
/// </summary>
internal sealed class OwnAddress
{
    private const string Script = "mirror-own";
    private const int Askers = 6; // The iPad's two connections and these stay below the 12 of an address.
    private const int SpeaksAfterMs = 300;
    private const int BetweenMs = 10;
    private const int SeesForMs = 800;
    private const byte CloseFrame = 0x88;

    private static readonly TimeSpan OfferWithin = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan LetsItWait = TimeSpan.FromMilliseconds(1_500);

    private readonly int _port = TestNetwork.PortOf(Script);
    private readonly Lock _counting = new();
    private volatile bool _isAsking;
    private int _held;
    private int _mostHeld;
    private int _opened;
    private int _spoke;
    private int _firstTries; // How often the iPad's very first request got the pictures.
    private long _bytes;
    private long _longestUs;

    /// <summary>
    /// The iPad through the script's cycles, with the others beside it in all but the last.
    /// <see cref="Note.DueUs"/> is when each offer came, <see cref="Note.DelayUs"/> how long until a picture, or -1, and
    /// <see cref="Note.EachSecond"/> how many WebSockets the others held at most.
    /// </summary>
    public static async Task<Note> RunAsync(string what)
    {
        var own = new OwnAddress();
        using var over = new CancellationTokenSource();
        var asking = Enumerable.Range(0, Askers).Select(i => Task.Run(() => own.AskAsync(i, over.Token))).ToArray();
        var (came, took, most) = (new List<long>(), new List<long>(), new List<long>());
        var cycles = MirrorCycles.Of(Script);
        for (var i = 0; i < cycles.Length; i++)
        {
            own._isAsking = cycles[i] != MirrorCycles.Alone;
            lock (own._counting)
                own._mostHeld = own._held;
            using var iPad = new MirrorIPad(own._port, PcWorld.First);
            if (!await iPad.ConnectAsync(TimeSpan.FromSeconds(20)))
                break;
            using var drawing = new CancellationTokenSource();
            var stroke = iPad.DrawAsync((ushort)(MirrorCycles.FirstStroke + i), drawing.Token);
            if (await iPad.OfferAsync(OfferWithin) is { } offer)
            {
                came.Add(Note.NowUs);
                took.Add(await own.SeeAsync(iPad, offer, isLate: cycles[i] == MirrorCycles.Late));
                lock (own._counting)
                    most.Add(own._mostHeld);
            }

            await iPad.SignalAsync(MirrorSignalKind.Stop);
            await drawing.CancelAsync();
            await stroke;
            // The PC looks at the end of this one before the next begins.
            await Task.Delay(SeesForMs + 200);
            await iPad.LeaveAsync();
        }

        await over.CancelAsync();
        await Task.WhenAll(asking);
        return new Note
        {
            What = what,
            Numbers =
            {
                ["opened"] = own._opened, ["spoke"] = own._spoke, ["bytes"] = own._bytes,
                ["longestMs"] = own._longestUs / 1_000.0, ["firstTries"] = own._firstTries,
            },
            DueUs = [.. came],
            DelayUs = [.. took],
            EachSecond = [.. most],
        };
    }

    /// <summary>Tries this one offer until it is over: how long until a picture came, or -1.</summary>
    private async Task<long> SeeAsync(MirrorIPad iPad, Message.MirrorOffer offer, bool isLate)
    {
        var fromUs = Note.NowUs;
        if (isLate)
            await Task.Delay(LetsItWait);
        for (var tries = 1; Note.NowUs - fromUs < OfferWithin.TotalMicroseconds && iPad.IsConnected; tries++)
        {
            using var stream = await PictureStream.TryTakeAsync(offer, _port);
            if (stream is null)
            {
                await Task.Delay(BetweenMs);
                continue;
            }

            if (await stream.First)
            {
                _firstTries += tries == 1 ? 1 : 0;
                var tookUs = Note.NowUs - fromUs;
                await Task.Delay(SeesForMs);
                return tookUs;
            }
        }

        return -1;
    }

    private async Task AskAsync(int i, CancellationToken over)
    {
        while (!over.IsCancellationRequested)
        {
            if (_isAsking)
                await HoldOneAsync(i % 3, over);
            await Task.Delay(BetweenMs, CancellationToken.None);
        }
    }

    private async Task HoldOneAsync(int says, CancellationToken over)
    {
        var buffer = new byte[4096];
        var sinceUs = 0L;
        try
        {
            using var socket = await Http.ConnectAsync(TestNetwork.Pc, _port, over);
            await socket.SendAsync(Http.Open("/mirror", _port), over);
            if (!Http.IsOpenPen(buffer.AsSpan(0, await socket.ReceiveAsync(buffer, over))))
                return;
            sinceUs = Note.NowUs;
            lock (_counting)
            {
                _opened++;
                _mostHeld = Math.Max(_mostHeld, ++_held);
            }

            var speaking = SpeakAsync(socket, says, over);
            while (await socket.ReceiveAsync(buffer, over) is > 0 and var count)
            {
                // Anything but a goodbye is more than somebody without the key may get.
                if (buffer[0] != CloseFrame)
                    Interlocked.Add(ref _bytes, count);
            }

            await speaking;
        }
        catch (Exception gone) when (IPadRole.IsOver(gone))
        {
            // The PC closed it, or this is over.
        }
        finally
        {
            if (sinceUs > 0)
            {
                lock (_counting)
                {
                    _held--;
                    if (!over.IsCancellationRequested)
                        _longestUs = Math.Max(_longestUs, Note.NowUs - sinceUs);
                }
            }
        }
    }

    private async Task SpeakAsync(Socket socket, int says, CancellationToken over)
    {
        if (says == 0)
            return;
        try
        {
            await Task.Delay(SpeaksAfterMs, over);
            await socket.SendAsync(Senders.Framed(says == 1 ? MadeUpPacket() : HalfHandshake()), over);
            Interlocked.Increment(ref _spoke);
        }
        catch (Exception gone) when (IPadRole.IsOver(gone))
        {
            // It was closed before.
        }
    }

    /// <summary>As the first packet of a client that has the offer: the kind, a mirroring, counter 0, and random bytes.</summary>
    private static byte[] MadeUpPacket()
    {
        var packet = RandomNumberGenerator.GetBytes(PictureChannel.OverheadBytes + 20);
        packet[0] = (byte)PacketKind.SealedPicture;
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(5), 0);
        return packet;
    }

    private static byte[] HalfHandshake()
    {
        using var unknown = new TestClient(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32));
        return unknown.Init;
    }
}
