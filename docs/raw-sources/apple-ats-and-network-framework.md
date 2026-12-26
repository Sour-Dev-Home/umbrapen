- URL: https://developer.apple.com/tutorials/data/documentation/security/preventing-insecure-network-connections.json ;
  https://developer.apple.com/tutorials/data/documentation/technotes/tn3179-understanding-local-network-privacy.json ;
  https://developer.apple.com/app-store/review/guidelines/
- Read: 2026-12-25
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

The quotes were taken out of the pages by a fetching tool, not copied by hand.

## App Transport Security (ATS), "Preventing Insecure Network Connections"

> The system enforces ATS when you use the standard URL Loading System.

> ATS doesn't apply to calls your app makes to lower-level networking interfaces like the Network framework or CFNetwork.

> In these cases, you take responsibility for ensuring the security of the connection.

## Local network privacy, TN3179 (more in `apple-local-network-and-websocket.md`)

> If your app accesses the local network, add the NSLocalNetworkUsageDescription property to its Info.plist to explain its
> behavior to the user.

Its table: "Making an outgoing TCP connection" needs local network access: "yes".

> Additionally, if your iOS app performs multicast operations, sign it with the com.apple.developer.networking.multicast
> entitlement.

> The user can change this state at any time in Settings.

> If the user subsequently changes the Local Network privilege to grant your program local network access, the system
> automatically retries the connection.

## App Review Guidelines (the whole page was read, in two parts)

1.6, Data Security:
> Apps should implement appropriate security measures to ensure proper handling of user information collected pursuant to the
> Apple Developer Program License Agreement and these Guidelines (see Guideline 5.1 for more information) and prevent its
> unauthorized use, disclosure, or access by third parties.

2.5.5:
> Apps must be fully functional on IPv6-only networks.

4.2.7(a), for remote desktop clients:
> The app must only connect to a user-owned host device that is a personal computer or dedicated game console owned by the
> user, and both the host device and client must be connected on a local and LAN-based network.

## Not found

- In the guidelines: "encryption", "TLS", "HTTPS" or "App Transport Security". The same reading found 1.6, 2.5.5 and 4.2.7, so
  the page was there. The Developer Program License Agreement wasn't read.
