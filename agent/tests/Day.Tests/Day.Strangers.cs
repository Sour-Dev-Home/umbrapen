using Umbrapen.App.Tests;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>What must not get in: keys that were removed, used up, never there or wrong, and packets that come too late.</summary>
internal sealed partial class Day
{
    private const int MostStrange = 20;

    // Keys that were removed and codes that are over.
    private readonly List<(string What, byte[] KeyId, byte[] Key)> _strange = [];

    private bool HasOldVisit => pc.Visits.Any(IsOld);

    private static bool IsOld(Visit visit) => visit is { IsOver: true, IsShaken: true, IsPairing: false };

    private void Distrust(string what, byte[] keyId, byte[] key)
    {
        _strange.Add((what, keyId, key));
        if (_strange.Count > MostStrange)
            _strange.RemoveAt(0);
    }

    /// <summary>Somebody from elsewhere, or the port itself, or a key: the first two get no further than the port.</summary>
    private void TryAKey()
    {
        if (OneIn(5))
        {
            var isFromOutside = !OneIn(3);
            Umbrapen.TurnAway(_random.Next(1, 40), isFromOutside);
            Say(isFromOutside ? "from another network" : "from this PC");
            Wait(1, 4);
            return;
        }

        if (OneIn(5))
        {
            Say("the port takes nobody any more");
            Umbrapen.BreakPort(true);
            // Short, as a flood does it, or until a new port opens.
            Wait(1, OneIn(2) ? 4 : 40);
            if (HasPort && OneIn(2))
                Umbrapen.BreakPort(false);
            return;
        }

        var (what, keyId, key, isForged) = Strange();
        Say(what);
        if (pc.OpenLine(Umbrapen.Port!.Address) is not { } line)
            return;
        using var visit = new Visit(line, keyId, key, isPairing: false, pc.Clock.NowMicros) { IsForged = isForged };
        for (var i = 0; i < 3; i++)
        {
            visit.Shake(pc.Clock.NowMicros);
            pc.Pass(_random.Next(1, 30) * Pc.StepUs);
        }

        line.Leave();
    }

    private (string What, byte[] KeyId, byte[] Key, bool IsForged) Strange()
    {
        if (_strange.Count > 0 && !OneIn(3))
        {
            var (what, keyId, key) = _strange[_random.Next(_strange.Count)];
            return (what, keyId, key, false);
        }

        var other = new byte[32];
        _random.NextBytes(other);
        return pc.Ipads.FirstOrDefault(ipad => ipad.Stored is not null)?.Stored is { } stored && OneIn(2)
            ? ("a wrong secret", stored.KeyId, other, true)
            : ("one that was never paired", other[..16], other, false);
    }

    /// <summary>
    /// What was still on its way when a session ended, or was kept by somebody: straight to the server, because only an
    /// open port would bring it.
    /// </summary>
    private void SendOldPackets()
    {
        var old = pc.Visits.Where(IsOld).ToList();
        SendOldPackets(old[_random.Next(old.Count)]);
    }

    private void SendOldPackets(Visit visit)
    {
        // The limits of a silent session would refuse the packet too, and then this says nothing about its end.
        var isOnlyOver = !pc.Truth.IsSilent(visit, 0);
        var line = new Line(Umbrapen, pc.Clock, TestNetwork.Home.Address);
        // An iPad that keeps trying can push the oldest ones out in the meantime.
        for (var i = 0; i < 3 && !Umbrapen.IsDying && pc.Visits.Contains(visit); i++)
        {
            Umbrapen.Take(Pack(Touch()), line);
            Umbrapen.Take(Pack(seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768)), line);
            Umbrapen.Take(Pack(Touch()), line);
            if (visit.Kept is { } kept)
                Umbrapen.Take(Pack(Touch()) with { Bytes = kept }, line);
            pc.Pass(Pc.StepUs);
        }

        Umbrapen.Server.Ended(line);
        if (isOnlyOver)
            pc.Judge.Saw(Rule.OnlyALiveSessionMoves);

        // By the clock of its own iPad and in the view of this moment, or it would be refused for those.
        Func<uint, Message> Touch() => visit.Owner!.Touch(Umbrapen.View ?? 1);

        Packet Pack(Func<uint, Message> create)
        {
            Message? what = null;
            var bytes = visit.Client.Seal(seq => what = create(seq));
            return new Packet(visit, bytes, what, pc.Clock.NowMicros);
        }
    }
}
