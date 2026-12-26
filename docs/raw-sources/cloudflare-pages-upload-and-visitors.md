- URL: https://developers.cloudflare.com/pages/get-started/direct-upload/ ;
  https://developers.cloudflare.com/pages/configuration/custom-domains/ ;
  https://developers.cloudflare.com/pages/platform/known-issues/ ;
  https://developers.cloudflare.com/web-analytics/get-started/ ;
  https://developers.cloudflare.com/waf/tools/scrape-shield/email-address-obfuscation/ ;
  https://developers.cloudflare.com/bots/get-started/bot-fight-mode/ ;
  https://developers.cloudflare.com/fundamentals/reference/policies-compliances/cloudflare-cookies/ ;
  https://developers.cloudflare.com/analytics/account-and-zone-analytics/zone-analytics/ ;
  https://developers.cloudflare.com/speed/optimization/content/compression/ ;
  https://www.cloudflare.com/privacypolicy/
- Read: 2026-12-26
- Licence: quoted for review (the pages showed none)
- Commit: not recorded; read as web pages, through a tool that returned excerpts. A quote that ends in "..." was cut by it

## Uploading by hand

- "In the Cloudflare dashboard, go to the Workers & Pages page." "Select Create application > Get started > Drag and drop your
  files." "Enter your project name in the provided field and drag and drop your assets." "Select Deploy site."
- "Your project will be served from `<PROJECT_NAME>.pages.dev`." That address "currently cannot be changed" (known issues).
- Later: "After you have your project created, select Create a new deployment to begin a new version of your site." "Next, choose
  whether your new deployment will be made to your production or preview environment." "Next drag and drop your build output
  directory into the uploading frame." "Once your files have been successfully uploaded, select Save and Deploy and continue to
  your newly deployed project."
- Limits by drag and drop: 1,000 files, 25 MiB each. An asset that is too large: "In this case, you may choose to delete that
  asset but you cannot replace it. In order to do so, you must reupload the entire project."
- A project made this way "cannot switch to Git integration later".

## The domain

- "Select your Pages project > Custom domains." "Select Set up a custom domain." "Provide the domain that you would like to serve
  your Cloudflare Pages site on and select Continue."
- The domain without `www` must be a zone in the same account; then "Cloudflare will proceed by creating a CNAME record for you".
- It "cannot serve site content until a production deployment exists".
- "Manually adding a custom CNAME record pointing to your Cloudflare Pages site - without first associating the domain" gives a
  522 error.
- The page says nothing about how the certificate is made (only that CAA records can stop it), nor about `www`.

## What Cloudflare can add to a page

- **Web Analytics:** "Your website is now using Web Analytics through the automatic setup, which is enabled by default." In the
  site's Manage site: "Disable - The JS Snippet will not be injected and has been disabled." For a Pages project it is switched on
  in the project's Metrics tab. With `Cache-Control: public, no-transform` the snippet isn't added.
- **Email Address Obfuscation:** "Cloudflare enables email address obfuscation automatically when you sign up." It "injects a small
  decode script (`email-decode.min.js`) into the page". Not between `<!--email_off-->` and `<!--/email_off-->`, and not with
  `Cache-Control: no-transform`. The switch is under Security Settings, filter "Client-side abuse".
- **Bot Fight Mode:** Security Settings, "Filter by Bot traffic", "Turn Bot Fight Mode off". "For Bot Fight Mode customers,
  JavaScript Detections is automatically enabled and cannot be disabled." The page doesn't say whether it is on at first. The
  cookie `__cf_bm` is set on sites with it (the page on cookies).
- **Compression:** "If you do not want a particular response from your origin to be encoded with Brotli/Gzip when delivered to
  website visitors, you can disable this by including a `cache-control: no-transform` HTTP header in the response..."

## What Cloudflare knows about visitors

- Zone analytics, free plan: the Web Traffic panel "Displays metrics for *Requests*, *Bandwidth*, and *Unique Visitors*." "Analytics
  are based on Cloudflare's edge logs, with no need for third party scripts or trackers."
- Privacy policy: "Cloudflare processes End Users' interactions with Customer's Internet Properties and the Services…"; this "may
  include but is not limited to IP addresses, traffic routing data, system configuration information…". No time for how long was
  found for these visitors.
