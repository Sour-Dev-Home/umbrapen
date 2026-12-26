using System.Net;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Rough;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Fuzz;

/// <summary>
/// A sequence of messages through a whole session with a made-up key, down to a pen that only remembers (spec-v0 §4 and
/// §5). Whatever comes, the pen gets only states that it may have, and comes up when the messages stop. A packet that is
/// refused changes nothing.
/// </summary>
internal sealed class SessionTarget : IDisposable
{
    public const byte Fresh = 0;
    public const byte AsItIs = 1;
    public const byte Damaged = 2;
    public const byte Again = 3;
    public const byte Stranger = 4;
    public const byte Wait = 5;
    public const byte Reconnect = 6;
    public const byte Desktop = 7;
    public const byte Silence = 8;
    public const byte OtherDevice = 9;
    private const int Steps = 10;

    private const int MostSteps = 40;

    // As in RandomPacketTests: far more than any packet needs.
    private const long MostBytesPerPacket = 128 * 1024;

    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly byte[] OtherId = [.. Enumerable.Repeat((byte)0xB, 16)];
    private static readonly byte[] OtherKey = [.. Enumerable.Repeat((byte)2, 32)];

    private readonly RoughAgent _agent = new(new PenRegion(0, 0, 1920, 1080));
    private readonly List<byte[]> _sent = [];
    private TestClient _client = new(Id, Key) { OwnAddress = IPAddress.Loopback };
    private bool _isSilent;
    private bool _isPaused;
    private bool _isClosed;
    private long _awayUntilUs;

    private SessionTarget()
    {
        _agent.Paper.Drawn = CheckState;
        _agent.Pair(Id, Key);
        _agent.Pair(OtherId, OtherKey);
        _client.Shake(_agent.Server);
        Greet();
    }

    public static void Run(ReadOnlySpan<byte> input)
    {
        using var target = new SessionTarget();
        var script = new Script(input);
        for (var i = 0; i < MostSteps && !script.IsOver; i++)
        {
            target.Step(ref script);
            target.ReadAnswers();
            Assert.Null(target._agent.Paper.Mistake);
        }

        target.CheckThePenComesUp();
    }

    public void Dispose()
    {
        _client.Dispose();
        _agent.Dispose();
    }

    private void Step(ref Script script)
    {
        switch (script.U8() % Steps)
        {
            case Fresh:
                var message = Wire.Mended(script.Bytes());
                Send(Wire.Fresh(message, (ulong)_agent.NowMicros, _agent.Pen.View?.Number ?? 1));
                break;
            case AsItIs:
                Send(Wire.Mended(script.Bytes()));
                break;
            case Damaged:
                var packet = _client.SealBytes(Wire.Mended(script.Bytes()));
                packet[(int)(script.U64() % (ulong)packet.Length)] ^= (byte)Math.Max(script.U8(), (byte)1);
                Refuse(packet);
                break;
            case Again when _sent.Count > 0:
                Refuse(_sent[script.U8() % _sent.Count]);
                break;
            case Stranger:
                Refuse(script.Bytes());
                break;
            case Wait:
                _agent.Pass(script.U8() * 4 * RoughAgent.Ms);
                break;
            case Reconnect:
                ConnectAgain();
                break;
            case Desktop:
                ChangeThePc(script.U8());
                break;
            case Silence:
                _isSilent = !_isSilent;
                break;
            case OtherDevice:
                TryFromAnotherDevice();
                break;
        }
    }

    private void Send(byte[] message)
    {
        var packet = _client.SealBytes(message);
        _sent.Add(packet);
        var before = GC.GetAllocatedBytesForCurrentThread();
        _agent.Server.Receive(packet, _client);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated <= MostBytesPerPacket, $"{packet.Length} bytes reserved {allocated}");
    }

    private void Refuse(byte[] packet)
    {
        // First what is due anyway, so that only the packet can change something.
        TickNow();
        ReadAnswers();
        var stranger = new Mailbox();
        var (server, calls, keys) = (_agent.Server, _agent.Paper.Calls, _agent.Keyboard.Sent);
        var (dropped, connected, view) = (server.DroppedPackets, server.Status.ConnectedKeyId, _agent.Pen.View);
        var isPaused = server.Status.IsPaused;

        server.Receive(packet, stranger);

        // The one thing anyone may hear: a known key id with a suite that the agent doesn't have.
        var isAnswered = packet.Length == 66 && packet[0] == 1 && packet[1] != 1
            && (packet.AsSpan(2, 16).SequenceEqual(Id) || packet.AsSpan(2, 16).SequenceEqual(OtherId));
        Assert.Equal(isAnswered && !isPaused ? 1 : 0, stranger.Packets.Count, "Answers");
        Assert.True(stranger.Packets.TrueForAll(answer => answer.Length == 18 && answer[0] == 4), "Not Refused");
        // While paused, packets aren't even counted.
        Assert.Equal(dropped + (isAnswered || isPaused ? 0 : 1), server.DroppedPackets, "Dropped packets");
        Assert.Equal(calls, _agent.Paper.Calls, "A refused packet moved the pen");
        Assert.Equal(keys, _agent.Keyboard.Sent, "A refused packet pressed keys");
        Assert.Same(view, _agent.Pen.View);
        Assert.Equal(connected is null, server.Status.ConnectedKeyId is null, "A refused packet changed the session");
        Assert.Equal(0, _client.Received.Count, "A refused packet was answered");
    }

    private void ConnectAgain()
    {
        var next = new TestClient(Id, Key) { OwnAddress = IPAddress.Loopback };
        _agent.Server.Receive(next.Init, next);
        if (next.Received.Count == 0)
        {
            // Paused, or too many handshakes.
            next.Dispose();
            return;
        }

        next.Finish(next.Received[0]);
        next.Received.Clear();
        ReadAnswers();
        _client.Dispose();
        _client = next;
        Greet();
    }

    private void Greet()
    {
        _client.Send(_agent.Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0, 1024, 768));
        ReadAnswers();
    }

    private void ChangeThePc(byte way)
    {
        switch (way % 6)
        {
            case 0:
                _agent.IsOpen = _isClosed;
                // The agent sees it at its next look.
                TickNow();
                _isClosed = !_isClosed;
                break;
            case 1:
                _agent.Server.Pause();
                _isPaused = true;
                return;
            case 2:
                _isPaused = false;
                _agent.Server.Resume();
                return;
            case 3:
                _agent.Server.SessionChanged();
                break;
            case 4:
                _agent.Server.Suspending();
                break;
            case 5:
                _agent.Server.Resumed();
                break;
        }

        // The pen comes back after 10 looks at an open desktop, 100 ms apart. Less here, so that no run is wrongly blamed.
        _awayUntilUs = _agent.NowMicros + (800 * RoughAgent.Ms);
    }

    /// <summary>A look at the desktop that isn't due yet, so the pen may be back that much sooner.</summary>
    private void TickNow()
    {
        _awayUntilUs -= 100 * RoughAgent.Ms;
        _agent.Server.Tick();
    }

    /// <summary>What Windows may be told, in numbers of its own: a paused or locked PC gets no pen (spec-v0 §5).</summary>
    private void CheckState(PenState state, long nowUs)
    {
        if (state.Contact == PenContact.OutOfRange)
            return;
        Assert.False(_isPaused || _isClosed || nowUs < _awayUntilUs, "The pen came near while it was taken away");
        Assert.True(state.X is >= 0 and < 1920 && state.Y is >= 0 and < 1080, $"Outside the monitor: {state}");
        Assert.True(state.Pressure <= 1024, $"Pressure: {state}");
        Assert.True(state.TiltXDeg is >= -90 and <= 90 && state.TiltYDeg is >= -90 and <= 90, $"Tilt: {state}");
    }

    /// <summary>A second paired device never takes the pen from the first.</summary>
    private void TryFromAnotherDevice()
    {
        TickNow();
        ReadAnswers();
        if (_agent.Server.Status.ConnectedKeyId is null)
            return;
        using var other = new TestClient(OtherId, OtherKey);
        _agent.Server.Receive(other.Init, other);
        if (other.Received.Count == 0)
            return;
        other.Finish(other.Received[0]);
        other.Received.Clear();
        var calls = _agent.Paper.Calls;
        other.Send(_agent.Server, seq => new Message.Ping(seq, 1));
        Assert.True(other.Messages() is [Message.Bye { Reason: 2 }], "Not told that the PC is busy");
        Assert.Equal(calls, _agent.Paper.Calls, "Another device moved the pen");
        Assert.Bytes(Id, _agent.Server.Status.ConnectedKeyId, "Another device took the pen");
    }

    private void ReadAnswers()
    {
        foreach (var message in _client.Messages())
        {
            Assert.True(
                message is Message.Ping or Message.Pong or Message.HelloAck or Message.ShownView or Message.OwnAddress
                    or Message.Bye,
                $"Sent {message.GetType().Name}");
            if (message is Message.Ping ping && !_isSilent)
            {
                var now = (ulong)_agent.NowMicros;
                _client.Send(_agent.Server, seq => new Message.Pong(seq, ping.SentUs, now, now));
            }
        }
    }

    private void CheckThePenComesUp()
    {
        _agent.Pass(110 * RoughAgent.Ms);
        Assert.False(_agent.Paper.Touches, "The pen stayed down");
        _agent.Pass(150 * RoughAgent.Ms);
        Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact, "The pen stayed near");
    }
}
