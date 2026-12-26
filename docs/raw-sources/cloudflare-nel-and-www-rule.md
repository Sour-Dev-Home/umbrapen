- URL: https://developers.cloudflare.com/network-error-logging/ ;
  https://developers.cloudflare.com/network-error-logging/get-started/ ;
  https://developers.cloudflare.com/rules/url-forwarding/examples/redirect-www-to-root/ ;
  https://developers.cloudflare.com/rules/url-forwarding/single-redirects/create-dashboard/ ;
  https://developers.cloudflare.com/fundamentals/manage-domains/redirect-domain/
- Read: 2026-12-26
- Licence: quoted for review (the pages showed none)
- Commit: not recorded; read as web pages, through a tool that returned excerpts. Text without quotation marks is a summary

## Network Error Logging

- Browsers send reports about failed connections to Cloudflare. From the IP address of a report it takes the network (ASN),
  country and metro area.
- "The client IP address is only stored in volatile memory for the lifetime of the request"
- "Cloudflare does not log the client IP address anywhere in the Network Error Logging pipeline."
- "Cloudflare does not store any PII or user-specific data"
- It can be switched off with a dashboard toggle or the API, and "any zone administrator" can switch it on again.
- The get-started page: "In the Cloudflare dashboard, go to the Account home page." "Select Network and locate Network Error
  Logging Monitoring." On 2026-12-26 the maintainer found the switch under the domain's Network page.
- Neither page says whether it is on at first.

## Redirect from `www`

- The example "Redirect from WWW to root": wildcard pattern, request URL `https://www.*`, target URL `https://${1}`, status 301,
  "Preserve query string" on. For http as well, the page gives `http*://www.*` with the target `https://${2}`.
- Making a rule: the Rules "Overview" page, "Create rule > Redirect Rule"; "(Optional) Select one of the rule templates". Then
  "Deploy".
- The DNS record (page on redirecting a domain): "Use the IP address `192.0.2.1` for the `A` record.", proxied. No real server
  has that address; Cloudflare handles the request itself.
