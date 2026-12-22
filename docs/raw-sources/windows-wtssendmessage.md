- URL: https://learn.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtssendmessagew
- Read: 2026-12-22
- Licence: quoted for review (Microsoft Learn)
- Commit: n/a

WTSSendMessageW: "Displays a message box on the client desktop of a specified Remote Desktop Services session."

`BOOL WTSSendMessageW(HANDLE hServer, DWORD SessionId, LPWSTR pTitle, DWORD TitleLength, LPWSTR pMessage,
DWORD MessageLength, DWORD Style, DWORD Timeout, DWORD *pResponse, BOOL bWait)`

- hServer: WTS_CURRENT_SERVER_HANDLE means the server the application is running on.
- SessionId: "To indicate the current session, specify WTS_CURRENT_SESSION." "To send a message to another user's
  session, you need to have the Message permission."
- TitleLength, MessageLength: "The length, in bytes".
- bWait: "If TRUE, WTSSendMessage does not return until the user responds or the time-out interval elapses." With FALSE
  the response is IDASYNC: "the function returned without waiting for a response. [...] Use this method for simple
  information messages".

Values, from `um/WtsApi32.h` of the Windows SDK 10.0.26100.0, lines 36 and 42, read the same day:
`#define WTS_CURRENT_SERVER_HANDLE  ((HANDLE)NULL)` and `#define WTS_CURRENT_SESSION ((DWORD)-1)`.
Style, from https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-messageboxw, read the same day:
MB_OK is 0x00000000L and MB_ICONWARNING 0x00000030L.

Not said on the page: whether the box stays when the program that asked for it has ended, or during a sign-out.
