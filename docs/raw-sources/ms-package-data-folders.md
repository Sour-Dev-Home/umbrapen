- URL: https://learn.microsoft.com/en-us/uwp/api/windows.storage.applicationdata (updated 2026-10-21) ;
  https://learn.microsoft.com/en-us/uwp/api/windows.storage.applicationdata.localfolder (updated 2026-10-21) ;
  https://learn.microsoft.com/en-us/uwp/api/windows.storage.applicationdata.localcachefolder (date of the update not noted) ;
  https://learn.microsoft.com/en-us/windows/apps/design/app-settings/store-and-retrieve-app-data (updated 2026-06-03) ;
  https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes (updated 2026-10-12)
- Read: 2026-12-29
- Licence: no licence shown on the page; short excerpts, quoted for review
- Commit: not recorded; read as web pages

Which of a package's own folders Windows backs up, and what uninstalling deletes. How the names of the folders were seen on a PC is in
[the local findings](ms-package-family-name-local-findings.md).

## What is backed up

**ApplicationData:**
- "Local: stored on the device, backed up in the cloud, and persists across updates"
- "LocalCache: persistent data that exists on the current device, not backed up, and persists across updates"
- "LocalCacheFolder and TemporaryFolder are both stored locally and are not backed up to the cloud."

**ApplicationData.LocalFolder:** "This folder is backed up to the cloud."

**ApplicationData.LocalCacheFolder:** "Gets the folder in the local app data store where you can save files that are not included in backup
and restore."

## Uninstalling

**Store and retrieve app data:** "The system removes the contents of these data stores completely and cleanly when your app is uninstalled."

**How packaged desktop apps run:** its sections on `AppData` and on uninstalling say that they apply "only to virtualized apps". The page doesn't
say whether full-trust programs are such.

## What the quotes don't say

- **The folders' paths.** That LocalFolder is `LocalState` and LocalCacheFolder is `LocalCache` in `%LOCALAPPDATA%\Packages\<family name>` is taken from
  the names `[NEEDS VERIFICATION]`.
- **Whether all this holds for a full-trust program that writes there by the path,** without `ApplicationData` `[NEEDS VERIFICATION]`.
