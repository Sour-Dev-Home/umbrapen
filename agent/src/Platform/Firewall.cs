using System.Collections;
using System.Globalization;

namespace Umbrapen.Platform;

/// <summary>Reads the rules of Windows Firewall. It changes nothing and needs no administrator rights.</summary>
public static class Firewall
{
    private const int Tcp = 6;
    private const int PrivateNetworks = 2;
    private const int Inbound = 1;
    private const int Allow = 1;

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
                (int)rule.Profiles));
        }

        return rules;
    }

    /// <summary>What the rules mean for one program that listens on one TCP port.</summary>
    public static FirewallAccess Check(IEnumerable<FirewallRule> rules, string program, int port)
    {
        var own = rules.Where(r => r.IsEnabled && r.IsInbound && IsFor(r, program)).ToList();
        if (own.Count == 0)
            return FirewallAccess.Missing;
        return own.All(r => IsNarrow(r, port)) ? FirewallAccess.Allowed : FirewallAccess.OtherRules;
    }

    private static bool IsFor(FirewallRule rule, string program) =>
        rule.Program is { } path
        && string.Equals(Environment.ExpandEnvironmentVariables(path), program, StringComparison.OrdinalIgnoreCase);

    private static bool IsNarrow(FirewallRule rule, int port) =>
        rule is { IsAllow: true, Protocol: Tcp, Profiles: PrivateNetworks }
        && string.Equals(rule.RemoteAddresses, "LocalSubnet", StringComparison.OrdinalIgnoreCase)
        && rule.LocalPorts == port.ToString(CultureInfo.InvariantCulture);
}
