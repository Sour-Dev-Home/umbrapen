# The website, umbrapen.com

For the maintainer: how to change the site, build it and upload it by hand. Nobody but you signs in to Cloudflare.
Letters in brackets name the source: **[H]** [Cloudflare on `_headers` and serving](raw-sources/cloudflare-pages-headers.md),
**[U]** [Cloudflare on uploads, the domain and visitors](raw-sources/cloudflare-pages-upload-and-visitors.md), **[D]**
[Cloudflare on https, `www`, sign-in and logs](raw-sources/cloudflare-domain-account-and-logs.md).
`[NEEDS VERIFICATION]` means that Cloudflare's pages don't say it: go by what you see, and note it here.

## Change it

| What | Where |
|---|---|
| The start page | `site/index.html` |
| Privacy | [`PRIVACY.md`](../PRIVACY.md), the only place. `/privacy` is made from it |
| Support, and the email address | [`SUPPORT.md`](../SUPPORT.md), the only place. `/support` is made from it |
| "Not out yet" or the links to the stores | `site/settings.toml` |
| The look | `site/style.css` |
| Titles and descriptions of the pages | `PAGES` in `site/build.py` |

In the two `.md` files use only what is there already: `#` and `##` headings, paragraphs, `- ` lists, simple tables, `**bold**`,
`` `code` `` and `[links](SUPPORT.md)`. The build stops at anything else, and at `[NEEDS VERIFICATION]`.

**At the release:** in `site/settings.toml` write both links and `released = true`. The build stops if a link is missing, or if a
page still says that Umbrapen isn't out. Two sentences in `PRIVACY.md` say so today: "It is not released yet" and "Only
development builds have this so far". The start page then also says that the iPad can show your PC's screen: check that the
release really does. With a TestFlight link it adds that Apple sends us crash logs and usage data.

A new file in `site/static/` must also go on the list `STATIC` in `site/build.py`; the build stops at any other.

## Build it

1. In the repository's folder, run `python site/build.py --preview` (Python 3.12 or later).
2. Open the address that it prints, and look at the start page, Privacy and Support.
3. Press Ctrl+C. The finished site is in `site/upload/`. After an error there is no such folder.

Never change anything in `site/upload/`: the next build deletes it.

## Protect the account

Whoever gets into the Cloudflare account can change the site and send umbrapen.com elsewhere. So first turn on two-step sign-in:

1. Verify the account's email address first, or you could lock yourself out [D].
2. In the dashboard: **My Profile**, **Authentication**, then **Add** next to **Security Key** or **Mobile App** [D]. Cloudflare
   recommends two different methods [D].
3. Keep the backup codes somewhere other than the PC. Each works once [D].

## Upload it the first time

1. Build it (above).
2. In the Cloudflare dashboard, open **Workers & Pages** [U].
3. Choose **Create application**, **Get started**, **Drag and drop your files** [U].
4. Enter a project name, for example `umbrapen`. The address `<name>.pages.dev` can't be changed later [U].
5. Drag the folder `site/upload` into the field [U]. Whether Cloudflare lists `_headers` there is `[NEEDS VERIFICATION]`; the check
   below shows whether it works.
6. Choose **Deploy site** [U].
7. Do "Switch these off" and "Look at the result" below, with the `pages.dev` address, before you connect the domain.

A project that began with an upload can't be connected to GitHub later; that would need a new project [U].

## Connect umbrapen.com

The domain must be in the same Cloudflare account, and the first upload must be online [U].

1. **Workers & Pages**, then your project, then **Custom domains** [U].
2. **Set up a custom domain**, enter `umbrapen.com`, then **Continue** [U]. Cloudflare makes the DNS record itself. Don't add one by
   hand first: that gives error 522 [U].
3. Wait until `https://umbrapen.com` opens without a warning. How long that takes, and that the certificate comes by itself, is
   `[NEEDS VERIFICATION]`.
4. **Always Use HTTPS:** domain, **SSL/TLS**, **Edge Certificates**, switch it on [D]. The option isn't there while the encryption
   mode is Off [D]. The site also sends `Strict-Transport-Security`: a browser that was there once then uses only https for a
   year. So the certificate must keep working.

`www.umbrapen.com` doesn't work by itself. Cloudflare's way to send it on, after the steps above [D]:

1. **Bulk Redirects:** make a list with the source `www.umbrapen.com`, the target `https://umbrapen.com` and status 301. Tick
   "Preserve query string", "Subpath matching", "Preserve path suffix" and "Include subdomains".
2. Make a Bulk Redirect Rule that uses this list.
3. In the domain's **DNS**, add a record: type `A`, name `www`, address `192.0.2.1`, **Proxied**.
4. Open `https://www.umbrapen.com/privacy`: it must end at `https://umbrapen.com/privacy`.

## Switch these off

[Privacy](../PRIVACY.md) promises no cookies, no counting code and no scripts from others. These would break it. The site's own
headers already stop the scripts, but switch them off as well:

1. **Web Analytics.** It can be on by itself for a domain at Cloudflare. In Web Analytics, open **Manage site** and choose
   **Disable** [U]. In the Pages project, don't enable it under **Metrics** [U].
2. **Email Address Obfuscation.** It is on by itself. Domain, **Security Settings**, filter **Client-side abuse**, switch it off [U].
3. **Bot Fight Mode.** It adds a script and sets a cookie. Domain, **Security Settings**, filter **Bot traffic**, switch it off [U].
   Whether it is on at first is `[NEEDS VERIFICATION]`.

4. **Network Error Logging.** With it, browsers report failed connections to Cloudflare. Cloudflare says that there is a switch in the
   dashboard, but not where, nor whether it is on at first [D] `[NEEDS VERIFICATION]`.

Cloudflare still shows you totals for the domain, such as requests and visitors, without any code in the page [U]. Under Security
Events it also shows samples of requests that it acted on or flagged, with the IP address [D]. Privacy says both.

## Upload a change

1. Build it, and look at it.
2. **Workers & Pages**, your project, **Create a new deployment** [U].
3. Choose **production** [U]. "Preview" gives a separate address and leaves umbrapen.com as it is.
4. Drag the whole folder `site/upload` again, not single files [U].
5. **Save and Deploy** [U].

## Look at the result

In Chrome or Edge, in a private window, press F12 first. Then open the site.

1. **Console:** no red line. "Content Security Policy" there means that something was added to the page, or that the page and
   `_headers` come from different builds.
2. **Network:** every file comes from the site's own address. Click the first line: under the response headers stand
   `content-security-policy` with `sha256-`, and `cache-control` with `no-transform`. If not, `_headers` wasn't uploaded.
   Look also for `nel` and `report-to`: they mean that Network Error Logging is on (above). Whether they appear on a Pages site is
   `[NEEDS VERIFICATION]`.
3. **Application, Cookies:** empty.
4. Draw in the picture of the iPad.
5. Open `/privacy`, `/support` and an address that doesn't exist, such as `/nothing`: it says "Nothing is drawn here".
6. On the iPad, scan the code on the start page with the camera. Step 1 there is "On your iPad".

`no-transform` also stops Cloudflare from compressing the pages [U]. The start page with everything it loads stays under 300 KB
without that; the build checks it.

## Where the pictures come from

They are finished files in `site/static/`, because the build uses nothing but Python.

- `light-touch.webp`, `steady-hand.webp`, `bigger-buttons.webp`: cut from pictures that the iPad app's own tests make, with made-up lines.
- `icon.svg`, `favicon.ico`, `apple-touch-icon.png`, `social.png`: drawn from the approved icon's shapes.
- `code.svg`: the QR code of `https://umbrapen.com`. Another address needs another picture.
- `gabarito-bold.woff2`: the font from `agent/src/App/Fonts/`, only packed for the web, with its licence beside it
  ([credits](../CREDITS.md)).
