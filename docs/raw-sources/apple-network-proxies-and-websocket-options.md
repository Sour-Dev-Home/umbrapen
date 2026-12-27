- URL: https://developer.apple.com/tutorials/data/documentation/network/nwparameters/prefernoproxies.json ;
  https://developer.apple.com/tutorials/data/documentation/network/nwprotocolwebsocket/options.json
- Read: 2026-12-27
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

Read through a tool that quotes from the page; not compared letter by letter.

## Excerpts

`NWParameters.preferNoProxies`, from iPadOS 12.0:
> A Boolean that indicates that connections should ignore proxies when they are enabled on the system.

The page has no discussion.

`NWProtocolWebSocket.Options`:
> A container of options for configuring how WebSocket is used on a connection.

Its members, besides `init(_:)`, `Version` and `Response`:

- `autoReplyPing`: "A Boolean indicating whether the connection automatically replies to Ping messages instead of delivering them to you."
- `maximumMessageSize`: "The maximum allowed message size, in bytes, to be received by the WebSocket connection."
- `setAdditionalHeaders(_:)`: "Sets additional HTTP header fields to be sent by the client during the WebSocket handshake."
- `setSubprotocols(_:)`: "Adds to the list of supported application protocols that will be presented to a WebSocket server during connection
  establishment."
- `skipHandshake`: "A Boolean indicating whether the WebSocket protocol skips its handshake and begins framing data once the underlying
  connection is established."
- `setClientRequestHandler(_:handler:)`: "Sets a handler to react to as a server to inbound WebSocket client handshakes."

## Not found on these pages

- What a client does with an HTTP redirect in answer to its handshake: neither "redirect" nor "proxy" is on the page of the options.
- Whether `preferNoProxies` holds for every kind of proxy, or only as a preference.
