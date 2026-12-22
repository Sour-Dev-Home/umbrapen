- URL: https://learn.microsoft.com/en-us/windows/win32/sysinfo/acquiring-high-resolution-time-stamps ;
  https://learn.microsoft.com/en-us/windows/win32/api/synchapi/nf-synchapi-createwaitabletimerexw ;
  https://learn.microsoft.com/en-us/windows/win32/api/timeapi/nf-timeapi-timebeginperiod ;
  https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata
- Read: 2026-12-21
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read on the `docs` branch of `MicrosoftDocs/win32` and `MicrosoftDocs/sdk-api`

**Clock.** "QueryPerformanceCounter reads the performance counter and returns the total number of ticks that have
occurred since the Windows operating system was started, including the time when the machine was in a sleep state such
as standby, hibernate, or connected standby."
Read again 2026-12-22, the same first page: "For managed code, the System.Diagnostics.Stopwatch class uses QPC as its
precise time basis."

**Timer.** `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` (0x00000002): "Creates a high resolution timer. Use this value for
time-critical situations when short expiration delays on the order of a few milliseconds are unacceptable. This value
is supported in Windows 10, version 1803, and later."

**The older way to get a finer timer** (`timeBeginPeriod`): "Starting with Windows 11, if a window-owning process
becomes fully occluded, minimized, or otherwise invisible or inaudible to the end user, Windows does not guarantee a
higher resolution than the default system resolution." The page doesn't say whether this affects high resolution
waitable timers.

**Key protection** (`CryptProtectData`, DPAPI):
- "Typically, only a user with logon credentials that match those of the user who encrypted the data can decrypt the
  data. In addition, decryption usually can only be done on the computer where the data was encrypted. However, a user
  with a roaming profile can decrypt the data from another computer on the network."
- "If the CRYPTPROTECT_LOCAL_MACHINE flag is set when the data is encrypted, any user on the computer where the
  encryption was done can decrypt the data."
- "The function also adds a Message Authentication Code (MAC) (keyed integrity check) to the encrypted data to guard
  against data tampering."
