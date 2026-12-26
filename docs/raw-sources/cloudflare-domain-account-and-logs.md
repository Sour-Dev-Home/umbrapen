- URL: https://developers.cloudflare.com/ssl/edge-certificates/additional-options/always-use-https/ ;
  https://developers.cloudflare.com/pages/how-to/www-redirect/ ;
  https://developers.cloudflare.com/fundamentals/user-profiles/2fa/ ;
  https://developers.cloudflare.com/waf/analytics/security-events/ ;
  https://developers.cloudflare.com/network-error-logging/
- Read: 2026-12-26
- Licence: quoted for review (the pages showed none)
- Commit: not recorded; read as web pages, through a tool that returned excerpts. Text without quotation marks is a summary

## Always Use HTTPS

- "Always Use HTTPS redirects all your visitor requests from `http` to `https`", for all subdomains and hosts.
- SSL/TLS Overview: the encryption mode must not be Off, or the option doesn't appear. Then Edge Certificates, Always Use HTTPS.
- The page doesn't say whether it is on at first.

## Sending `www` to the domain without it

- "This setup assumes that you already have a custom domain attached to your Pages project."
- "In the Cloudflare dashboard, go to the Bulk Redirects page." "Create a Bulk Redirect List modeled after the following":
  source `www.example.com`, target `https://example.com`, status `301`, with Preserve query string, Subpath matching, Preserve path
  suffix and Include subdomains.
- "Create a Bulk Redirect Rule using the list you just created."
- "Create a DNS record for the www subdomain using the following values:" type `A`, name `www`, IPv4 address `192.0.2.1`, Proxied.
- "It may take a moment for this DNS change to propagate".

## Two-factor authentication

- My Profile, Authentication; Add next to Mobile App or Security Key, or Enable next to Email Authentication. Only after the
  email address is verified, or one could be locked out.
- "A security key provides phishing-resistant multifactor authentication to your Cloudflare account."
- Cloudflare recommends at least two different methods. "Each backup code is one-time use only".

## Security Events

- "Security Events allows you to review mitigated requests and helps you tailor your security configurations." It is for
  requests "that Cloudflare security products acted on or flagged".
- "The Security Events dashboard shows these individual events, not the HTTP requests themselves." The sampled logs can show a
  column with the IP address, and the top sources list IP addresses. The free plan has the sampled logs only.
- History: up to the last 31 days on all plans; one query covers 30 days on the free plan.

## Network Error Logging (NEL)

- "a browser-based reporting system that allows users to report their own failures to an external endpoint."
- "The Report-To header is present in all requests to Cloudflare zones that have NEL enabled."
- "Use the dashboard toggle or API (`PATCH /zones/{zone_id}/settings/nel`) to disable NEL for your zone." The page gives no steps in
  the dashboard and doesn't say whether it is on at first.
- Cloudflare derives network, country and metro area from the IP address of a report; it "does not store any PII or
  user-specific data".
