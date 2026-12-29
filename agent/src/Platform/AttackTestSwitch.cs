#if ATTACK_TEST
namespace Umbrapen.Platform;

/// <summary>
/// Only in the package for the attack test, which is never released (rule F6 of docs/own-network-check.md). This type's
/// name and the identity are what scripts/guards/check_package.py refuses in a package, so no code of an ordinary build may hold them.
/// </summary>
internal static class AttackTestSwitch
{
    /// <summary>The Identity in agent/packaging/store-test/attack/AppxManifest.xml. The switch works under no other.</summary>
    public const string Identity = "UmbrapenPackageTest";
}
#endif
