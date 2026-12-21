- URL: https://github.com/dorssel/usbipd-win/blob/aa3db8b82c4cb5071fd31bc54211606c70886912/README.md
- Read: 2026-12-21
- Licence: GPL-3.0-only (repository licence); quoted for review
- Commit: aa3db8b82c4cb5071fd31bc54211606c70886912 (tag v5.3.0)

README.md lines 33-40:

> This will install:
>
> - A service called `usbipd` (display name: USBIP Device Host).
> - A command line tool `usbipd`.
> - A firewall rule called `usbipd` to allow all local subnets to connect to the service.
>   You can modify this firewall rule to fine tune access control.

README.md lines 52-62:

> By default devices are not shared with USBIP clients.
> To lookup and share devices, run the following commands with administrator privileges:
> `usbipd list` / `usbipd bind --busid=<BUSID>`
> Sharing a device is persistent; it survives reboots.

README.md lines 70-71:

> Attaching devices to a client is non-persistent. You will have to re-attach after a reboot,
> or when the device resets or is physically unplugged/replugged.

README.md lines 76-79 (non-WSL clients):

> usbip list --remote=<HOST>
> sudo usbip attach --remote=<HOST> --busid=<BUSID>

README.md lines 87-90:

> You can attach the device from within Windows with the following command, which does not require administrator privileges:
> usbipd attach --wsl --busid=<BUSID>

README.md lines 103-110:

> ## How to remove
> Uninstall via Add/Remove Programs or via Settings/Apps.
> winget uninstall usbipd

Repository metadata (command `gh api repos/dorssel/usbipd-win`, 2026-12-21): owner `dorssel`, owner type `User`,
licence `GPL-3.0`, archived false, pushed_at 2026-12-19. Latest release v5.3.0 (2025-10-11).
