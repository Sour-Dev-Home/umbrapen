- URL: none; read from Microsoft's own files on a PC with Windows 11 (10.0.26300), and tried with a small program of our own
- Read: 2026-12-27
- Licence: facts only, nothing copied
- Commit: not recorded; the versions are named below

**Not a web page.** Windows Sandbox was not started for any of this.

## The names in the Sandbox's file

Searched as text (ASCII and UTF-16) in `WindowsSandbox.exe` 10.0.26100.1 and in `SandboxCommon.dll` of the package
`MicrosoftWindows.WindowsSandbox` 0.8.114.0:

- Both hold `VGpu`, `Networking`, `MappedFolders`, `MappedFolder`, `HostFolder`, `SandboxFolder`, `ReadOnly`, `LogonCommand`, `Command`,
  `AudioInput`, `VideoInput`, `ProtectedClient`, `PrinterRedirection`, `ClipboardRedirection`, `MemoryInMB`, and the values `Enable`,
  `Disable` and `Default`.
- `WindowsSandbox.exe` also holds `WDAGUtilityAccount` and `Users\WDAGUtilityAccount`.
- The control: the made-up word `NoSuchWordAtAll` is in neither.

What they do is on [Microsoft's pages](ms-windows-sandbox-and-signing.md).

**The graphics card's setting has two spellings, and a wrong one may leave the card on:**

- `SandboxCommon.dll` keeps the settings in the class `WsbRecipe`. Its attributes for XML name the root `Configuration`, and for the
  property `VGpu` the element **`vGPU`**. The other settings have no name of their own there, except the lists `MappedFolders` and `LogonCommand`.
- `WindowsSandbox.exe`, which Windows opens a `.wsb` file with, holds only **`VGpu`**.
- .NET's reader for XML tells capital letters apart and by default skips an element that it doesn't know `[NEEDS VERIFICATION: that this
  library uses it that way]`. So the kit writes both. Whether the Sandbox takes a file with both is `[NEEDS VERIFICATION: the first start]`.

## Microsoft's own display adapters

Read in the driver files of Windows (`DriverStore\FileRepository`, versions 10.0.26100.x). All four have Microsoft as the provider, so
the maker doesn't tell a virtual card from a harmless adapter:

| File | Name | What it is |
|---|---|---|
| `vrd.inf` | Microsoft Virtual Render Driver, `PCI\VEN_1414&DEV_008E` | "Virtual Render Driver (VRD)": the virtual graphics card |
| `display.inf` | Microsoft Basic Display Adapter | "in-box Basic Display Adapter driver" |
| `rdpidd.inf` | Microsoft Remote Display Adapter | the screen of a remote connection |
| `wvmbusvideo.inf` | Microsoft Hyper-V Video | the screen of a virtual machine |

Which of them the Sandbox shows, with the graphics card on or off, is `[NEEDS VERIFICATION: the first run]`. The kit lets only the last three pass.

## Why Windows refuses a package

`winerror.h` in the SDK 10.0.26100.0: `TRUST_E_NOSIGNATURE` is `0x800B0100` and `CERT_E_UNTRUSTEDROOT` is `0x800B0109`. That the
installation names these two, for no signature and for a certificate of our own, is `[NEEDS VERIFICATION: the first run]`.

## signtool from a folder of its own

`signtool.exe` 10.0.26100.0, copied with the files that its `.manifest` files name, said "No signature found" about the unsigned
test package (`signtool verify /pa`), so it could read that kind of file from there. It signed nothing on the PC. `signtool sign /?`:
`/fd` is the hash, `/sha1` picks the certificate by its thumbprint, and `/s` "The default is the "MY" Store."

## A crash and .NET's memory dump

Tried with a console program for .NET 10.0.16, `DOTNET_DbgEnableMiniDump=1`, `DOTNET_DbgMiniDumpName` set to a file, `createdump.exe`
in .NET's folder, and code that .NET ran first because `DOTNET_STARTUP_HOOKS` named it:

| How it ended | The program's own handler for errors | Dump |
|---|---|---|
| `Environment.FailFast` | not called | yes |
| An error that nobody caught, with a handler that ends the process, as Umbrapen's does | called | no |

- So only the first way tests what a missing `createdump.exe` does.
- The hook was built by the C# compiler that belongs to Windows PowerShell 5.1, and .NET 10 ran it.
- With `libsodium.dll` taken away, the same hook reported `DllNotFoundException`. With it, "loaded".

## Switching startup hooks off

Tried on 2026-12-27 with a small console program of our own, not with Umbrapen. It was self-contained, not trimmed, for .NET 10.0.16, and
published twice. `DOTNET_STARTUP_HOOKS` named a hook that writes "HOOK RAN", and the program itself writes "main ran":

| Published with | `app.runtimeconfig.json` held | What it wrote |
|---|---|---|
| `-p:StartupHookSupport=true` | `"System.StartupHookProvider.IsSupported": true` | "HOOK RAN", then "main ran" |
| `-p:StartupHookSupport=false` | `"System.StartupHookProvider.IsSupported": false` | only "main ran", exit code 0 |

- So the setting stops hooks in a program that isn't trimmed too. The first row is the control.
- With `false`, the variable `DOTNET_System_StartupHookProvider_IsSupported=1` didn't turn the hook back on.
- Not tried: other ways to load code into a .NET program, such as the profiler's variables.
