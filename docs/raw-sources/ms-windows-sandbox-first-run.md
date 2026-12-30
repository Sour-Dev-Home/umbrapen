- URL: none; the first run of the kit in `agent/packaging/sandbox/`, and what was seen on the PC around it
- Read: 2026-12-30
- Licence: facts only, nothing copied
- Commit: our own cb28687, for the kit; the test package's SHA-256 begins with d867a5c4467b

**Not a web page.** Windows 11 (10.0.26300), the package `MicrosoftWindows.WindowsSandbox` 0.8.114.0. The run took about 16 minutes.

## What the run answered

- **The Sandbox takes the file** with both spellings of the graphics card's setting. Inside: `network=off`, `graphics=none`, `in-folder=read-only`.
- **Programs started through Explorer have administrator rights there:** `inside.administrator=yes`, which is .NET's own answer. Umbrapen refused to run
  and showed a message box (`start.window=box`).
- Windows' reasons for refusing the package were the expected ones: no signature, then a signature it doesn't trust.
- Installed: one firewall rule, for the package's program, incoming, TCP 47810, private networks, every sender, switched on, no edge traversal.
- `dotnet=missing` and `vcruntime=missing`, and the process used the package's own .NET, libsodium and vcruntime140.dll. Libsodium loaded. Without
  vcruntime140.dll, a copy of the program couldn't load it.
- With `DOTNET_DbgEnableMiniDump=1`, a crash of the packaged program left no dump. The same crash of a copy with `createdump.exe` left one.
- Removed while its process ran: no package, process, rule, program folder, package folder or autostart was left. Two other names with "Umbrapen" were.
- 7 lines were wrong: `start.window`, `inside.administrator`, `inside.pairings`, `again.pairings`, `present.pairings`, `present.pairings-place` and
  `control.plain-data`. A program that refuses to start opens no main window, makes no list of iPads and no folder for it, so that one cause explains all seven.

**Not answered:** whether the list of iPads is in the package's folder and goes away with it. There never was one. Nor which two names were left: they were
shown only in the middle of the run, and more than 20 lines came after them. By the script they aren't in the kit's own folders, because the search leaves those out.
Windows' own notes about programs (`Prefetch`, error reports) would fit `[NEEDS VERIFICATION: the next run]`.

## The programs on the PC

`Get-Process` while the Sandbox was open: `WindowsSandboxRemoteSession`, `WindowsSandboxServer` and `vmmemWindowsSandbox`. After it was closed, the same
command found none of the three. How soon they go wasn't measured.

## A packaged program started from its file

Tried on the PC with an installed package of Microsoft's, PowerShell 7.7.1, whose program is a full-trust one like Umbrapen. `Process.Start` with
`UseShellExecute` off, the program's full path under `WindowsApps`, and one made-up variable:

| Started | `GetCurrentPackageFullName` | The variable |
|---|---|---|
| The package's `pwsh.exe` | 0, `Microsoft.PowerShell_7.7.1.0_x64__8wekyb3d8bbwe` | arrived |
| The control: Windows PowerShell, from the same parent | 15700, no package | arrived |

So Windows gives the identity for the file's place, without the Start menu, and the parent's variables reach the program.
