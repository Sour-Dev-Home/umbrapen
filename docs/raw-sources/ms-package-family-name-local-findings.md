- URL: none; read from Microsoft's own files on a PC with Windows 11 (10.0.26300), and from what this Windows says about its packages
- Read: 2026-12-28
- Licence: facts only; three lines quoted for review
- Commit: not recorded; the versions are named below

**Not a web page.** Nothing was installed or registered for any of this. Microsoft's pages about these functions weren't read.

## What the headers say (Windows SDK 10.0.26100.0)

- `um/appmodel.h`: `GetCurrentPackageFamilyName(_Inout_ UINT32* packageFamilyNameLength, _Out_writes_opt_(*packageFamilyNameLength) PWSTR packageFamilyName)`.
  It returns ERROR_SUCCESS when it succeeds.
- `shared/winerror.h`: `#define APPMODEL_ERROR_NO_PACKAGE 15700L`, "The process has no package identity." No other error has that text.
- `um/minappmodel.h`: a package's name has 3 to 50 characters (`PACKAGE_NAME_MIN_LENGTH`, `PACKAGE_NAME_MAX_LENGTH`), the publisher's code exactly 13
  (`PACKAGE_PUBLISHERID_MIN_LENGTH`, `PACKAGE_PUBLISHERID_MAX_LENGTH`). `PACKAGE_FAMILY_NAME_MAX_LENGTH` adds one character between
  them: 64 in all.

## What this Windows shows

`Get-AppxPackage` for one user, counted in PowerShell:

- **116 different family names, and all 116 match**
  `^[A-Za-z0-9](?:[A-Za-z0-9.-]{1,48}[A-Za-z0-9-])_[0-9a-hjkmnp-tv-z]{13}$` (small letters without i, l, o and u). That these are all the allowed
  characters is only seen, not read `[NEEDS VERIFICATION]`.
- 86 of them have a folder `%LOCALAPPDATA%\Packages\<family name>`, and 72 of those have `LocalState` in it.
- The permissions of one such `LocalState` (`icacls`, Notepad's): the user, SYSTEM and Administrators, inherited, as in local application
  data itself, and one more entry for a capability (`S-1-15-3-...`), which belongs to that package.
- **`LocalCache`,** counted on 2026-12-29 over all 94 folders in `Packages`: 72 have it. In 17 of those there is a folder `Local`, in 18 a folder
  `Roaming`, and in none a folder `Umbrapen`. That redirected files go to `LocalCache\Local` and `LocalCache\Roaming` is only guessed from those names
  `[NEEDS VERIFICATION]`. The permissions of `LocalCache` weren't read.

**Not shown by any of this** `[NEEDS VERIFICATION]`: that Windows makes `LocalCache` for a full-trust package too, that it doesn't redirect what such a
program writes there, and that uninstalling deletes it. Only a real package can show that.
