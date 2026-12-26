- URL: https://www.rfc-editor.org/rfc/rfc2131.txt (DHCP, 1997) ; https://www.rfc-editor.org/rfc/rfc6762.txt (Multicast DNS, 2013) ;
  https://learn.microsoft.com/en-nz/archive/blogs/teamdhcp/talks-with-experts (an archived blog of Microsoft's DHCP team)
- Read: 2026-12-26
- Licence: quoted for review (IETF Trust; Microsoft)
- Commit: n/a

## RFC 2131, how a device gets its address

Section 1.6, the design goals:
> Retain DHCP client configuration across DHCP client reboot. A DHCP client should, whenever possible, be assigned the same
> configuration parameters (e.g., network address) in response to each request,

> Retain DHCP client configuration across server reboots, and, whenever possible, a DHCP client should be assigned the same
> configuration parameters despite restarts of the DHCP mechanism,

Section 2.2:
> The allocation mechanism (the collection of DHCP servers) guarantees not to reallocate that address within the requested time and
> attempts to return the same network address each time the client requests an address.

Section 4.4.2, a client that starts again: "The client MUST insert its known network address as a 'requested IP address' option in the
DHCPREQUEST message."

Section 3.6: "A client with multiple network interfaces must use DHCP through each interface independently to obtain configuration
information parameters for those separate interfaces."

Section 2: a server tells clients apart by a 'client identifier', which "may contain a hardware address".

## Microsoft's DHCP team

> The default behavior of Windows clients is that they never release the IP address. You can configure the Windows client to "Release
> on shutdown" via an option configuration on the DHCP server.

The post is old, and its date wasn't recorded. Whether it holds on Windows 11 is `[NEEDS VERIFICATION]`.

## RFC 6762, names that end in ".local"

> Any DNS query for a name ending with ".local." MUST be sent to the mDNS IPv4 link-local multicast address 224.0.0.251 (or its IPv6
> equivalent FF02::FB).

Section 6.2: a responder "MUST include all addresses that are valid on the interface on which it is sending the message, and MUST NOT
include addresses that are not valid on that interface (such as addresses that may be configured on the host's other interfaces)."

Section 21: "The algorithm for detecting and resolving name conflicts is, by its very nature, an algorithm that assumes cooperating
participants." Where "clients cannot be sure that there are no antagonistic hosts on the same physical link", signatures are needed to
tell trusted answers from others.
