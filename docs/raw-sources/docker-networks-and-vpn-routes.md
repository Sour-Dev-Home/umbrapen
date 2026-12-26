- URL: https://docs.docker.com/reference/cli/docker/network/create/ ;
  https://github.com/OpenVPN/openvpn/blob/v2.6.14/doc/man-sections/vpn-network-options.rst
- Read: 2026-12-25
- Licence: quoted for review (short excerpts of Docker's and OpenVPN's documentation)
- Commit: OpenVPN read at the tag v2.6.14

**Docker, `--internal`:** "Containers on an internal network may communicate between each other, but not with any other network,"
"as no default route is configured and firewall rules are set up to drop all traffic to or from other networks."

**How a VPN takes all traffic.** OpenVPN, `redirect-gateway`: "Automatically execute routing commands to cause all outgoing IP
traffic to be redirected over the VPN." Its flag `def1`: "override the default gateway by using 0.0.0.0/1 and 128.0.0.0/1 rather
than 0.0.0.0/0."
