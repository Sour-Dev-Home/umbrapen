- URL: https://learn.microsoft.com/en-us/windows/wsl/connect-usb
- Read: 2026-12-21
- Licence: Microsoft Learn content, CC BY 4.0 per Microsoft Docs repos [NEEDS VERIFICATION]; quoted for review
- Commit: n/a (page updated_at 2026-06-02)

> This guide will walk through the steps necessary to connect a USB device to a Linux distribution running on WSL 2
> using the USB/IP open-source project, usbipd-win (https://github.com/dorssel/usbipd-win).

> Support for connecting USB devices is not natively available in WSL, so you will need to install the open-source
> usbipd-win project.

> winget install --interactive --exact dorssel.usbipd-win ... If you leave out --interactive, winget may immediately
> restart your computer if that is required to install the drivers.

> A firewall rule called `usbipd` to allow all local subnets to connect to the service. You can modify this firewall
> rule to fine tune access control.

> Before attaching the USB device, the command `usbipd bind` must be used to share the device, allowing it to be
> attached to WSL. This requires administrator privileges.

> Note that as long as the USB device is attached to WSL, it cannot be used by Windows. Once attached to WSL, the USB
> device can be used by any distribution running as WSL 2.

> Depending on your application, you may need to configure udev rules to allow non-root users to access the device.

> Once you are done using the device in WSL, you can either physically disconnect the USB device or run this command
> from PowerShell: usbipd detach --busid <busid>
