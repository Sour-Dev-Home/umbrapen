using Umbrapen.Core;

namespace Umbrapen.App;

/// <summary>What the window says when no iPad can connect: the reason, then what the user can do.</summary>
internal static class ProblemTexts
{
    /// <summary>A sender from another network was refused, while a code shows or the PC waits.</summary>
    public const string FromOutside =
        "A device on another network tried to connect and was turned away. If it was your iPad, connect it to the same Wi-Fi as this PC and turn off the iPad's VPN.";

    /// <summary><see cref="ConnectionProblem.NotAccepting"/> beside the code, where there is no "Add iPad".</summary>
    public const string NotAcceptingTheCode =
        "Umbrapen can't take connections right now. Choose Cancel, then ask for a new code. If that doesn't help, restart Windows.";

    /// <summary>The same when the code has expired.</summary>
    public const string NotAcceptingAfterTheCode =
        "Umbrapen can't take connections right now. Choose Show a new code to try again. If that doesn't help, restart Windows.";

    /// <summary>The same on the list of iPads while one is connected: a new code opens a new port, which ends that.</summary>
    public const string AddingDisconnects =
        "Umbrapen can't take new connections right now. Add iPad would disconnect the iPad that is connected.";

    /// <summary>The same for the event log.</summary>
    public static LogEvent EventOf(ConnectionProblem problem) => problem switch
    {
        ConnectionProblem.NoNetwork => LogEvent.NoNetwork,
        ConnectionProblem.NotPrivate => LogEvent.NetworkNotPrivate,
        ConnectionProblem.SeveralNetworks => LogEvent.SeveralNetworks,
        ConnectionProblem.OtherNetworkInTheWay => LogEvent.OtherNetworkInTheWay,
        ConnectionProblem.NotHomeNetwork => LogEvent.NotHomeNetwork,
        ConnectionProblem.NetworkUnclear => LogEvent.NetworkUnclear,
        ConnectionProblem.FirewallMissing or ConnectionProblem.FirewallMissingInStore => LogEvent.FirewallMissing,
        ConnectionProblem.FirewallUnclear => LogEvent.FirewallUnclear,
        ConnectionProblem.FirewallOther or ConnectionProblem.FirewallOtherInStore => LogEvent.FirewallOther,
        ConnectionProblem.PortTaken => LogEvent.PortTaken,
        // Its older name, and the number that logs have for it.
        ConnectionProblem.MissingFile => LogEvent.NoPage,
        ConnectionProblem.NetworkChanged or ConnectionProblem.NetworkChangedWhileWaiting => LogEvent.NetworkChanged,
        ConnectionProblem.NotAccepting => LogEvent.NotAccepting,
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };

    public static string Of(ConnectionProblem problem) => problem switch
    {
        ConnectionProblem.NoNetwork =>
            "This PC isn't on a network that your iPad can reach. Connect it to your home network and try again.",
        ConnectionProblem.NotPrivate =>
            "Windows treats this network as public, so Umbrapen doesn't connect here. If it is your own network, set it to private and try again.",
        ConnectionProblem.SeveralNetworks =>
            "This PC has more than one connection, such as cable and Wi-Fi, or a VPN. Keep only the one that your iPad uses, and try again.",
        ConnectionProblem.OtherNetworkInTheWay =>
            "Another connection on this PC, such as a VPN, a virtual machine or Wi-Fi beside a cable, gets in the way of your home network. Switch it off and try again.",
        ConnectionProblem.NotHomeNetwork =>
            "Umbrapen only works on a home network, and this one's addresses look different. If this is your home network, Umbrapen can't use it yet.",
        ConnectionProblem.NetworkUnclear =>
            "Windows didn't say clearly which network this PC is on. Try again, or restart Windows.",
        ConnectionProblem.FirewallMissing =>
            "Windows Firewall doesn't let your iPad in yet. An administrator has to allow it once: see \"Windows Firewall\" in Umbrapen's instructions. Then try again.",
        ConnectionProblem.FirewallUnclear =>
            "Windows didn't say whether its firewall lets your iPad in. Try again, or restart Windows.",
        // [NEEDS VERIFICATION: that installing it again makes the rule]
        ConnectionProblem.FirewallMissingInStore =>
            "Windows Firewall doesn't let your iPad in yet. Install Umbrapen again from the Microsoft Store, then pair your iPad again. If that doesn't help, choose Report a problem.",
        ConnectionProblem.FirewallOther =>
            "Another rule in Windows Firewall is in the way. An administrator has to remove it: see \"Windows Firewall\" in Umbrapen's instructions. Then try again.",
        // No word about removing it or installing again: that brings the package's own rule back.
        ConnectionProblem.FirewallOtherInStore =>
            "Another rule in Windows Firewall is in the way. Choose Report a problem, and we'll help you.",
        ConnectionProblem.PortTaken =>
            $"Another program uses the port that Umbrapen needs ({ConnectionParts.Port}). Close it, or restart Windows, and try again.",
        ConnectionProblem.MissingFile =>
            "This copy of Umbrapen isn't complete: one of its files is missing or damaged. Please get a new copy of Umbrapen.",
        ConnectionProblem.NetworkChanged =>
            "The network changed, so your iPad was disconnected. Choose Connect iPad. If it doesn't come back, choose Add iPad and scan the code. It stays paired.",
        ConnectionProblem.NetworkChangedWhileWaiting =>
            "The network changed, so Umbrapen stopped waiting for your iPad. Choose Connect iPad to wait again.",
        ConnectionProblem.NotAccepting =>
            "Umbrapen can't take connections right now. Choose Add iPad to try again. If that doesn't help, restart Windows.",
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };
}
