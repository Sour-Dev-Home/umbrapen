- URL: https://raw.githubusercontent.com/MicrosoftDocs/sdk-api/docs/sdk-api-src/content/winuser/nf-winuser-sendinput.md ;
  https://raw.githubusercontent.com/MicrosoftDocs/sdk-api/docs/sdk-api-src/content/winuser/ns-winuser-keybdinput.md ;
  https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/winstation/desktops.md ;
  https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/TermServ/wm-wtssession-change.md
- Read: 2026-12-22
- Licence: CC-BY-4.0, as GitHub's API reports it for both repositories. Excerpts, with markup removed
- Commit: MicrosoftDocs/sdk-api 656e9656bfaef34dd29cd7ee9e1146aec17e924c (its files have the same git blob ids as the
  copies read: 82bc7e4e and 696005af); MicrosoftDocs/win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583 (6dc61647, ed36f8c3)

**SendInput, return value.** "The function returns the number of events that it successfully inserted into the keyboard
or mouse input stream. If the function returns zero, the input was already blocked by another thread. To get extended
error information, call GetLastError."
"This function fails when it is blocked by UIPI. Note that neither GetLastError nor the return value will indicate the
failure was caused by UIPI blocking."

**SendInput, remarks.**
- "This function is subject to UIPI. Applications are permitted to inject input only into applications that are at an
  equal or lesser integrity level."
- "The SendInput function inserts the events in the INPUT structures serially into the keyboard or mouse input stream.
  These events are not interspersed with other keyboard or mouse input events inserted either by the user (with the
  keyboard or mouse) or by calls to keybd_event, mouse_event, or other calls to SendInput."
- "This function does not reset the keyboard's current state. Any keys that are already pressed when the function is
  called might interfere with the events that this function generates. To avoid this problem, check the keyboard's state
  with the GetAsyncKeyState function and correct as necessary."
- "An accessibility application can use SendInput to inject keystrokes corresponding to application launch shortcut keys
  that are handled by the shell. This functionality is not guaranteed to work for other types of applications."
- The page's example sends Win+D: "Sends Win + D to toggle to the desktop".

**KEYBDINPUT.**
- `wVk`: "A virtual-key code. The code must be a value in the range 1 to 254. If the dwFlags member specifies
  KEYEVENTF_UNICODE, wVk must be 0."
- `wScan`: "If dwFlags specifies KEYEVENTF_UNICODE, wScan specifies a Unicode character which is to be sent to the
  foreground application." Its type is WORD.
- KEYEVENTF_KEYUP: "If specified, the key is being released. If not specified, the key is being pressed."
- KEYEVENTF_SCANCODE: "If specified, wScan identifies the key and wVk is ignored."
- "The virtual key value of a key can change depending on the current keyboard layout or what other keys were pressed,
  but the scan code will always be the same."
- With KEYEVENTF_UNICODE, "SendInput sends a WM_KEYDOWN or WM_KEYUP message to the foreground thread's message queue with
  wParam equal to VK_PACKET"; TranslateMessage then "posts a WM_CHAR message with the Unicode character originally
  specified by wScan".

**Desktops.**
- "only one of these desktops at a time is active. This active desktop, also known as the input desktop, is the one that
  is currently visible to the user and that receives user input. Applications can use the OpenInputDesktop function to
  get a handle to the input desktop."
- "During the user's session, the system switches to the Winlogon desktop when the user presses the CTRL+ALT+DEL key
  sequence, or when the User Account Control (UAC) dialog box is open."
- "Applications generally do not carry any of these accounts' SIDs in their tokens and therefore cannot access the
  Winlogon desktop or switch to a different desktop while the Winlogon desktop is active."

**WM_WTSSESSION_CHANGE.** WTS_SESSION_LOCK (0x7): "The session identified by lParam has been locked." WTS_SESSION_UNLOCK
(0x8): "The session identified by lParam has been unlocked." See also: WTSRegisterSessionNotification.

**Not stated on these pages:** what number SendInput returns when UIPI blocks it; whether a key's release is lost when a
program of higher integrity is in front; what SendInput does while another desktop is active; whether the lock screen is
on the Winlogon desktop; whether the lock message comes before or after the switch; what happens to pressed keys when
the sending process dies; how a character that needs two UTF-16 units is sent.
