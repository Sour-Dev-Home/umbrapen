- URL: https://raw.githubusercontent.com/dotnet/core/main/license-information-windows.md ;
  https://raw.githubusercontent.com/dotnet/core/main/license-information.md ;
  https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files (updated 2026-04-15) ;
  https://learn.microsoft.com/en-us/visualstudio/releases/2022/redistribution (updated 2025-09-11) ;
  https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order (updated 2025-04-15) ;
  https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files (updated 2026-08-15) ;
  https://learn.microsoft.com/en-us/dotnet/core/deploying/ (updated 2026-12-04)
- Read: 2026-12-27
- Licence: quoted for review (Microsoft Learn; the licence of dotnet/core's pages wasn't checked)
- Commit: not recorded; read as web pages, through a tool that can shorten a quote

# The VC++ file that libsodium needs, and a release that brings its own .NET

## The file is in .NET under another name

dotnet/core, "license-information-windows.md", under the .NET Library License: "vcruntime140_cor3.dll (used by WPF)", and:
"Note: vcruntime140_cor3.dll is the same binary as vcruntime140.dll, which is included in Visual Studio, … relicensed under
.NET Library License by Microsoft." The page "is provided for informative purposes only, and is not itself a license."
It lists "D3DCompiler_47_cor3.dll (used by WPF)" under the Windows SDK License.

**Two answers about its terms.** The NuGet package that brings the file, `Microsoft.WindowsDesktop.App.Runtime.win-x64`
10.0.16, says MIT for the whole package (its `.nuspec` and `LICENSE`). The page above says .NET Library License. The release
brings both texts, and its `notices/overview.txt` names both. The .NET Library License calls the software "Distributable
Code" that may be distributed in programs, and asks for conditions in return: among them, that users agree to terms that
protect the code at least as much, that the program shows its own copyright notice, and to "indemnify, defend, and hold
harmless Microsoft from any claims, including attorneys' fees, related to the distribution or use of your programs." This is
a reading, not legal advice. What the maintainer has to decide is in `docs/release-listener-plan.md`, part 7.

## Two texts copied from an installed .NET

No package has them, so they are in `agent/src/App/Notices`, unchanged but for the ends of the lines (LF). They come from the
folder of the .NET installed on the building PC, on 2026-12-27, with SDK 10.0.405 and runtime 10.0.16 in it. Neither text
names a version of .NET. SHA-256 of the originals:

- `LICENSE.txt`, here `dotnet-library-license.txt`: `7f6839a61ce892b79c6549e2dc5a81fdbd240a0b260f8881216b45b7fda8b45d`
- `ThirdPartyNotices.txt`, here `dotnet-third-party.txt`:
  `387f2a4d457d0885d65589c117dab1bb9f36f2b8e0dfdcf807855078b05f5450`. It doesn't mention WPF or Windows Forms, and the
  package for Windows Desktop has no such file of its own.

## Read on the PC, 2026-12-27

- `libsodium.dll` 1.0.22 for win-x64 (SHA-256 `64a1f143868309069f0a0a3c8141c0853c4f17243ddf734e92b11c5411739771`) imports
  eight functions of `VCRUNTIME140.dll`. Its linker is version 14.44.
- `vcruntime140_cor3.dll` in the package above (SHA-256
  `d5e4d9a3e835fa679450145d6a7d94e36573a509317111904d9b3712c30d9066`) is version 14.44.35211.0. It calls itself
  `VCRUNTIME140.dll` inside, and "vcruntime140.dll" as its original name.
- No other program file of .NET 10.0.16 asks for a DLL that is neither in the output nor part of Windows
  (`scripts/guards/check_self_contained.py`; the control is that it names `vcruntime140.dll` when the copy is missing).
- NuGet's lock file doesn't name the three runtime packages: a search for `Runtime.win-x64` in
  `agent/src/App/packages.win-x64.lock.json` finds nothing, and `libsodium` in the same file is found.
- NuGet's `contentHash`, computed again from the package without its signature (`scripts/guards/nuget_packages.py`), was
  the one in NuGet's own note for all seven tried: the three runtime packages, `libsodium` 1.0.22, `NSec.Cryptography`
  26.4.0, `QRCoder` 1.10.0 and `System.Security.Cryptography.ProtectedData` 10.0.16. `dotnet nuget verify` printed the
  same hash for the three runtime packages, each signed by Microsoft Corporation and by nuget.org.
- `coreclr.dll` 10.0.16 holds the texts `createdump` and `DbgEnableMiniDump`. What it does with them wasn't tried.
  `[NEEDS VERIFICATION]`

## The other ways, and why not

- **Visual Studio's copy.** Files under `VC\redist` may be distributed unmodified with a valid licence of Visual
  Studio. Its version depends on the PC or the runner that builds.
- **Beside the program or installed.** Microsoft: "It's also possible to directly install the Redistributable DLLs in the
  application local folder… For servicing reasons, we don't recommend…" So a fix of this file comes with a new release of
  ours, as for all of .NET inside.
- **A NuGet package of the file alone:** the search found only other people's, none of Microsoft's.
- **A libsodium that doesn't need it** (libsodium's own build for MinGW): a new download, not tried.
  `[NEEDS VERIFICATION]`

## Where Windows looks for it

"Dynamic-link library search order": for a program without a package, the program's folder comes before `System32`. For a
packaged one, the package's own folders and the program's folder come before `System32`.

## A release with its own .NET

".NET application publishing": such a release "doesn't include the native dependencies of .NET", and it doesn't move to a
newer patch by itself. `NuGetLockFilePath` "Defines a custom lock file location for a project" (package references in
project files).

## Not known

- Whether a new Windows 11 already has `vcruntime140.dll`. `[NEEDS VERIFICATION]`
- That `libsodium.dll` loads with the copy on a PC without Visual C++. Only such a PC shows it. `[NEEDS VERIFICATION]`
