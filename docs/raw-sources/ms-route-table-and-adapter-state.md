- URL: https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-getipforwardtable2 (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/win32/api/netioapi/ns-netioapi-mib_ipforward_table2 (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/win32/api/netioapi/ns-netioapi-mib_ipforward_row2 ;
  https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-freemibtable (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/win32/api/netioapi/ns-netioapi-ip_address_prefix ;
  https://learn.microsoft.com/en-us/windows/win32/api/iptypes/ns-iptypes-ip_adapter_unicast_address_lh ;
  https://learn.microsoft.com/en-us/windows/win32/api/ifdef/ne-ifdef-if_oper_status ;
  https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-getifentry2ex ;
  https://learn.microsoft.com/en-us/windows/wsl/networking ;
  https://github.com/docker/docs/blob/main/content/manuals/desktop/settings-and-maintenance/settings.md ;
  https://github.com/tailscale/tailscale/blob/main/cmd/tailscale/cli/up.go ;
  https://github.com/tailscale/tailscale/blob/main/ipn/prefs.go
- Read: 2026-12-26
- Licence: quoted for review (Microsoft Learn). Docker's documentation: Apache License 2.0
  (https://github.com/docker/docs/blob/main/LICENSE). Tailscale's source: BSD 3-Clause, "Copyright (c) 2020 Tailscale Inc &
  contributors." (https://github.com/tailscale/tailscale/blob/main/LICENSE). Short excerpts of both
- Commit: not recorded; read as web pages, and the last three on their main branch. The layout below is from `netioapi.h` and
  `ws2ipdef.h` of the Windows SDK 10.0.26100.0

**The list of routes.** `GetIpForwardTable2`: "If the function succeeds, the return value is NO_ERROR." Its errors include
ERROR_NOT_FOUND, "No IP route entries as specified in the Family parameter were found", and ERROR_NOT_SUPPORTED, "if no IPv4 stack
is on the local computer". "When these returned structures are no longer required, free the memory by calling the FreeMibTable."
The page doesn't say what the pointer holds after an error. It doesn't say either whether routes of an adapter that is down are listed.

**Its layout.** "The MIB_IPFORWARD_TABLE2 structure may contain padding for alignment between the NumEntries member and the first
MIB_IPFORWARD_ROW2 array entry", and between the rows. Worked out from the headers, not stated on a page: the first row at byte 8; a
row is 104 bytes, with the adapter's index at 8, the destination's address family at 12, its IPv4 address at 16 and its prefix
length at 40. `NetworkReaderTests` compares what is read there with what .NET says about the same adapters.

**An adapter's index.** "This index value may change when a network adapter is disabled and then enabled, or under other
circumstances, and should not be considered persistent."

**A prefix length.** "For a unicast IPv4 address, any value greater than 32 is an illegal value." "A value of 255 is commonly used to
represent an illegal value."

**An adapter's state** (`IF_OPER_STATUS`). Up: "able to pass packets". Down: "unable to pass packets". Not present and lower layer down are
each "a refinement on the down state". Unknown: "The interface status is unknown." Dormant: "not in a condition to pass packets", "in a
pending state, waiting for some external event".

**The state of one adapter.** `GetIfEntry2Ex`
"retrieves the specified level of information for the specified interface"; level 2 gives "The values of state (without statistics)". "If no
value was set for the InterfaceLuid member (the value of this member was set to zero), then the InterfaceIndex member is next used".
Minimum: Windows 10, version 1703. Worked out from the header: `MIB_IF_ROW2` is 1,352 bytes, with the index at 8 and the state at 1156;
`NetworkReaderTests` compares the state with .NET's.

**WSL.** "By default WSL uses a NAT based architecture, and we recommend trying the new Mirrored networking mode". That mode has "the
goal of 'mirroring' the network interfaces that you have on Windows into Linux". What it adds to Windows' own adapters and routes
isn't said `[NEEDS VERIFICATION]`.

**Docker Desktop.** Its setting "Docker subnet": "Set a custom subnet to avoid conflicts with IPs in your environment. Docker Desktop
uses a private IPv4 network for internal services, including a DNS server and HTTP proxy. Default: `192.168.65.0/24`." The page doesn't say
whether Windows gets an adapter or a route for it `[NEEDS VERIFICATION]`.

**Tailscale.** `--accept-routes`: "accept routes advertised by other Tailscale nodes". Its default comes from `DefaultRouteAll` in
`ipn/prefs.go` (main branch): `case "windows", "android", "ios": return true`.
