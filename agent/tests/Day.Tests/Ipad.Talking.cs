using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>What the iPad says on an open connection, and what it does with the PC's answers.</summary>
internal sealed partial class Ipad
{
    private const long PausedWaitUs = 2 * DayClock.Second;
    private const long QuitWaitUs = 10 * DayClock.Second;

    private void Talk(Visit visit)
    {
        var limitUs = visit.IsShaken ? SilenceUs : HandshakeUs;
        if (visit.Line.IsSeenClosed || NowUs - visit.GotUs > limitUs)
        {
            Lose();
            return;
        }

        if (visit.IsWorking)
        {
            if (Pencil.Next(OwnNow, visit.View) is { } frame)
                visit.Send(frame, NowUs);
            return;
        }

        if (NowUs < _nextSendUs)
            return;
        _nextSendUs = NowUs + ResendUs;
        if (!visit.IsShaken)
            visit.Shake(NowUs);
        else
            Introduce(visit);
    }

    /// <summary>What a session begins with, sent until the PC answers.</summary>
    private void Introduce(Visit visit)
    {
        if (!visit.IsPairing)
            visit.Send(seq => new Message.Hello(seq, 0, 0, kind, default, 1024, 768), NowUs);
        else if (!_hasNewKey)
            visit.Send(seq => new Message.DeviceName(seq, name), NowUs);
    }

    private void Read(Visit visit, byte[] datagram)
    {
        if (visit.IsShaken)
        {
            if (datagram[0] == (byte)PacketKind.Sealed && visit.Client.Open(datagram) is { } message)
                Hear(visit, message);
        }
        else if (datagram[0] == (byte)PacketKind.HandshakeReply)
        {
            visit.Client.Finish(datagram);
            (visit.IsShaken, visit.GotUs) = (true, NowUs);
            Introduce(visit);
        }
    }

    private void Hear(Visit visit, Message message)
    {
        visit.GotUs = NowUs;
        switch (message)
        {
            case Message.Ping ping:
                var now = OwnNow;
                visit.Send(seq => new Message.Pong(seq, ping.SentUs, now, now), NowUs);
                break;
            case Message.HelloAck:
                pc.Judge.Saw(Rule.PairedGetsIn);
                (visit.IsWorking, _waitUs, _hasNewKey) = (true, FirstWaitUs, false);
                break;
            case Message.ShownView shown:
                visit.View = shown.Number;
                break;
            case Message.PairingKey given:
                Stored = new StoredKey(given.KeyId.ToArray(), given.Key.ToArray(), visit.Line.OwnAddress!);
                _hasNewKey = true;
                visit.Send(seq => new Message.PairingKeyAck(seq, given.KeyId), NowUs);
                break;
            case Message.Bye bye:
                HearGoodbye(visit, (ByeReason)bye.Reason);
                break;
            default:
                break;
        }
    }

    private void HearGoodbye(Visit visit, ByeReason why)
    {
        Lose();
        if (visit.IsPairing)
        {
            if (why == ByeReason.Finished && _hasNewKey)
                pc.Truth.Saved(Stored!.Id);
            else
                Stored = _before;
            TrySoon();
            return;
        }

        switch (why)
        {
            case ByeReason.DeviceRemoved:
                pc.Judge.Require(
                    Rule.OneSession, !pc.Truth.IsPaired(visit.Id), $"{name} heard that it was removed, but it wasn't");
                Stored = null;
                break;
            case ByeReason.Busy:
                pc.Judge.Saw(Rule.OneSession);
                break;
            case ByeReason.Paused:
                _nextTryUs = NowUs + PausedWaitUs;
                break;
            case ByeReason.BackSoon:
                _nextTryUs = NowUs + QuitWaitUs;
                break;
            default:
                _nextTryUs = NowUs + LongestWaitUs;
                break;
        }
    }
}
