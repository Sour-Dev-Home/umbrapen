- URL: https://developer.apple.com/tutorials/data/documentation/technotes/tn3179-understanding-local-network-privacy.json ;
  https://developer.apple.com/tutorials/data/documentation/technotes/tn3151-choosing-the-right-networking-api.json ;
  https://developer.apple.com/tutorials/data/documentation/network/nwprotocolwebsocket/options/setadditionalheaders(_:).json ;
  https://developer.apple.com/tutorials/data/documentation/bundleresources/information-property-list/nsapptransportsecurity.json ;
  https://developer.apple.com/tutorials/data/documentation/bundleresources/information-property-list/nsapptransportsecurity/nsallowslocalnetworking.json
- Read: 2026-12-23
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

## Excerpts (verbatim)

TN3179, local network privacy:
> The first time a program accesses the local network, the system displays an alert asking the user to approve that
> access. The system records their decision, so future accesses don’t prompt.

> If the system presents a local network alert in response to one of your local network operations, it may deny the
> operation immediately, before the user has responded to the alert. To handle this smoothly, use an API that supports
> waiting for connectivity

> If your program doesn’t have local network access, the connection enters the <waiting(_:)> state and the current path
> lists an unsatisfied reason of <localNetworkDenied>.

> The simulator doesn’t support local network privacy. Test your local network privacy behavior on a real device.

Its list of operations that need this access includes "Making an outgoing TCP connection" and "Sending a UDP unicast".

TN3151, choosing a networking API:
> Unless you have a specific reason to use URLSession, use Network framework for new WebSocket code.

`NWProtocolWebSocket.Options.setAdditionalHeaders(_:)`:
> Sets additional HTTP header fields to be sent by the client during the WebSocket handshake.

App Transport Security (ATS):
> ATS requires that all HTTP connections made with the <url-loading-system>—typically using the <URLSession> class—use
> HTTPS.

`NSAllowsLocalNetworking`:
> In iOS 17, iPadOS 17, and macOS 14, ATS no longer allows connections to IP addresses by default.

## Not found on these pages
- A sentence that ATS leaves Network framework alone. The text above names only the URL loading system.
