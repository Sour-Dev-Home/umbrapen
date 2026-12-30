- URL: https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Private.CoreLib/src/System/Environment.Windows.cs ;
  https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-token_elevation (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/win32/api/winnt/ne-winnt-token_elevation_type (updated 2024-02-22) ;
  https://devblogs.microsoft.com/oldnewthing/20241003-00/?p=110336 ;
  https://devblogs.microsoft.com/oldnewthing/20221017-00/?p=107291 (only its readers' comments) ;
  https://learn.microsoft.com/en-us/windows/win32/taskschd/taskschedulerschema-runlevel-principaltype-element (updated 2020-12-11) ;
  https://learn.microsoft.com/en-us/windows/win32/taskschd/security-contexts-for-running-tasks (updated 2025-05-12) ;
  https://learn.microsoft.com/en-us/windows/win32/api/securitybaseapi/nf-securitybaseapi-createrestrictedtoken (updated 2025-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/api/winsafer/nf-winsafer-safercreatelevel (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-gpsb/958053ae-5397-4f96-977f-b7700ee461ec (updated 2024-04-23) ;
  https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-createprocesswithlogonw (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/powershell/module/appx/add-appxpackage?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/powershell/module/appx/get-appxpackage?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.localaccounts/new-localuser?view=powershell-5.1 (updated 2025-07-24) ;
  https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessasuserw (updated 2025-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/secauthz/mandatory-integrity-control (updated 2025-07-10) ;
  https://learn.microsoft.com/en-us/powershell/module/appx/invoke-commandindesktoppackage?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iapplicationactivationmanager-activateapplication (updated 2024-02-22) ;
  https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes (updated 2026-10-12)
- Read: 2026-12-30
- Licence: quoted for review (Microsoft Learn and Microsoft's blog); dotnet/runtime is MIT
- Commit: dotnet/runtime at the tag v10.0.0; the rest read as web pages

Only what is in quotation marks is the pages' own text. The question: how does a script that is an administrator start a program that
isn't, inside Windows Sandbox?

## What Umbrapen asks

`Environment.IsPrivilegedProcess` on Windows opens the process's own token, asks `GetTokenInformation` for `TokenElevation`, and gives
back "elevation.TokenIsElevated != Interop.BOOL.FALSE". It asks neither for the group of administrators nor for the integrity level.
`TokenIsElevated`: "A nonzero value if the token has elevated privileges; otherwise, a zero value."

## The ways

| Way | What the sources say | For the kit |
|---|---|---|
| A start through Explorer | The first run in the Sandbox, 2026-12-30: `inside.administrator=yes`. So the desktop's own Explorer is an administrator's there | Doesn't work |
| A task with the run level "limited", same user | "The attribute value will also be ignored if User Account Control (UAC) is turned off." With UAC on: "By default, a task runs with low level privileges" | Was tried first, until the second run said `uac=off`. No longer in the kit |
| Another, ordinary user | Microsoft's blog: for a "Standard user", the type is `TokenElevationTypeDefault`, UAC on or off, and there are "no administrator privileges to split out" | **Tried second.** It doesn't depend on UAC, but Windows refused to start the installed program for it ([third run](ms-windows-sandbox-second-run.md)) |
| `runas /trustlevel:0x20000` | `SAFER_LEVELID_NORMALUSER`, 0x20000: "Allows programs to execute as a user that does not have Administrator or Power User user rights." Nothing about `TokenElevation`. That the process keeps the high level and the full type is `[NEEDS VERIFICATION]`: only a search engine's summary of a Stack Overflow answer (question 30970433) said so, and the page itself couldn't be read | Not taken: it may still count as elevated |
| A restricted token (`LUA_TOKEN`) | "The new token is a LUA token", no more. A reader of the blog: "Even the LUA_TOKEN option to CreateRestrictedToken doesn't work", and "the correct solution is to use the limited token that was generated for you at logon" | **Tried first** since the third run: what the reader says didn't hold on the PC (below) |
| The linked token from the logon | "administrative users cannot split their tokens if UAC is disabled" | Not taken: with UAC on, the task gives the same |
| UAC on (`EnableLUA`), then a restart | 1 "enables the 'administrator in Admin Approval Mode' user type". That data survives a restart in the Sandbox is [on its page](ms-windows-sandbox-and-signing.md). Nothing says that somebody is logged on again, or that `LogonCommand` runs again | Not taken: the most that could go wrong |

A readers' comment is no word of Microsoft's. It had decided against two ways, and for one of them that was wrong.

## The Sandbox's own user, limited

- `CreateRestrictedToken`: "If a process calls **CreateProcessAsUser** using a restricted version of its own token, the calling process does not need to have
  the **SE_ASSIGNPRIMARYTOKEN_NAME** privilege." Its warning: such programs "should run [...] on desktops other than the default desktop". In the
  Sandbox there is nothing to protect from Umbrapen, and its window has to be seen.
- `CreateProcessAsUser`: with no variables given, "the new process uses the environment of the calling process".
- Integrity: "Standard users receive medium, elevated users receive high."
- **Tried on the PC (Windows 11, 10.0.26300, UAC on, no administrator),** with the administrator's token that Windows gives an ordinary program only to look at
  (`TokenLinkedToken`). `TokenElevation` was 1 before. It stayed 1 with the administrators' group denied, with the level set to medium and
  with `DISABLE_MAX_PRIVILEGE`, and with all three. **With `LUA_TOKEN` it was 0,** with or without the others.
- A program started that way from the user's own token had the medium level and the variables.
- `[NEEDS VERIFICATION: the next run]`: that `LUA_TOKEN` does the same where UAC is off. The kit asks the worker before anything is installed, and
  takes the second user if not.

## Starting the installed program

Microsoft on packages: "App packages are installed on a per-user basis", and their files are "heavily locked down". No page was found that says who may start
such a program from its file.

| Way | What it needs, by the sources | Do variables reach the program? Tried on the PC with Microsoft's PowerShell package, as the user who was logged on |
|---|---|---|
| The program's file | Nothing found. The first run did it in the Sandbox for its own user, through Explorer, and the program had its identity | **Yes** |
| `Invoke-CommandInDesktopPackage` | "A debugging tool". The program gets the identity, and "a token that's similar to, but not identical to, a real" one. "No guarantees are made". With `-PreventBreakaway`, `cmd.exe` can "launch multiple other tools in the package context" | **Not by itself. Yes** when the command is another program that sets them and then starts it: tried with `cmd.exe`, and with the kit's `start.ps1`, which also hands back Windows' number when the start fails (2 for a file that isn't there) |
| `IApplicationActivationManager` | Activates "in the current session". Nothing about a second user in it | **No.** So the lines that need them aren't tested then |

All three also worked from a program that was limited as above. For a second user, nothing was tried on the PC, and the sources say nothing.

**A real logon of the second user** at the logon screen wasn't taken: no page was found that gives a way without somebody typing or a restart, and a restart may lose
the script.

## Another user on the visible desktop

`CreateProcessWithLogonW`:

- "The application must add permission for the specified user account to the specified window station and desktop, even for
  WinSta0\Default." So `Start.cs` does that.
- "If this parameter is **NULL**, the new process uses an environment created from the profile of the user".
- `LOGON_WITH_PROFILE`: "Log on, then load the user profile in the **HKEY_USERS** registry key."
- Not from "LocalSystem". The kit's script runs as the Sandbox's user.

`New-LocalUser` "creates a local user account". The page names no group that it joins, so the kit adds it to Users.

## The package

- `Add-AppxPackage` "adds a signed app package to a user account". So the ordinary user installs it.
- `Get-AppxPackage -User`: for another user than the current one, "you must run this command with administrator permissions". It takes a SID.
- That Windows installs a package for a user who was logged on by `CreateProcessWithLogonW`, with the firewall rule, was seen in
  [the second run](ms-windows-sandbox-second-run.md).
