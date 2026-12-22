namespace Umbrapen.Platform.Tests;

public class FirewallTests
{
    private const string Program = @"X:\Apps\Umbrapen.exe";
    private const int Port = 47810;

    /// <summary>What scripts/firewall-allow.ps1 makes.</summary>
    private static readonly FirewallRule Ours = new(
        Program, IsEnabled: true, IsInbound: true, IsAllow: true, Protocol: 6, "47810", "LocalSubnet", Profiles: 2);

    public static TheoryData<FirewallRule> TooWide =>
    [
        Ours with { IsAllow = false },
        Ours with { Protocol = 17 },
        Ours with { Protocol = 256, LocalPorts = null },
        Ours with { LocalPorts = "*" },
        Ours with { LocalPorts = "47810,47811" },
        Ours with { RemoteAddresses = "*" },
        Ours with { Profiles = 6 },
        Ours with { Profiles = int.MaxValue },
    ];

    [Fact]
    public void The_rule_of_the_script_is_enough() =>
        Assert.Equal(FirewallAccess.Allowed, Firewall.Check([Ours], Program.ToUpperInvariant(), Port));

    [Theory]
    [MemberData(nameof(TooWide))]
    public void Another_rule_for_the_program_is_noticed_even_beside_ours(FirewallRule other)
    {
        Assert.Equal(FirewallAccess.OtherRules, Firewall.Check([Ours, other], Program, Port));
        Assert.Equal(FirewallAccess.OtherRules, Firewall.Check([other], Program, Port));
    }

    [Fact]
    public void Rules_that_do_not_apply_count_as_none()
    {
        FirewallRule[] rules =
        [
            Ours with { IsEnabled = false },
            Ours with { IsInbound = false },
            Ours with { Program = @"X:\Other\Umbrapen.exe" },
            Ours with { Program = null },
        ];

        Assert.Equal(FirewallAccess.Missing, Firewall.Check(rules, Program, Port));
    }

    [Fact]
    public void Windows_lists_its_rules_without_administrator_rights()
    {
        var rules = Firewall.Read();

        Assert.Contains(rules, r => r is { IsInbound: true, IsAllow: true, Protocol: 6, LocalPorts.Length: > 0 });
        Assert.Contains(rules, r => r is { IsInbound: false });
        // The words that Check looks for. If this fails, Windows writes them in another way.
        Assert.Contains(rules, r => r.RemoteAddresses == "LocalSubnet");
        Assert.Contains(rules, r => (r.Profiles & 2) != 0);
    }
}
