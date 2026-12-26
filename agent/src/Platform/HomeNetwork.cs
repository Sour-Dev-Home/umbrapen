namespace Umbrapen.Platform;

/// <summary>
/// Where the agent may listen (ADR 0012): on one adapter, of a network that is surely the home network. The rules N1 to
/// N4 and N6 are in <c>docs/own-network-check.md</c>.
/// </summary>
public abstract record HomeNetwork
{
    // The listener's own check has the same limits and the reasons for them (Network/LocalSubnet.cs).
    private const int MinPrefixBits = 16;
    private const int MaxPrefixBits = 30;

    /// <summary>10.0.0.0/8, 172.16.0.0/12 and 192.168.0.0/16: the addresses for private networks (RFC 1918).</summary>
    private static readonly Ipv4Range[] HomeRanges =
        [Ipv4Range.Of(0x0A00_0000, 8), Ipv4Range.Of(0xAC10_0000, 12), Ipv4Range.Of(0xC0A8_0000, 16)];

    private HomeNetwork()
    {
    }

    /// <summary>The one adapter to listen on.</summary>
    public sealed record Found(NetworkAdapter Adapter) : HomeNetwork;

    /// <summary>No adapter leads to a network with a router.</summary>
    public sealed record None : HomeNetwork;

    /// <summary>Windows didn't answer, or its answers don't fit together (N6).</summary>
    public sealed record Unclear : HomeNetwork;

    /// <summary>There is a network, but Windows doesn't mark it as private.</summary>
    public sealed record NotPrivate : HomeNetwork;

    /// <summary>Several private networks, one of which can be a VPN: nothing says which one the iPad is on.</summary>
    public sealed record Several : HomeNetwork;

    /// <summary>One private network, but its addresses or its size are no home network's.</summary>
    public sealed record NotHome : HomeNetwork;

    /// <summary>Another adapter reaches the same addresses, so its senders would look local.</summary>
    public sealed record InTheWay : HomeNetwork;

    /// <summary>Decides from what Windows said, and from nothing else.</summary>
    public static HomeNetwork Choose(NetworkFacts facts)
    {
        var reachable = facts.Adapters.Where(a => a.IsLan && a.HasRouter).ToList();
        // The firewall rule is for private networks only, so a domain's network wouldn't work either.
        var candidates = reachable.Where(a => a.Category == NetworkCategory.Private).ToList();
        return candidates.Count switch
        {
            1 => Check(candidates[0], facts),
            > 1 => new Several(),
            _ => reachable.Count > 0 ? new NotPrivate() : new None(),
        };
    }

    private static HomeNetwork Check(NetworkAdapter one, NetworkFacts facts)
    {
        // Without its id nobody could tell later that it is another network.
        if (one.NetworkId.GetValueOrDefault() == Guid.Empty)
            return new Unclear();
        if (!IsHome(one))
            return new NotHome();
        var own = Ipv4Range.Of(one);
        var isIndexShared = false;
        foreach (var other in facts.Adapters)
        {
            if (other.Id == one.Id)
                continue;
            if (Ipv4Range.Of(other).Overlaps(own))
                return new InTheWay();
            isIndexShared |= other.Index == one.Index;
        }

        // Nobody could tell which of the routes are the other one's.
        if (isIndexShared)
            return new Unclear();
        var (isKnown, isInTheWay) = (false, false);
        // Thousands of them, with some VPNs, so nothing is allocated for each.
        for (var i = 0; i < facts.Routes.Count; i++)
        {
            var route = facts.Routes[i];
            // Whoever's it is: a list with such a row can't be trusted.
            if (route.PrefixLength is < 0 or > Ipv4Range.AddressBits)
                return new Unclear();
            if (route.AdapterIndex == one.Index)
            {
                isKnown = true;
            }
            else if (route.PrefixLength >= one.PrefixLength
                && Ipv4Range.Of(route.Destination, route.PrefixLength).Overlaps(own)
                && !facts.DownAdapters.Contains(route.AdapterIndex))
            {
                isInTheWay = true;
            }
        }

        if (isInTheWay)
            return new InTheWay();
        // Windows lists routes for each adapter that is up. Without any, the two lists don't belong together.
        return isKnown ? new Found(one) : new Unclear();
    }

    private static bool IsHome(NetworkAdapter one)
    {
        if (one.PrefixLength is < MinPrefixBits or > MaxPrefixBits)
            return false;
        var address = Ipv4Range.Number(one.Address);
        // The subnet is no larger than any of these, so all of it is in the same one.
        return Array.Exists(HomeRanges, range => address >= range.First && address <= range.Last);
    }
}
