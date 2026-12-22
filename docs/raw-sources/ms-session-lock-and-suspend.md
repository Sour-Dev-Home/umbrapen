- URL: https://github.com/MicrosoftDocs/sdk-api/tree/docs/sdk-api-src/content : `wtsapi32/nf-wtsapi32-wtsregistersessionnotification.md`,
  `wtsapi32/ns-wtsapi32-wtsinfoex_level1_w.md`, `wtsapi32/ne-wtsapi32-wts_connectstate_class.md`,
  `winuser/nf-winuser-getuserobjectinformationw.md`, `winuser/nf-winuser-openinputdesktop.md`,
  `winuser/nf-winuser-registersuspendresumenotification.md` ;
  https://github.com/MicrosoftDocs/win32/tree/docs/desktop-src : `Power/pbt-apmsuspend.md`,
  `Power/pbt-apmresumeautomatic.md`, `winmsg/window-features.md`
- Read: 2026-12-22
- Licence: CC-BY-4.0, as recorded for both repositories in `ms-sendinput-and-desktops.md`. Excerpts, with markup removed
- Commit: the `docs` branches on the day of reading: MicrosoftDocs/sdk-api 656e9656bfaef34dd29cd7ee9e1146aec17e924c;
  MicrosoftDocs/win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583

**WTSRegisterSessionNotification.** "Registers the specified window to receive session change notifications."
NOTIFY_FOR_THIS_SESSION: "Only session notifications involving the session attached to by the window identified by the
hWnd parameter value are to be received."
"If this function is called before the dependent services of Remote Desktop Services have started, an
RPC_S_INVALID_BINDING error code may be returned."
"When a window no longer requires these notifications, it must call WTSUnRegisterSessionNotification before being
destroyed."

**WTSINFOEX_LEVEL1_W, SessionFlags** (from WTSQuerySessionInformation with WTSSessionInfoEx).
- WTS_SESSIONSTATE_UNKNOWN (0xFFFFFFFF): "The session state is not known."
- WTS_SESSIONSTATE_LOCK (0x0): "The session is locked."
- WTS_SESSIONSTATE_UNLOCK (0x1): "The session is unlocked."
- "Windows Server 2008 R2 and Windows 7: Due to a code defect, the usage of the WTS_SESSIONSTATE_LOCK and
  WTS_SESSIONSTATE_UNLOCK flags is reversed."

**WTS_CONNECTSTATE_CLASS.** WTSActive: "A user is logged on to the WinStation. This state occurs when a user is signed in
and actively connected to the device." WTSDisconnected: "The WinStation is active but the client is disconnected."

**GetUserObjectInformation, UOI_IO** (6): "TRUE if the hObj parameter is a handle to the desktop object that is receiving
input from the user. FALSE otherwise."

**OpenInputDesktop.** "If the calling process is running in a disconnected session, the function returns a handle to the
desktop that becomes active when the user restores the connection."

**PBT_APMSUSPEND.** "Notifies applications that the computer is about to enter a suspended state." "The system allows
approximately two seconds for an application to handle this notification."

**PBT_APMRESUMEAUTOMATIC.** "This event is delivered every time the system resumes and does not indicate whether a user is
present." "In Windows 10, version 1507 systems and later, if the system is resuming from sleep only to immediately enter
hibernation, then this event isn't delivered."

**RegisterSuspendResumeNotification.** "Registers to receive notification when the system is suspended or resumed. Similar
to PowerRegisterSuspendResumeNotification, but operates in user mode and can take a window handle."

**Message-only windows.** Such a window "is not visible, has no z-order, cannot be enumerated, and does not receive
broadcast messages."

**Not stated on these pages:** how long after a lock the message arrives or the flags change; which of the two comes
first; whether the lock screen is on another desktop; whether every PC sends PBT_APMSUSPEND before Modern Standby.
