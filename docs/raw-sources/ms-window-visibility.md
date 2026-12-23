- URL: https://github.com/MicrosoftDocs/sdk-api/tree/docs/sdk-api-src/content (winuser: nf-winuser-setwindowdisplayaffinity,
  nf-winuser-getwindowdisplayaffinity, nf-winuser-iswindowvisible, nf-winuser-isiconic, nf-winuser-setwindowpos,
  nf-winuser-enumdisplaysettingsw; dwmapi: ne-dwmapi-dwmwindowattribute; wingdi: ns-wingdi-devmodew), the source of the
  pages at https://learn.microsoft.com/windows/win32/api/
- Read: 2026-12-23
- Licence: CC-BY-4.0, as recorded for this repository in `ms-screen-capture-apis.md`. Excerpts, with markup removed
- Commit: 656e9656bfaef34dd29cd7ee9e1146aec17e924c (blobs, in the order above: 9ef4bc71, 6c2cf0f8, eea0df1a, 1ca6e4a9,
  78130f3f, dc6be142, c4495d99, d6ef4c16)

## Keeping a window out of captures

**SetWindowDisplayAffinity.** "Stores the display affinity setting in kernel mode on the hWnd associated with the window."
- hWnd: "A handle to the top-level window. The window must belong to the current process."
- WDA_MONITOR (0x1): "The window content is displayed only on a monitor. Everywhere else, the window appears with no
  content."
- WDA_EXCLUDEFROMCAPTURE (0x11): "The window is displayed only on a monitor. Everywhere else, the window does not appear at
  all. One use for this affinity is for windows that show video recording controls, so that the controls are not included in
  the capture."
- Return value: "If the function succeeds, it returns TRUE; otherwise, it returns FALSE when, for example, the function call
  is made on a non top-level window. To get extended error information, call GetLastError."
- "This feature enables applications to protect their own onscreen window content from being captured or copied through a
  specific set of public operating system features and APIs. However, it works only when the Desktop Window Manager(DWM) is
  composing the desktop."
- "unlike a security feature or an implementation of Digital Rights Management (DRM), there is no guarantee that using
  SetWindowDisplayAffinity and GetWindowDisplayAffinity, and other necessary functions such as DwmIsCompositionEnabled, will
  strictly protect windowed content, for example where someone takes a photograph of the screen."
- "Starting in Windows 10 Version 2004, WDA_EXCLUDEFROMCAPTURE is a supported value. Setting the display affinity to
  WDA_EXCLUDEFROMCAPTURE on previous version of Windows will behave as if WDA_MONITOR is applied."

**GetWindowDisplayAffinity.** "This function succeeds only when the window is layered and Desktop Windows Manager is
composing the desktop." (Umbrapen's window isn't layered, so the agent doesn't read the setting back. In a test on Windows 11
the call did work on such a window.)

**Not stated on these pages:** which features and APIs are in the "specific set", so whether Desktop Duplication is; whether
the setting covers the menus, tooltips and message boxes that belong to the window (each is a window of its own); whether it
stays when the window is hidden and shown again.

## Whether a window can be seen

- **IsWindowVisible:** "Because the return value specifies whether the window has the WS_VISIBLE style, it may be nonzero even
  if the window is totally obscured by other windows."
- **IsIconic:** "If the window is iconic, the return value is nonzero."
- **DWMWA_CLOAKED:** "If the window is cloaked, provides one of the following values explaining why." DWM_CLOAKED_APP (0x1):
  "The window was cloaked by its owner application." DWM_CLOAKED_SHELL (0x2): "The window was cloaked by the Shell."
  DWM_CLOAKED_INHERITED (0x4): "The cloak value was inherited from its owner window."
- **SetWindowPos,** HWND_TOPMOST: "Places the window above all non-topmost windows. The window maintains its topmost position
  even when it is deactivated." SWP_NOACTIVATE: "Does not activate the window."

**Not stated on these pages:** when the shell cloaks a window, and whether it does so for a moment while virtual desktops
change; how to find out that another topmost window covers one.

## How a monitor is turned

- **EnumDisplaySettingsW,** ENUM_CURRENT_SETTINGS: "Retrieve the current settings for the display device."
- **DEVMODEW, dmDisplayOrientation:** DMDO_DEFAULT: "The current mode's display device orientation is the natural orientation
  of the device, and should be used as the default." DMDO_90, DMDO_180, DMDO_270: "The display device orientation is 90
  degrees [180, 270] (measured counter-clockwise) from that of DMDO_DEFAULT."
