- URL: https://github.com/dorssel/usbipd-win/issues/1272
- Read: 2026-12-21
- Licence: quoted for review
- Commit: n/a (issue thread, fetched with `gh api repos/dorssel/usbipd-win/issues/1272/comments`)

Issue "Data Security Measures", opened 2025-09-27, state open on 2026-12-21. Question: "How to implement data
transmission encryption? Does the official provide a solution?"

Maintainer (dorssel) reply, 2025-09-28:

> No, USBIP is inherently "unsafe". It does use regular TCP, so IPSEC could be a solution. This was the original intent
> of USBIP, see https://elixir.bootlin.com/linux/v6.16.9/source/tools/usb/usbip/src/usbip_network.h#L122. That comment
> has been there since day one, and was never implemented.
