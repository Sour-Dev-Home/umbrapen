- URL: https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes (updated 2026-10-12) ;
  https://learn.microsoft.com/en-us/windows/msix/msix-containerization-overview (updated 2026-04-15) ;
  https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-prepare (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute
  (updated 2025-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata (updated 2026-11-02)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## Files

**How packaged desktop apps run.** Windows 10, version 1903 and later:
- "All newly created files and folders in the user's `AppData` folder ... are written to a private per-user, per-app location;
  but merged at runtime to appear in the real `AppData` location."
- "In response to a file open command, the OS will open the file from the per-user, per-package location first. If that
  location doesn't exist, then the OS will attempt to open the file from the real `AppData` location. If the file is opened
  from the real `AppData` location, then no virtualization for that file occurs. File deletes under `AppData` are allowed if
  user has permissions."
- "State separation also allows packaged desktop apps to pick up where an unpackaged version of the same app left off."
- "Writes to files/folders in the app package aren't allowed."
- "The default location for new packages on a new machine is under `C:\Program Files\WindowsApps\<package_full_name>`". "After
  deployment, package files are marked read-only, and are heavily locked down". "Visual Studio can register a development
  layout directly from its build output."
- Uninstalling: "all files and folders located under `C:\Program Files\WindowsApps\<package_full_name>` are removed, as well as
  any redirected writes to `AppData` or the registry".

**The overview says something else** about full trust: "Writes to **user profile locations** (such as `AppData`) are redirected
to per-package locations for AppContainer apps, or pass through for full-trust apps." The two pages don't agree.

## A process that the program starts

**UpdateProcThreadAttribute**, PROC_THREAD_ATTRIBUTE_DESKTOP_APP_POLICY, "relevant only to win32 applications that have been
converted to UWP packages by using the Desktop Bridge":
- PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_ENABLE_PROCESS_TREE: "The process being created will create any child processes
  outside of the desktop app runtime environment. This behavior is the default for processes for which no policy has been
  set."
- PROCESS_CREATION_DESKTOP_APP_BREAKAWAY_DISABLE_PROCESS_TREE: "... will create any child processes inside of the desktop app
  runtime environment."

The page doesn't say whether a program file inside the package is an exception.

## Before packaging

**Prepare to package a desktop application.**
- "apps that require elevation for any part of their functionality won't be accepted into the Store."
- "Your application installer must be able to run silently, and it must install all of its prerequisites that aren't on by
  default on a clean OS image."
- "**Your app uses a VCLibs framework package**. ... you must reference the package as a dependency in your package manifest.
  When customers install the retail version of your app from the Microsoft Store, the package will be installed from the Store
  along with your app. The dependencies will not get installed if you side load your app."
- "At runtime, your packaged desktop application won't get the same working directory".
- "All apps submitted to the Microsoft Store must be compatible with Windows 10 S."

## Keys

**CryptProtectData.** "Typically, only a user with the same logon credential as the user who encrypted the data can decrypt
the data." The page doesn't name packages (the search and its control are in `ms-msix-full-trust-and-injection.md`).
