using System.Dynamic;

namespace Umbrapen.Platform.Tests;

public class FirewallTests
{
    private const string Program = @"X:\Apps\Umbrapen.exe";
    private const int Port = 47810;

    /// <summary>The identity that the switch of the attack test works under (F6). Written out: no build here has it.</summary>
    private const string TestIdentity = "UmbrapenPackageTest";

    /// <summary>What scripts/firewall-allow.ps1 makes.</summary>
    private static readonly FirewallRule Ours = new(
        Program, IsEnabled: true, IsInbound: true, IsAllow: true, Protocol: 6, "47810", "LocalSubnet", Profiles: 2,
        EdgeTraversal: 0);

    /// <summary>What Windows makes from a package's manifest (F2, seen in step 0 of docs/own-network-check.md).</summary>
    private static readonly FirewallRule AnySender = Ours with { RemoteAddresses = "*" };

    private static readonly OwnPackage? TestPackage = OwnPackage.From($"{TestIdentity}_1.0.0.0_x64__0abc", 1);

    /// <summary>Each differs from the script's rule in one property. The rule for any sender is not among them.</summary>
    private static readonly (string What, Func<FirewallRule, FirewallRule> Change)[] _wrong =
    [
        ("blocks", rule => rule with { IsAllow = false }),
        ("UDP", rule => rule with { Protocol = 17 }),
        ("all protocols", rule => rule with { Protocol = 256, LocalPorts = null }),
        ("all ports", rule => rule with { LocalPorts = "*" }),
        ("no ports", rule => rule with { LocalPorts = null }),
        ("another port", rule => rule with { LocalPorts = "47811" }),
        ("two ports", rule => rule with { LocalPorts = "47810,47811" }),
        ("a range of ports", rule => rule with { LocalPorts = "47810-47811" }),
        ("public", rule => rule with { Profiles = 4 }),
        ("domain", rule => rule with { Profiles = 1 }),
        ("private and domain", rule => rule with { Profiles = 3 }),
        ("private and public", rule => rule with { Profiles = 6 }),
        ("all networks", rule => rule with { Profiles = int.MaxValue }),
        ("no network", rule => rule with { Profiles = 0 }),
        ("an address", rule => rule with { RemoteAddresses = "192.168.1.7/255.255.255.255" }),
        ("a list of addresses", rule => rule with { RemoteAddresses = "LocalSubnet,10.0.0.0/255.0.0.0" }),
        ("any sender and more", rule => rule with { RemoteAddresses = "*,LocalSubnet" }),
        ("no word about senders", rule => rule with { RemoteAddresses = null }),
        ("empty about senders", rule => rule with { RemoteAddresses = "" }),
        ("edge traversal allowed", rule => rule with { EdgeTraversal = 1 }),
        ("edge traversal, the program decides", rule => rule with { EdgeTraversal = 2 }),
        ("edge traversal, the user decides", rule => rule with { EdgeTraversal = 3 }),
        ("edge traversal, unknown", rule => rule with { EdgeTraversal = 4 }),
    ];

    /// <summary>Every kind of package, with the switch's identity or without the switch. Only the last one counts.</summary>
    private static readonly (string What, OwnPackage? Package, string? SwitchedFor, bool Counts)[] _packages =
    [
        ("none", null, null, false),
        ("none, with the switch", null, TestIdentity, false),
        ("unreadable", OwnPackage.From("", 0), null, false),
        ("unreadable, with the switch", OwnPackage.From(TestIdentity, 0), TestIdentity, false),
        ("loose files of another identity", OwnPackage.From("Somebody.Else_1.0.0.0_x64__0abc", 1), null, false),
        ("another identity, with the switch", OwnPackage.From("Somebody.Else_1.0.0.0_x64__0abc", 1), TestIdentity, false),
        ("a longer name", OwnPackage.From($"{TestIdentity}2_1.0.0.0_x64__0abc", 1), TestIdentity, false),
        ("other capitals", OwnPackage.From("umbrapenpackagetest_1.0.0.0_x64__0abc", 1), TestIdentity, false),
        ("the test identity as the publisher", OwnPackage.From($"Else_1.0.0.0_x64__{TestIdentity}", 1), TestIdentity, false),
        ("the Store's", OwnPackage.From("1Quix.Umbrapen_1.0.0.0_x64__0abc", 3), null, false),
        ("the Store's, with the switch", OwnPackage.From("1Quix.Umbrapen_1.0.0.0_x64__0abc", 3), TestIdentity, false),
        ("the test identity without the switch", TestPackage, null, false),
        ("the test identity from the Store", OwnPackage.From($"{TestIdentity}_1.0.0.0_x64__0abc", 3), null, false),
        ("both", TestPackage, TestIdentity, true),
    ];

    [Fact]
    public void A_rule_for_any_sender_counts_in_the_test_package_with_the_switch_and_nowhere_else()
    {
        foreach (var (what, package, switchedFor, counts) in _packages)
        {
            var expected = counts ? FirewallAccess.Allowed : FirewallAccess.OtherRules;
            Assert.True(expected == Firewall.Check([AnySender], Program, Port, package, switchedFor), what);
            // Beside the script's rule too: one refused rule is enough (F5).
            Assert.True(expected == Firewall.Check([Ours, AnySender], Program, Port, package, switchedFor), what);
            Assert.True(expected == Firewall.Check([AnySender, Ours], Program, Port, package, switchedFor), what);
        }
    }

    [Fact]
    public void The_rule_of_the_script_is_enough_in_every_kind_of_package()
    {
        foreach (var (what, package, switchedFor, _) in _packages)
        {
            var access = Firewall.Check([Ours], Program.ToUpperInvariant(), Port, package, switchedFor);
            Assert.True(access == FirewallAccess.Allowed, what);
        }
    }

    [Fact]
    public void Any_other_rule_is_refused_in_every_kind_of_package_even_beside_a_good_one()
    {
        foreach (var (whatPackage, package, switchedFor, _) in _packages)
        {
            foreach (var (what, change) in _wrong)
            {
                foreach (var good in new[] { Ours, AnySender })
                {
                    var bad = change(good);
                    foreach (var rules in new FirewallRule[][] { [bad], [good, bad], [bad, good] })
                    {
                        var access = Firewall.Check(rules, Program, Port, package, switchedFor);
                        Assert.True(access == FirewallAccess.OtherRules, $"{what}, {good.RemoteAddresses}: {whatPackage}");
                    }
                }
            }
        }
    }

    [Fact]
    public void Rules_that_do_not_apply_count_as_none()
    {
        foreach (var good in new[] { Ours, AnySender })
        {
            FirewallRule[] rules =
            [
                good with { IsEnabled = false },
                good with { IsInbound = false },
                good with { Program = @"X:\Other\Umbrapen.exe" },
                good with { Program = null },
            ];

            foreach (var (what, package, switchedFor, _) in _packages)
            {
                var expected = package is { IsFromStore: true } ? FirewallAccess.MissingInStore : FirewallAccess.Missing;
                Assert.True(expected == Firewall.Check(rules, Program, Port, package, switchedFor), what);
                Assert.True(expected == Firewall.Check([], Program, Port, package, switchedFor), what);
            }
        }
    }

    [Fact]
    public void A_rule_that_writes_the_programs_path_in_another_way_is_still_ours()
    {
        const string program = @"X:\Program Files\Umbrapen\Umbrapen.exe";
        var good = Ours with { Program = program };
        Assert.Equal(FirewallAccess.Allowed, Firewall.Check([good], program, Port, null));

        // The same path, so it counts like any other.
        var prefixed = good with { Program = @"\\?\" + program };
        Assert.Equal(FirewallAccess.Allowed, Firewall.Check([prefixed], program, Port, null));
        Assert.Equal(FirewallAccess.Allowed, Firewall.Check([good], prefixed.Program!, Port, null));
        Assert.Equal(FirewallAccess.OtherRules, Firewall.Check([good, prefixed with { IsAllow = false }], program, Port, null));

        // Perhaps the same path, so it is refused, as narrow as it may be.
        foreach (var path in new[]
        {
            @"X:\PROGRA~1\Umbrapen\Umbrapen.exe", @"x:\progra~2\umbrapen\UMBRAP~1.EXE", @"\\?\X:\PROGRA~1\Umbrapen\Umbrapen.exe",
        })
        {
            var rule = good with { Program = path };
            Assert.True(FirewallAccess.OtherRules == Firewall.Check([rule], program, Port, null), path);
            Assert.True(FirewallAccess.OtherRules == Firewall.Check([good, rule], program, Port, null), path);
            // And when it is this copy that was started by its short name.
            Assert.True(FirewallAccess.OtherRules == Firewall.Check([good], path, Port, null), path);
        }

        // A path with a real ~ in it.
        const string tilde = @"X:\~mine\Umbrapen.exe";
        Assert.Equal(FirewallAccess.Allowed, Firewall.Check([good with { Program = tilde }], tilde, Port, null));

        // Another program's.
        foreach (var path in new[]
        {
            @"X:\PROGRA~1\Umbrapen\Other.exe", @"Y:\PROGRA~1\Umbrapen\Umbrapen.exe", @"X:\PROGRA~1\Umbrapen.exe",
            @"X:\PROGRA~1\Other\Umbrapen.exe", @"\\?\X:\Other\Umbrapen\Umbrapen.exe", "",
        })
        {
            var rule = good with { Program = path, IsAllow = false };
            Assert.True(FirewallAccess.Allowed == Firewall.Check([good, rule], program, Port, null), path);
        }
    }

    [Fact]
    public void An_answer_about_edge_traversal_that_is_no_number_refuses_the_rule()
    {
        var rule = new ExpandoObject();
        var properties = (IDictionary<string, object?>)rule;
        Assert.Equal(Firewall.UnreadableEdgeTraversal, Firewall.EdgeTraversalOf(rule));
        foreach (var answer in new object?[] { null, "0", 0L, 0x1_0000_0000L, 0.4 })
        {
            properties["EdgeTraversalOptions"] = answer;
            Assert.Equal(Firewall.UnreadableEdgeTraversal, Firewall.EdgeTraversalOf(rule));
        }

        properties["EdgeTraversalOptions"] = 3;
        Assert.Equal(3, Firewall.EdgeTraversalOf(rule));
        Assert.Equal(
            FirewallAccess.OtherRules,
            Firewall.Check([Ours with { EdgeTraversal = Firewall.UnreadableEdgeTraversal }], Program, Port, null));
    }

    /// <summary>These tests run on a build without the switch, as a release is.</summary>
    [Fact]
    public void An_ordinary_build_takes_a_rule_for_any_sender_in_no_package()
    {
        foreach (var (what, package, _, _) in _packages)
            Assert.True(FirewallAccess.OtherRules == Firewall.Check([AnySender], Program, Port, package), what);
        Assert.DoesNotContain(typeof(Firewall).Assembly.GetTypes(), type => type.Name.Contains("AttackTest"));
    }

    [Theory]
    [InlineData("Some.Name_1.2.3.0_x64__0abc", 3, "Some.Name", true)]
    [InlineData("Some.Name_1.2.3.0_neutral_split_0abc", 1, "Some.Name", false)]
    [InlineData("Some.Name_1.2.3.0_x64__0abc", 0, "Some.Name", false)]
    [InlineData("Some.Name_1.2.3.0_x64__0abc", 5, "Some.Name", false)]
    public void A_packages_full_name_tells_its_identity(string fullName, int origin, string name, bool isFromStore) =>
        Assert.Equal(new OwnPackage(name, isFromStore), OwnPackage.From(fullName, origin));

    [Theory]
    [InlineData("")]
    [InlineData("Some.Name")]
    [InlineData("_1.2.3.0_x64__0abc")]
    [InlineData("Some.Name_1.2.3.0_x64_0abc")]
    [InlineData("Some_Name_1.2.3.0_x64__0abc")]
    public void An_unclear_name_is_no_package(string fullName) => Assert.Null(OwnPackage.From(fullName, 3));

    [Fact]
    public void Windows_says_that_the_tests_run_from_no_package() => Assert.Null(OwnPackage.Read());

    [Fact]
    public void Windows_can_be_asked_where_a_package_comes_from()
    {
        // Nobody has this package. The test is that the function is there, under this name in this DLL.
        var result = NativeMethods.GetStagedPackageOrigin("Umbrapen.Nobody_1.0.0.0_x64__0123456789abc", out _);

        Assert.NotEqual(0, result);
    }

    [Fact]
    public void Windows_lists_its_rules_without_administrator_rights()
    {
        var rules = Firewall.Read();

        Assert.Contains(rules, r => r is { IsInbound: true, IsAllow: true, Protocol: 6, LocalPorts.Length: > 0 });
        Assert.Contains(rules, r => r is { IsInbound: false });
        // The words that Check looks for. If this fails, Windows writes them in another way.
        Assert.Contains(rules, r => r.RemoteAddresses == "LocalSubnet");
        Assert.Contains(rules, r => r.RemoteAddresses == "*");
        Assert.Contains(rules, r => (r.Profiles & 2) != 0);
        Assert.Contains(rules, r => r.EdgeTraversal == 0);
        Assert.All(rules, r => Assert.InRange(r.EdgeTraversal, 0, 3));
    }
}
