namespace Umbrapen.Platform;

/// <summary>One rule of Windows Firewall, in the words that Windows uses for it.</summary>
/// <param name="Program">The program's path, or nothing when the rule is for all.</param>
/// <param name="IsInbound">Whether it is about connections from outside.</param>
/// <param name="Protocol">The IP protocol's number: 6 is TCP.</param>
/// <param name="LocalPorts">The PC's ports, or nothing when the protocol has none.</param>
/// <param name="RemoteAddresses">Who may connect.</param>
/// <param name="Profiles">The kinds of network, as bits: 2 is private.</param>
public sealed record FirewallRule(
    string? Program, bool IsEnabled, bool IsInbound, bool IsAllow, int Protocol, string? LocalPorts,
    string? RemoteAddresses, int Profiles);
