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
        ConnectionProblem.FirewallMissing =>
            "Windows Firewall doesn't let your iPad in yet. Run scripts\\firewall-allow.ps1 once as administrator and try again.",
        ConnectionProblem.FirewallOther =>
            "Windows Firewall has another rule for Umbrapen that is in the way. Run scripts\\firewall-allow.ps1 as administrator to see it.",
        ConnectionProblem.PortTaken =>
            $"Another program uses the port that Umbrapen needs ({ConnectionParts.Port}). Close it, or restart Windows, and try again.",
        ConnectionProblem.NoPage =>
            "This copy of Umbrapen has no page for your iPad. Build the page, then Umbrapen, and try again.",
        ConnectionProblem.NetworkChanged =>
            "The network changed, so your iPad was disconnected. Choose Add iPad to connect it again.",
        ConnectionProblem.NetworkChangedWhileWaiting =>
            "The network changed, so Umbrapen stopped waiting for your iPad. Choose Connect iPad to wait again.",
        _ => throw new ArgumentOutOfRangeException(nameof(problem)),
    };
}
