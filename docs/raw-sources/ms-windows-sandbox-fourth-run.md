- URL: none; the fourth run of the kit in `agent/packaging/sandbox/`, and what was tried on the PC afterwards
- Read: 2026-12-30
- Licence: facts only, nothing copied
- Commit: the coordinating session says that the kit was made from our own 849a266. The results don't name it, so they can't prove it. The test
  package's SHA-256 begins with 5f3cfe4ac5b5

**Not a web page.** Windows 11 (10.0.26300), in Windows Sandbox. The first run that came to its end with a program that started:
105 lines ok, 1 failed, 2 that prove nothing.

## What the run answered

- **The start:** `uac=off`, `user.way=limited`, `start.way=limited-file`. The first way worked at once: the Sandbox's own user, without its
  administrator's rights, starts the installed program from its file. The five other ways weren't tried.
- **The program:** `start.window=shown`, `start.administrator=no`, `start.user=own`, `start.identity=package`. Its .NET, libsodium and `vcruntime140.dll`
  were its own (`start.dotnet`, `inside.sodium-file`, `inside.vcruntime-file`), on a Windows without .NET and without `vcruntime140.dll`.
- **The firewall rule:** `installed.rules=1`: its own program, TCP 47810, private networks, any sender, no edge traversal.
- **The pairings:** a made-up iPad was in the list (`inside.pairings=1`) and still there after a crash and a new start (`again.pairings=1`). The list was in the
  package's own `LocalCache\Umbrapen` (`present.pairings-place=own`).
- **The crash:** it left no memory dump of .NET's or Windows' (`crash.dumps=0`, `crash.windows-dumps=0`). The control, a copy without a package and with
  `createdump.exe`, left one (`control.dumps=1`).
- **Uninstalling while it ran** left no package, program, rule, folder, package data, list of pairings or autostart.

## What failed, and why

`control.plain-data=no`: the copy without a package made no folder `%LOCALAPPDATA%\Umbrapen`. So `present.plain-data` and `left.plain-data` prove nothing.

- **From the code:** Umbrapen makes that folder at each start, when it opens its list (`DeviceStore.Open`, called by `App.StartAgent`). The kit's hook runs before
  Umbrapen's first line. For this start the kit asked it for nothing that needs the list, so it reported at once, and the kit crashed the program straight
  afterwards. For the package's start it had to pair an iPad, and so it waited for the list.
- **Tried on the PC** with a small WPF program of our own, not Umbrapen, that makes a folder as it does, and with the kit's hook in it, twice each: asked for nothing, the
  hook reported before the folder was there, and 2 s later it was there. Asked to count the list, it reported only when the folder was there.
  The kit asks for that since then, and **that hasn't run in the Sandbox.**
- So the crash most likely came before the folder. **That it was so in the Sandbox isn't proven:** the results hold no times.

## What was left

`left.names=2`, and the maintainer read both names in the black window: one report of Windows' own about the forced crash, a folder
`Microsoft\Windows\WER\ReportQueue\AppCrash_UmbrapenTestOnly_...` in `C:\ProgramData`. It was listed twice, because the link `All Users` in
the folder of all users leads to `C:\ProgramData`. **What the report holds is unknown** `[NEEDS VERIFICATION]`. No file in it, or anywhere else, was newly called
`.dmp`, `.mdmp` or `.hdmp` when the crash was counted.

**The same search answers what `left.plain-data` asks,** for this run:

- It goes through the whole drive with an administrator's rights, and lists files and folders, hidden ones too (`Find-Names` in `parts.ps1`; a test finds a
  folder named `Umbrapen`). The folder in question has that name, and the two names that were left are others.
- That it reaches this user's `AppData\Local`: the same search found `devices.dat` while the package was there and nowhere after uninstalling
  (`present.pairings=yes`, `left.pairings=no`), and the one list lay in there (`present.pairings-place=own`).

It doesn't answer `present.plain-data`, whether the folder was there **before** uninstalling: of that search only the number was kept, 20.
