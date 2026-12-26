- URL: https://www.rfc-editor.org/rfc/rfc6455.txt ; https://fetch.spec.whatwg.org/
- Read: 2026-12-25
- Licence: RFC 6455: IETF Trust's legal provisions; Fetch: CC BY 4.0 (WHATWG). Quoted for review
- Commit: n/a

The quotes were taken out of the pages by a fetching tool, not copied by hand.

## RFC 6455, the WebSocket protocol

Section 4.1, item 8:
> The request MUST include a header field with the name |Origin| [RFC6454] if the request is coming from a browser client.

Section 1.6, on a dedicated client that isn't a browser:
> the origin model is not useful, as the client can provide any arbitrary origin string.

Section 10.2:
> Servers that are not intended to process input from any web page but only for certain sites SHOULD verify the |Origin| field
> is an origin they expect.

> If the origin indicated is unacceptable to the server, then it SHOULD respond to the WebSocket handshake with a reply
> containing HTTP 403 Forbidden status code.

> The intent is not to prevent non-browsers from establishing connections but rather to ensure that trusted browsers under the
> control of potentially malicious JavaScript cannot fake a WebSocket handshake.

## Fetch standard, "forbidden request-header"

`Origin` and `Host` are both in the list of names that a page's script can't set:
> These are forbidden so the user agent remains in full control over them.
