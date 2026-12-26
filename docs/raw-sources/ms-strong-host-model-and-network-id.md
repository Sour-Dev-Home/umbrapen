- URL: https://learn.microsoft.com/en-us/previous-versions/technet-magazine/cc137807(v=msdn.10) ("The Cable Guy: Strong and Weak
  Host Models", 2008, updated 2022-01-21) ;
  https://learn.microsoft.com/en-us/windows/win32/api/netlistmgr/nf-netlistmgr-inetwork-getnetworkid (updated 2024-02-22)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

**Strong host.** "With strong host receives, the host can only receive packets on an interface if the interface is assigned the
destination IP address of the packet being received." "With strong host sends, the host can only send packets on an interface if
the interface is assigned the source IP address of the packet being sent."

**Windows' default.** "The Next Generation TCP/IP stack in Windows Vista and Windows Server 2008 supports strong host sends and
receives for both IPv4 and IPv6 by default on all interfaces except the Teredo tunneling interface for a Teredo host-specific
relay." It can be changed per interface: `netsh interface ipv4 set interface ... weakhostreceive=enabled|disabled`.

The page is from 2008 and about a host "that is not acting as a router". It doesn't say what holds on Windows 11, or when the PC
forwards packets, for a mobile hotspot or for virtual machines `[NEEDS VERIFICATION]`.

**Network id.** `INetwork::GetNetworkId`: "returns the unique identifier of a network." It "will return S_OK even if the network
requested has been deleted."
