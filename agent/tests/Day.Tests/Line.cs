using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>One packet on its way to the PC, with what only this test knows about it.</summary>
/// <param name="Visit">Whose it is.</param>
/// <param name="Bytes">What the PC gets.</param>
/// <param name="What">The message in it, or null for a handshake.</param>
/// <param name="SentUs">When, on the day's clock.</param>
internal sealed record Packet(Visit Visit, byte[] Bytes, Message? What, long SentUs);

/// <summary>
/// One connection between an iPad and the PC, as a WebSocket is: in order and whole, but late, cut or closed. It stands
/// for the real socket, whose own tests are in Network.Tests.
/// </summary>
internal sealed class Line(RunningUmbrapen program, DayClock clock, IPAddress address) : IPeer
{
    // As the listener's: it closes a connection that brings nothing (spec-v0 §6, Messages).
    private const long IdleUs = 10 * DayClock.Second;

    private readonly Queue<Packet> _toPc = new();
    private readonly Queue<byte[]> _toIpad = new();
    private long _heardUs = clock.NowMicros;
    private bool _isLeft;

    public IPAddress? OwnAddress => address;

    public bool MayBeginSession => program.IsPortWatched;

    /// <summary>The PC's side is over. What it sent before still arrives.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>The Wi-Fi is gone: nothing arrives any more on either side, and neither is told.</summary>
    public bool IsCut { get; private set; }

    /// <summary>Until then everything waits, and then it all arrives at once.</summary>
    public long StalledUntilUs { get; private set; }

    public bool IsStalled => clock.NowMicros < StalledUntilUs;

    public bool IsEnded { get; private set; }

    /// <summary>Whether the iPad can see that it is over.</summary>
    public bool IsSeenClosed => IsClosed && !IsCut && !IsStalled && _toIpad.Count == 0;

    /// <summary>What the PC sent last.</summary>
    public byte[]? Last { get; private set; }

    public void Stall(long us) => StalledUntilUs = Math.Max(StalledUntilUs, clock.NowMicros + us);

    public void Cut()
    {
        IsCut = true;
        _toPc.Clear();
        _toIpad.Clear();
    }

    /// <summary>The iPad's end: at once when nothing is in the way.</summary>
    public void Send(Packet packet)
    {
        if (IsCut)
            return;
        _toPc.Enqueue(packet);
        Deliver();
    }

    /// <summary>The iPad closes its side. What it sent before still arrives.</summary>
    public void Leave()
    {
        _isLeft = true;
        Deliver();
    }

    public void Deliver()
    {
        if (IsStalled || IsEnded)
            return;
        while (_toPc.TryDequeue(out var packet))
        {
            _heardUs = clock.NowMicros;
            if (!IsClosed)
                program.Take(packet, this);
        }

        // The Wi-Fi is there, or this end would be found by the silence below.
        if ((_isLeft && !IsCut) || clock.NowMicros - _heardUs > IdleUs)
            End();
    }

    /// <summary>What the iPad gets now.</summary>
    public bool TryRead(out byte[] datagram)
    {
        datagram = [];
        return !IsStalled && _toIpad.TryDequeue(out datagram!);
    }

    void IPeer.Send(byte[] datagram)
    {
        if (IsCut || IsClosed || program.IsDying)
            return;
        Last = datagram;
        _toIpad.Enqueue(datagram);
    }

    public void Close() => IsClosed = true;

    /// <summary>The PC's side of the connection is over, and the server hears it.</summary>
    public void End()
    {
        if (IsEnded)
            return;
        (IsClosed, IsEnded) = (true, true);
        program.Server.Ended(this);
    }
}
