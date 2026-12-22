- URL: https://raw.githubusercontent.com/MicrosoftDocs/sdk-api/656e9656bfaef34dd29cd7ee9e1146aec17e924c/sdk-api-src/content/winuser/nf-winuser-getasynckeystate.md ;
  https://raw.githubusercontent.com/MicrosoftDocs/sdk-api/656e9656bfaef34dd29cd7ee9e1146aec17e924c/sdk-api-src/content/winuser/ns-winuser-input.md ;
  https://raw.githubusercontent.com/MicrosoftDocs/win32/bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583/desktop-src/inputdev/virtual-key-codes.md
- Read: 2026-12-22
- Licence: CC-BY-4.0, as `ms-sendinput-and-desktops.md` records for both repositories. Excerpts, with markup removed

**GetAsyncKeyState, return value.** "The most significant bit of the return value is set if the specified key is
currently down." The least significant bit "is unreliable". "All other bits of the result are reserved and should be
ignored."
"The return value is zero if the call fails. Reasons for failure include: The current desktop is not the active desktop.
UI Privilege Isolation (UIPI) prevents the calling thread from accessing the foreground thread. The foreground thread
belongs to another process and the calling thread does not have DESKTOP_HOOKCONTROL or DESKTOP_JOURNALRECORD access to
its desktop."

**GetAsyncKeyState, remarks.** "You can use the virtual-key code constants VK_SHIFT, VK_CONTROL, and VK_MENU as values
for the vKey parameter. This gives the state of the SHIFT, CTRL, or ALT keys without distinguishing between left and
right."

**INPUT.** `type`: `INPUT_KEYBOARD` is 1, "The event is a keyboard event. Use the ki structure of the union."
Its layout, and KEYBDINPUT's, are taken from `winuser.h`, Windows SDK 10.0.26100.0: the union's largest member is
MOUSEINPUT.

**Virtual-key codes.** `VK_SHIFT` 0x10, `VK_CONTROL` 0x11, `VK_MENU` 0x12 (Alt), Z 0x5A, `VK_LWIN` 0x5B, `VK_RWIN`
0x5C.

**Not stated on these pages:** that the events SendInput counts as inserted, when it inserts only some, are the first
ones of the array.
