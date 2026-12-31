- URL: https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getstagedpackageorigin (updated 2025-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getcurrentpackagepath (updated 2025-07-01)
- Read: 2026-12-30
- Licence: quoted for review (Microsoft Learn; one list from a header of the Windows SDK)
- Commit: not recorded; read as web pages, and from the Windows SDK 10.0.26100.0

How Windows says where a package comes from and where it lies. More about the first is in
[an earlier source](ms-routes-networks-and-package-signature.md).

## The origin

**GetStagedPackageOrigin** "Gets the origin of the specified package", by its full name. "If the function succeeds it returns ERROR_SUCCESS.
Otherwise, the function returns an error code", such as ERROR_INVALID_PARAMETER.

**The values,** from `um/appmodel.h`. The page about the list, `ne-appmodel-packageorigin`, gave error 404, so what each one means is only read
from its name:

| Name | Value |
|---|---|
| `PackageOrigin_Unknown` | 0 |
| `PackageOrigin_Unsigned` | 1 |
| `PackageOrigin_Inbox` | 2 |
| `PackageOrigin_Store` | 3 |
| `PackageOrigin_DeveloperUnsigned` | 4 |
| `PackageOrigin_DeveloperSigned` | 5 |
| `PackageOrigin_LineOfBusiness` | 6 |

**Tried** on 2026-12-30, on one PC with Windows 11, without administrator rights, for all 135 packages of the account, only by reading: 73 that
`Get-AppxPackage` calls "Store" gave 3, 44 "System" gave 2, and 18 "Developer" gave 5. No other pair came up.

**Not known** `[NEEDS VERIFICATION]`: what it gives for a package of our own from the Store, also for a private audience; and for the files of a Store
package that somebody registers again as loose files in developer mode.

## The folder

**GetCurrentPackagePath** "Gets the package path for the calling process." It returns ERROR_SUCCESS; APPMODEL_ERROR_NO_PACKAGE, "The process has no
package identity"; or ERROR_INSUFFICIENT_BUFFER. The length on output is "in characters, including the null terminator". It is in `Kernel32.dll`.

**Tried** on the same day, and only without a package: the call gave 15700 (APPMODEL_ERROR_NO_PACKAGE).

**Another function was tried in its place** for the 135 packages, because `GetCurrentPackagePath` only answers for the program that asks:
`GetStagedPackagePathByFullName`, which Umbrapen doesn't use. Its folder is the `InstallLocation` of `Get-AppxPackage` for all of them, and for all 73
from the Store it is in `WindowsApps` in the usual folder for programs.

**Not known** `[NEEDS VERIFICATION]`: what `GetCurrentPackagePath` gives inside a package, so also that it is the same folder; and whether the path of a
running program begins with it when the user has moved the app to another drive.
