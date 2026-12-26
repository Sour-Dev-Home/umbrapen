# The website, umbrapen.com

For the maintainer: how to change the site, build it and upload it by hand. Nobody but you signs in to Cloudflare.
The site is a Cloudflare **Worker** that only holds files (not a "Pages" project): that is what the upload made on 2026-12-26.

Letters in brackets name the source: **[W]** [Cloudflare on Workers that hold files](raw-sources/cloudflare-workers-static-assets.md),
**[N]** [Cloudflare on Network Error Logging and `www`](raw-sources/cloudflare-nel-and-www-rule.md), **[U]**
[Cloudflare on uploads and visitors](raw-sources/cloudflare-pages-upload-and-visitors.md), **[D]**
[Cloudflare on https, sign-in and logs](raw-sources/cloudflare-domain-account-and-logs.md).
"Seen" means that it was seen in the dashboard or the browser on that day. `[NEEDS VERIFICATION]` means that nobody has seen it
and no Cloudflare page that was read says it: go by what you see, and note it here.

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
4. Enter a name, for example `umbrapen`.
5. Drag the folder `site/upload` into the field [U].
6. Choose **Deploy site** [U]. This makes a Worker with these files (seen on 2026-12-26). Its address ends in `.workers.dev`
   and has your account's own name in it [W].
7. Do "Switch these off" and "Look at the result" below, with the `workers.dev` address. Then connect the domain, and then
   switch that address off.

The rules in `_headers` work on such a Worker: they are sent with the pages (seen on 2026-12-26).

## Connect umbrapen.com

The domain must be in the same Cloudflare account, and the first upload must be online [U].

1. **Workers & Pages**, then your Worker, then **Settings**, **Domains & Routes** [W].
2. **Add**, **Custom Domain**, enter `umbrapen.com` and confirm [W]. Cloudflare makes the DNS record and the certificate itself
   [W]. Don't add a record for `umbrapen.com` by hand first: with a `CNAME` record there, it refuses [W].
3. Wait until `https://umbrapen.com` opens without a warning (it did, seen on 2026-12-26). How long that takes is
   `[NEEDS VERIFICATION]`.
4. **Always Use HTTPS:** domain, **SSL/TLS**, **Edge Certificates**, switch it on [D]. The option isn't there while the encryption
   mode is Off [D]. The site also sends `Strict-Transport-Security`: a browser that was there once then uses only https for a
   year. So the certificate must keep working.

### Switch off the `workers.dev` address

The same site also answers at the `workers.dev` address. That address can contain an account name, and search engines shouldn't
list it. So, once `umbrapen.com` works:

1. **Workers & Pages**, your Worker, **Settings**, **Domains & Routes** [W].
2. On `workers.dev`, choose **Disable** and confirm [W].
3. In the same place, disable **Preview URLs** (Cloudflare's pages now call them "Version URLs") [W]. They are further
   addresses under `workers.dev`, and step 2 alone doesn't switch them off [W].

Both were switched off on 2026-12-26. Look again after a later upload.

### Send `www` to the domain

`www.umbrapen.com` doesn't work by itself. This worked (seen on 2026-12-26):

1. Make a redirect rule from the template **Redirect from WWW to root** [N]: in the domain's **Rules**, **Overview**,
   **Create rule**, **Redirect Rule** [N]. It sends `https://www.` on with status 301 and keeps the query string [N].
   **Deploy** it.
2. In the domain's **DNS**, add a record: type `A`, name `www`, address `192.0.2.1`, **Proxied** [N]. No real server has this
   address: Cloudflare answers itself [N].
3. Open `https://www.umbrapen.com/privacy`: it must end at `https://umbrapen.com/privacy`.

## Switch these off

[Privacy](../PRIVACY.md) promises no cookies, no counting code and no scripts from others. These would break it. The site's own
headers already stop the scripts, but switch them off as well:

1. **Web Analytics.** It can be on by itself for a domain at Cloudflare. In Web Analytics, open **Manage site** and choose
   **Disable** [U]. On 2026-12-26 it had no entry for `umbrapen.com` (seen), so there was nothing to disable. Don't add one.
2. **Email Address Obfuscation.** It is on by itself. Domain, **Security Settings**, filter **Client-side abuse**, switch it off [U].
3. **Bot Fight Mode.** It adds a script and sets a cookie. Domain, **Security Settings**, filter **Bot traffic**, switch it off [U].
   Whether it is on at first is `[NEEDS VERIFICATION]`.

4. **Network Error Logging.** With it, browsers report failed connections to Cloudflare, which says that it stores no personal
   data from them [N]. It was on at first (seen on 2026-12-26). Open the domain, then **Network**, and switch **Network Error
   Logging** off (seen there on 2026-12-26). The `nel` and `report-to` headers are then gone (seen).

Cloudflare still shows you totals for the domain, such as requests and visitors, without any code in the page [U]. Under Security
Events it also shows samples of requests that it acted on or flagged, with the IP address [D]. Privacy says both.

## Upload a change

How to drag a new version onto a Worker is `[NEEDS VERIFICATION]`: Cloudflare's pages describe drag and drop for a later
upload only for Pages projects. For Workers they describe a command-line tool and an API [W]. Nobody has tried it here yet.

1. Build it, and look at it.
2. **Workers & Pages**, then your Worker. Don't use **Create application**: that is for a new one.
3. Look there for a way to upload a new version. If there is one, drag the whole folder `site/upload`, not single files: a new
   version needs every file [W]. If there is none, stop, and ask before you try another way.
4. Note here what you found, with the date.
5. Do "Look at the result" again, and see that the `workers.dev` address and Preview URLs are still off.

## Look at the result

In Chrome or Edge, in a private window, press F12 first. Then open the site.

1. **Console:** no red line. "Content Security Policy" there means that something was added to the page, or that the page and
   `_headers` come from different builds.
2. **Network:** every file comes from the site's own address. Click the first line: under the response headers stand
   `content-security-policy` with `sha256-`, and `cache-control` with `no-transform`. If not, `_headers` wasn't uploaded.
   Look also for `nel` and `report-to`: they mean that Network Error Logging is on (above).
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
