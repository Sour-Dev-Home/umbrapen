using System.Buffers.Text;
using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>An iPad's key for the PC, and the address that it knows.</summary>
internal sealed record StoredKey(byte[] KeyId, byte[] Key, IPAddress Address)
{
    public string Id { get; } = Convert.ToHexString(KeyId);
}

/// <summary>
/// An iPad with Umbrapen in front or not: it pairs, connects, comes back by itself and draws, by the client's rules of
/// spec-v0 §5.
/// </summary>
internal sealed partial class Ipad(Pc pc, string name, ClientKind kind, long aheadUs, Random random)
{
    private const long ResendUs = 250 * DayClock.Ms;
    private const long HandshakeUs = 5 * DayClock.Second;
    private const long SilenceUs = 3 * DayClock.Second;
    private const long FirstWaitUs = DayClock.Second / 2;
    private const long LongestWaitUs = 30 * DayClock.Second;

    private StoredKey? _before;
    private bool _hasNewKey;
    private long _nextSendUs;
    private long _nextTryUs;
    private long _waitUs = FirstWaitUs;
    private long _offlineUntilUs;

    // Since when nothing on the PC or the way has kept it out.
    private long? _couldUs;

    public string Name => name;

    public Pencil Pencil { get; } = new(random);

    public StoredKey? Stored { get; private set; }

    public Visit? Visit { get; private set; }

    public bool IsInFront { get; private set; } = true;

    public bool IsWorking => Visit is { IsWorking: true };

    public bool IsPairing => Visit is { IsPairing: true };

    private long NowUs => pc.Clock.NowMicros;

    private ulong OwnNow => (ulong)(NowUs + aheadUs);

    public void Step()
    {
        if (Visit is { } visit)
        {
            while (Visit is not null && visit.Line.TryRead(out var datagram))
                Read(visit, datagram);
            if (Visit is not null)
                Talk(visit);
        }
        else if (IsInFront && Stored is { } stored && NowUs >= _nextTryUs)
        {
            Connect(stored);
        }

        JudgeTheWait();
    }

    public void ComeToFront()
    {
        IsInFront = true;
        TrySoon();
    }

    /// <summary>The user leaves the app, which says goodbye, or the iPad just sleeps.</summary>
    public void Leave(bool saysGoodbye)
    {
        IsInFront = false;
        if (Visit is { IsShaken: true } visit && saysGoodbye)
            visit.Send(seq => new Message.Bye(seq, (byte)ByeReason.Finished), NowUs);
        Lose();
    }

    /// <summary>The user removes the PC in the app.</summary>
    public void Forget()
    {
        Leave(saysGoodbye: true);
        (Stored, _before, _hasNewKey, _offlineUntilUs) = (null, null, false, 0);
    }

    /// <summary>The Wi-Fi is gone, which neither side is told.</summary>
    public void LoseWiFi(long us)
    {
        _offlineUntilUs = NowUs + us;
        Visit?.Line.Cut();
    }

    public void TrySoon() => (_nextTryUs, _waitUs) = (NowUs, FirstWaitUs);

    /// <summary>The user scans the code to pair, as a new iPad or once more.</summary>
    public void ScanToPair(string code)
    {
        if (Visit is not null)
            Leave(saysGoodbye: true);
        var (address, id, secret) = Take(code);
        (IsInFront, _hasNewKey, _before) = (true, false, Stored);
        if (NowUs >= _offlineUntilUs && pc.OpenLine(address) is { } line)
            Begin(new Visit(line, id, secret, isPairing: true, NowUs) { Owner = this });
    }

    /// <summary>The user taps with two fingers.</summary>
    public void Tap()
    {
        var now = OwnNow;
        Visit!.Send(seq => new Message.ButtonEvent(seq, now, ButtonKind.TwoFingerTap, ButtonPhase.Ended), NowUs);
    }

    /// <summary>Two fingers move the part of the monitor that the iPad covers.</summary>
    public void MoveView(float left, float top, float size)
    {
        var now = OwnNow;
        Visit!.Send(seq => new Message.WantedView(seq, now, left, top, size), NowUs);
    }

    /// <summary>The first frame of a new stroke, for a packet that must not count any more.</summary>
    public Func<uint, Message> Touch(byte view)
    {
        // A number that no stroke of the day has, or the PC would take it for one that has ended.
        var pencil = new Pencil(random, 60_000);
        pencil.Begin(10);
        return pencil.Next(OwnNow, view)!;
    }

    private static (IPAddress Address, byte[] Id, byte[] Secret) Take(string code)
    {
        var at = code.IndexOf('#', StringComparison.Ordinal);
        var content = Base64Url.DecodeFromChars(code.AsSpan(at + 1));
        return (IPAddress.Parse(new Uri(code[..at]).Host), content[1..17], content[17..]);
    }

    private void Connect(StoredKey stored)
    {
        if (NowUs >= _offlineUntilUs && pc.OpenLine(stored.Address) is { } line)
            Begin(new Visit(line, stored.KeyId, stored.Key, isPairing: false, NowUs) { Owner = this });
        else
            WaitLonger();
    }

    private void Begin(Visit visit)
    {
        Visit = visit;
        pc.Remember(visit);
        visit.Shake(NowUs);
        _nextSendUs = NowUs + ResendUs;
    }

    /// <summary>The connection is over for the iPad. The next try comes by itself.</summary>
    private void Lose()
    {
        if (Visit is not { } visit)
            return;
        if (visit.IsPairing && !_hasNewKey)
            Stored = _before;
        // Nobody knows whether the PC saved the new key, so both are tried in turn (spec-v0 §5, "Two stored pairings").
        else if (!visit.IsPairing && !visit.IsShaken && _hasNewKey && _before is not null)
            (Stored, _before) = (_before, Stored);
        visit.Line.Leave();
        Visit = null;
        WaitLonger();
    }

    private void WaitLonger()
    {
        _nextTryUs = NowUs + _waitUs;
        _waitUs = Math.Min(2 * _waitUs, LongestWaitUs);
    }

    /// <summary>
    /// It must be back after its longest wait and one handshake, unless something kept it out for a moment.
    /// </summary>
    private void JudgeTheWait()
    {
        var could = IsInFront && !IsWorking && !IsPairing && NowUs >= _offlineUntilUs
            && Visit is not { Line: { IsCut: true } or { IsStalled: true } }
            && Stored is { } stored && pc.CouldLetIn(stored);
        if (!could)
        {
            _couldUs = null;
            return;
        }

        _couldUs ??= NowUs;
        if (NowUs - _couldUs > LongestWaitUs + (2 * HandshakeUs))
            pc.Judge.Broke(Rule.PairedGetsIn, $"{name} has been trying for {(NowUs - _couldUs) / DayClock.Second} s");
    }
}
