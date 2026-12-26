using Umbrapen.Core;

namespace Umbrapen.App;

/// <summary>What the window says when no iPad can connect: the reason, then what the user can do.</summary>
internal static class ProblemTexts
{
    /// <summary>The same for the event log.</summary>
    public static LogEvent EventOf(ConnectionProblem problem) => problem switch
    {
        ConnectionProblem.NoNetwork => LogEvent.NoNetwork,
        ConnectionProblem.NotPrivate => LogEvent.NetworkNotPrivate,
        ConnectionProblem.SeveralNetworks => LogEvent.SeveralNetworks,
        ConnectionProblem.OtherNetworkInTheWay => LogEvent.OtherNetworkInTheWay,
        ConnectionProblem.NotHomeNetwork => LogEvent.NotHomeNetwork,
        ConnectionProblem.NetworkUnclear => LogEvent.NetworkUnclear,
        ConnectionProblem.FirewallMissing => LogEvent.FirewallMissing,
        ConnectionProblem.FirewallOther => LogEvent.FirewallOther,
        ConnectionProblem.PortTaken => LogEvent.PortTaken,
        ConnectionProblem.NoPage => LogEvent.NoPage,
        ConnectionProblem.NetworkChanged or ConnectionProblem.NetworkChangedWhileWaiting => LogEvent.NetworkChanged,
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };

    public static string Of(ConnectionProblem problem) => problem switch
    {
        ConnectionProblem.NoNetwork =>
            "This PC isn't on a network that your iPad can reach. Connect it to your home network and try again.",
        ConnectionProblem.NotPrivate =>
            "Windows treats this network as public, so Umbrapen doesn't connect here. If it is your own network, set it to private and try again.",
        ConnectionProblem.SeveralNetworks =>
            "This PC is on several private networks. Disconnect the others, such as a VPN, and try again.",
        ConnectionProblem.OtherNetworkInTheWay =>
            "Another connection on this PC, such as a VPN, a virtual machine or Wi-Fi beside a cable, gets in the way of your home network. Switch it off and try again.",
        ConnectionProblem.NotHomeNetwork =>
            "Umbrapen only works on a home network, and this one's addresses look different. If this is your home network, Umbrapen can't use it yet.",
        ConnectionProblem.NetworkUnclear =>
            "Windows didn't say clearly which network this PC is on. Try again, or restart Windows.",
        ConnectionProblem.FirewallMissing =>
            "Windows Firewall doesn't let your iPad in yet. An administrator has to allow it once: see \"Windows Firewall\" in Umbrapen's instructions. Then try again.",
        ConnectionProblem.FirewallOther =>
            "Another rule in Windows Firewall is in the way. An administrator has to remove it: see \"Windows Firewall\" in Umbrapen's instructions. Then try again.",
        ConnectionProblem.PortTaken =>
            $"Another program uses the port that Umbrapen needs ({ConnectionParts.Port}). Close it, or restart Windows, and try again.",
        ConnectionProblem.NoPage =>
            "This copy of Umbrapen isn't complete: the page for your iPad is missing. Please get a new copy of Umbrapen.",
        ConnectionProblem.NetworkChanged =>
            "The network changed, so your iPad was disconnected. Connect it again with a new code.",
        ConnectionProblem.NetworkChangedWhileWaiting =>
            "The network changed, so Umbrapen stopped waiting for your iPad. Choose Connect iPad to wait again.",
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };
}
