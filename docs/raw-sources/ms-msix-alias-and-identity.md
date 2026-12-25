- URL: https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap5-appexecutionalias (updated
  2026-06-17) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap5-executionalias (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap-visualelements (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-application (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/desktop-to-uwp-extensions (updated 2026-09-28) ;
  https://learn.microsoft.com/en-us/windows/uwp/launch-resume/console-uwp (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getcurrentpackagefullname (updated 2025-07-01)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## A command for the terminal

**Integrate your desktop app.** "Users and other processes can use an alias to start your application without having to specify
the full path to your app." "It must always end with the ".exe" extension." "If multiple apps register for the same alias, the
system will invoke the last one that was registered".

**uap5:AppExecutionAlias.** `desktop4:Subsystem`: "Indicates whether the app uses the Windows subsystem or the console
subsystem." Values: "console", "windows". Its child `uap5:ExecutionAlias` has the required attribute `Alias`.

**uap:VisualElements.** `AppListEntry`: "The entry in the All Apps List. Select none for entry points that do not need start menu
tiles."

**UWP console apps** (another kind of program): "UWP console apps may not create a window." The page says this of UWP console
apps, not of full-trust programs.

**An example from Microsoft on the PC.** The manifest of the installed package `MicrosoftWindows.WindowsSandbox`, read on
2026-12-25, declares its command `wsb.exe` in this form: `uap5:Extension` with `EntryPoint="Windows.FullTrustApplication"`,
in it `uap5:AppExecutionAlias` with `desktop4:Subsystem="console"`, and `AppListEntry="none"`. Its `Application` element also
has `desktop4:SupportsMultipleInstances="true"`.

**That attribute is required.** Without it, `Add-AppxPackage -Register` and `makeappx pack` (Windows SDK 10.0.26100.0) both refused
our manifest on 2026-12-25: "error 0x80080204: App manifest validation error: [...] The AppExecutionAlias element cannot declare the
attribute Subsystem with value console without declaring the attribute SupportsMultipleInstances with value true in element
Application." Microsoft's page about the `Application` element says it only of console apps in general: "Console apps will always be multi-instanced and must explicitly declare
**SupportsMultipleInstances**."

## Which package a process belongs to

**GetCurrentPackageFullName.** "Gets the package full name for the calling process." It returns ERROR_SUCCESS, or
APPMODEL_ERROR_NO_PACKAGE: "The process has no package identity." The length on output is "in characters, including the null
terminator."
