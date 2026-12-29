- URL: https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-getipforwardtable2 (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/win32/api/netlistmgr/nn-netlistmgr-inetwork (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/win32/nla/about-the-network-list-manager-api (updated 2025-03-11) ;
  https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.packagesignaturekind (updated 2025-11-21) ;
  https://learn.microsoft.com/en-us/windows/win32/api/icftypes/ne-icftypes-net_fw_edge_traversal_type (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/wsl/networking (updated 2026-06-02)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

**Routes.** "The GetIpForwardTable2 function retrieves the IP route entries on the local computer." The page names no privilege
that it needs, and doesn't say that it needs none.

**One network, several adapters.** `INetwork` "represents a network on the local machine. It can also represent a collection of
network connections with a similar network signature." `GetNetworkConnections`: "A network can have multiple connections to it from
different interfaces or different links from the same interface." "Each network is uniquely identified with a network signature
based on the uniquely identifiable properties of that network." The property `NA_NetworkClass` tells an identified network
(0x02) from "the special "Unidentified" network" (0x03). The pages don't say what the signature is made of.

**Who signed a package.** `PackageSignatureKind`: None = 0, "The package is not signed. For example, a Visual Studio project that
is running from layout (F5)." Developer = 1, for example "signed by an ISV for distrubution outside of the Microsoft Store" (sic).
Enterprise = 2. Store = 3, "The package is signed by the Windows Store." System = 4.

**Tried,** 2026-12-28, on one PC with Windows 11, without administrator rights: `GetStagedPackageOrigin` (`appmodel.h`, Windows SDK
10.0.26100.0, where `PackageOrigin_Store` is 3), which only takes a package's full name. For every package of the account its answer
fitted `SignatureKind` of `Get-AppxPackage`: Store gave 3, System 2, Developer 5. A made-up name gave error 4400. `kernel32.dll` didn't
have the function; `api-ms-win-appmodel-runtime-l1-1-1.dll` did.

**Edge traversal has four values.** DENY = 0, "always blocked". ALLOW, "always allowed". DEFER_TO_APP, "allowed when the
application sets the IPV6_PROTECTION_LEVEL socket option to PROTECTION_LEVEL_UNRESTRICTED". DEFER_TO_USER, "The user is prompted".

**WSL.** "By default WSL uses a NAT (Network Address Translation) based architecture". Its examples have addresses such as
`172.30.98.229`, with Windows at `172.30.96.1`. The page doesn't say how Windows chooses that range.
