using System.Collections;
using System.Globalization;
using Microsoft.CSharp.RuntimeBinder;

namespace Umbrapen.Platform;

/// <summary>Reads the rules of Windows Firewall. It changes nothing and needs no administrator rights.</summary>
public static class Firewall
{
    /// <summary>Windows' answer about edge traversal was no number of its list, so the rule is refused.</summary>
    internal const int UnreadableEdgeTraversal = -1;

    private const int Tcp = 6;
    private const int PrivateNetworks = 2;
    private const int Inbound = 1;
    private const int Allow = 1;
    private const int NoEdgeTraversal = 0; // NET_FW_EDGE_TRAVERSAL_TYPE_DENY, icftypes.h
    private const string AnySender = "*"; // raw-sources/ms-firewall-rule-properties.md
    private const string LongPath = @"\\?\"; // Windows' mark for a path that it takes as it is. The rest is the same path.

#if ATTACK_TEST
    private const string? SwitchedFor = AttackTestSwitch.Identity;
#else
    private const string? SwitchedFor = null;
#endif

    /// <summary>
    /// The rules that Windows lists for this PC [NEEDS VERIFICATION: whether those of a group policy are among them].
    /// An error of Windows' list is the caller's.
    /// </summary>
    public static IReadOnlyList<FirewallRule> Read()
    {
        // By name: a declaration of this long interface could be in the wrong order without anybody noticing.
        dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
        var rules = new List<FirewallRule>();
        foreach (dynamic rule in (IEnumerable)policy.Rules)
        {
            rules.Add(new FirewallRule(
                (string?)rule.ApplicationName, (bool)rule.Enabled, (int)rule.Direction == Inbound,
                (int)rule.Action == Allow, (int)rule.Protocol, (string?)rule.LocalPorts, (string?)rule.RemoteAddresses,
                (int)rule.Profiles, (int)EdgeTraversalOf(rule)));
        }

        return rules;
    }

    /// <summary>Only a whole number counts: a cast could turn another answer into 0, which is the good one.</summary>
    internal static int EdgeTraversalOf(dynamic rule)
    {
        try
        {
            return (object?)rule.EdgeTraversalOptions is int number ? number : UnreadableEdgeTraversal;
        }
        catch (RuntimeBinderException)
        {
            // The rule has no such property.
            return UnreadableEdgeTraversal;
        }
    }

    /// <summary>What the rules mean for one program that listens on one TCP port.</summary>
    /// <param name="package">The package that the program runs from, or nothing when there is none or nobody knows.</param>
    public static FirewallAccess Check(IEnumerable<FirewallRule> rules, string program, int port, OwnPackage? package) =>
        Check(rules, program, port, package, SwitchedFor);

    /// <param name="switchedFor">The attack test's package, whose rule may be for any sender too, or nothing.</param>
    internal static FirewallAccess Check(
        IEnumerable<FirewallRule> rules, string program, int port, OwnPackage? package, string? switchedFor)
    {
        var isFromStore = package is { IsFromStore: true };
        var own = rules.Where(r => r.IsEnabled && r.IsInbound && MayBeFor(r, program)).ToList();
        if (own.Count == 0)
            return isFromStore ? FirewallAccess.MissingInStore : FirewallAccess.Missing;
        var takesAnySender = TakesAnySender(package, switchedFor);
        if (own.All(r => IsFor(r, program) && IsNarrow(r, port)
            && (IsForTheSubnet(r) || (takesAnySender && r.RemoteAddresses == AnySender))))
        {
            return FirewallAccess.Allowed;
        }

        return isFromStore ? FirewallAccess.OtherRulesInStore : FirewallAccess.OtherRules;
    }

    /// <summary>
    /// F2 and F6: a package from the Store, by the maintainer's yes of 2026-12-30 (ADR 0012, condition 6), and the one
    /// for the attack test, by its own identity and only in a build with the switch. The program itself then turns the
    /// senders from outside away.
    /// </summary>
    private static bool TakesAnySender(OwnPackage? package, string? switchedFor) =>
        package is { } own && (own.IsFromStore || (switchedFor is not null && own.Name == switchedFor));

    private static bool IsFor(FirewallRule rule, string program) =>
        rule.Program is { } path && IsSame(Plain(path), Plain(program));

    /// <summary>Also when a short name such as PROGRA~1, which can't be compared, leaves it open.</summary>
    private static bool MayBeFor(FirewallRule rule, string program)
    {
        if (rule.Program is not { } path)
            return false;
        var (parts, own) = (Plain(path).Split('\\'), Plain(program).Split('\\'));
        return parts.Length == own.Length
            && parts.Zip(own).All(pair => IsSame(pair.First, pair.Second) || pair.First.Contains('~') || pair.Second.Contains('~'));
    }

    private static string Plain(string path)
    {
        var expanded = Environment.ExpandEnvironmentVariables(path);
        return expanded.StartsWith(LongPath, StringComparison.Ordinal) ? expanded[LongPath.Length..] : expanded;
    }

    private static bool IsSame(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    /// <summary>In everything but who may connect.</summary>
    private static bool IsNarrow(FirewallRule rule, int port) =>
        rule is { IsAllow: true, Protocol: Tcp, Profiles: PrivateNetworks, EdgeTraversal: NoEdgeTraversal }
        && rule.LocalPorts == port.ToString(CultureInfo.InvariantCulture);

    private static bool IsForTheSubnet(FirewallRule rule) =>
        string.Equals(rule.RemoteAddresses, "LocalSubnet", StringComparison.OrdinalIgnoreCase);
}
