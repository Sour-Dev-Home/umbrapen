- URL: https://learn.microsoft.com/en-us/windows/win32/api/netlistmgr/ne-netlistmgr-nlm_network_category ;
  https://learn.microsoft.com/en-us/windows/win32/api/netlistmgr/nn-netlistmgr-inetworkconnection ;
  https://learn.microsoft.com/en-us/powershell/module/netsecurity/new-netfirewallrule ;
  https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/windows-firewall/rules ;
  https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings
- Read: 2026-12-22
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

**Category.** `NLM_NETWORK_CATEGORY_PUBLIC` = 0: "The network is a public (untrusted) network."
`NLM_NETWORK_CATEGORY_PRIVATE` = 1: "The network is a private (trusted) network."
`NLM_NETWORK_CATEGORY_DOMAIN_AUTHENTICATED` = 2. "The private or public network categories must never be used to assume
which Windows Firewall ports are open." The pages don't say whether reading it needs administrator rights.

**Connection.** `INetworkConnection`: "The GetAdapterID method returns the ID of the network adapter used by this
connection." "The GetNetwork method returns the network associated with the connection."

**Firewall rule.** `New-NetFirewallRule` takes `-Program` ("Specifies the path and file name of the program for which the
rule allows traffic."), `-LocalPort`, `-Protocol`, `-Profile` (Any, Domain, Private, Public, NotApplicable) and
`-RemoteAddress`, whose keywords include `LocalSubnet`. `[NEEDS VERIFICATION: whether LocalSubnet covers IPv6]`

**The pop-up.** "If the user has admin permissions, they're prompted. If they respond No or cancel the prompt, block
rules are created. Two rules are typically created, one each for TCP and UDP traffic." "If the user isn't a local admin
and they are prompted, block rules are created. It doesn't matter what option is selected." "Explicit block rules take
precedence over any conflicting allow rules."

**Settings page.** `ms-settings:network-status` opens the network status page.
