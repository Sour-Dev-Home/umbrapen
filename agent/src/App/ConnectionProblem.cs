namespace Umbrapen.App;

/// <summary>Why no iPad can connect.</summary>
internal enum ConnectionProblem
{
    /// <summary>The PC is on no network that the agent can use.</summary>
    NoNetwork,

    /// <summary>Windows doesn't mark the network as private.</summary>
    NotPrivate,

    /// <summary>The PC is on several private networks.</summary>
    SeveralNetworks,

    /// <summary>Another adapter reaches the same addresses.</summary>
    OtherNetworkInTheWay,

    /// <summary>The network's addresses or its size are no home network's.</summary>
    NotHomeNetwork,

    /// <summary>Windows didn't say clearly which network the PC is on.</summary>
    NetworkUnclear,

    /// <summary>The firewall has no rule for the agent.</summary>
    FirewallMissing,

    /// <summary>Windows didn't say which rules the firewall has.</summary>
    FirewallUnclear,

    /// <summary>The firewall has no rule for the agent, which was installed from the Microsoft Store.</summary>
    FirewallMissingInStore,

    /// <summary>The firewall has a rule for the agent that the script didn't make.</summary>
    FirewallOther,

    /// <summary>The firewall has another rule for the agent, which was installed from the Microsoft Store.</summary>
    FirewallOtherInStore,

    /// <summary>Windows or another program has the port.</summary>
    PortTaken,

    /// <summary>A file of the program is missing or damaged: in a development build nearly always the page.</summary>
    MissingFile,

    /// <summary>The network changed while the agent listened.</summary>
    NetworkChanged,

    /// <summary>The network changed while the agent waited for a paired iPad.</summary>
    NetworkChangedWhileWaiting,

    /// <summary>The port is open, and Windows keeps failing to give connections. It stays open (S3b).</summary>
    NotAccepting,
}
