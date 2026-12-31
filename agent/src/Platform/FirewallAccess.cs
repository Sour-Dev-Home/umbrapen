namespace Umbrapen.Platform;

/// <summary>Whether Windows Firewall lets an iPad reach the agent, and nothing more (ADR 0012).</summary>
public enum FirewallAccess
{
    /// <summary>No rule for the program. Windows would ask the user, and make block rules after a "no".</summary>
    Missing,

    /// <summary>The same in a package from the Microsoft Store, whose manifest asks Windows for the rule.</summary>
    MissingInStore,

    /// <summary>
    /// Only rules as narrow as the one of <c>scripts/firewall-allow.ps1</c>. In a package from the Microsoft Store, and in
    /// the one for the attack test, also the one that Windows makes from its manifest (F2 in docs/own-network-check.md).
    /// </summary>
    Allowed,

    /// <summary>Another rule for the program blocks it, or lets more in.</summary>
    OtherRules,

    /// <summary>The same in a package from the Microsoft Store, where installing again brings the package's rule back.</summary>
    OtherRulesInStore,
}
