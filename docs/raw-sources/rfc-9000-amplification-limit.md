- URL: https://www.rfc-editor.org/rfc/rfc9000.txt
- Read: 2026-12-26
- Licence: quoted for review (IETF Trust; code parts under the Simplified BSD License)
- Commit: n/a

RFC 9000, "QUIC: A UDP-Based Multiplexed and Secure Transport".

- §8: "after receiving packets from an address that is not yet validated, an endpoint MUST limit the amount of data it sends to
  the unvalidated address to three times the amount of data received from that address. This limit on the size of responses is
  known as the anti-amplification limit."
- §8.1: "This limits the magnitude of any amplification attack that can be mounted using spoofed source addresses."
