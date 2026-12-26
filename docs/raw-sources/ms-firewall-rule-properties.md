- URL: https://learn.microsoft.com/en-us/windows/win32/api/netfw/nn-netfw-inetfwrule ;
  https://learn.microsoft.com/en-us/windows/win32/api/netfw/nn-netfw-inetfwrule3 ;
  https://learn.microsoft.com/en-us/windows/win32/api/netfw/nf-netfw-inetfwrule-get_edgetraversal ;
  https://learn.microsoft.com/en-us/windows/win32/api/netfw/nf-netfw-inetfwrule-get_remoteaddresses
  (all updated 2024-02-22)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

**What a rule can say.** `INetFwRule` has Action, ApplicationName, Direction, EdgeTraversal, Enabled, Interfaces, InterfaceTypes,
LocalAddresses, LocalPorts, Profiles, Protocol, RemoteAddresses, RemotePorts and ServiceName, besides names and ICMP types.

**Who may connect.** RemoteAddresses: "The default value is "\*"." ""\*" indicates any remote address. If present, this must be
the only token included." ""LocalSubnet" indicates any local address on the local subnet. This token is not case-sensitive."
Other tokens: "Defaultgateway", "DHCP", "DNS", "WINS", subnets, addresses and ranges.

**Edge traversal.** "The EdgeTraversal property indicates that specific inbound traffic is allowed to tunnel through NATs and
other edge devices using the Teredo tunneling technology. In order for this setting to work correctly, the application or
service with the inbound firewall rule needs to support IPv6." "New rules have the EdgeTraversal property disabled by default."

**Packages.** `INetFwRule3::get_LocalAppPackageId`: "Specifies the package identifier or the app container identifier of a
process, whether from a Windows Store app or a desktop app." `get_LocalUserOwner`: "the user security identifier (SID) of the
user who is the owner of the rule."

**Tried** without administrator rights, on one PC with Windows 11, 2026-12-25, through `HNetCfg.FwPolicy2` in PowerShell:
`LocalAppPackageId` was empty for every rule, although rules that belong to Store apps were in the list (they name no program
and have a `LocalUserOwner`). The control: `serviceName`, read the same way, was filled in for many rules. So that field can't
be relied on to tell a Store app's rule from a rule for all programs.
