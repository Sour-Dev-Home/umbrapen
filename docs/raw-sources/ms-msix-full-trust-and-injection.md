- URL: https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations (updated 2026-12-03) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-application (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/windows/msix/msix-containerization-overview (updated 2026-04-15) ;
  https://learn.microsoft.com/en-us/windows/apps/design/input/input-injection (updated 2026-03-04) ;
  https://learn.microsoft.com/en-us/uwp/api/windows.ui.input.preview.injection.inputinjector (updated 2025-11-21) ;
  https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput (updated 2025-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/secauthz/mandatory-integrity-control (updated 2025-07-10)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## What a packaged desktop program is

**App capability declarations.**
- "Medium IL apps—which are also known as *full trust apps*—don't run in an AppContainer."
- "a Medium IL app is already running as the user; so an app like that can already perform those operations without
  requiring those capabilities." (said of internetClient and enterpriseAuthentication)
- "a Medium IL app *needs* to declare the **runFullTrust** restricted capability."
- runFullTrust: "A full trust app has a process that runs with an integrity level of *medium*".
- "Note that you can sideload apps that declare restricted capabilities without needing to receive any approval. Approval
  is only required when submitting these apps to the Store."

**Application element.** "**Executable**, **EntryPoint**="windows.fullTrustApplication" (equivalent to
**uap10:RuntimeBehavior**="packagedClassicApp", **uap10:TrustLevel**="mediumIL")". From MinVersion 10.0.19041.0 "you should
use the `uap10:RuntimeBehavior` and `uap10:TrustLevel` attributes in preference to the older equivalent combinations".
`uap10:Parameters`: "Contains command line parameters to pass to the extension. Only supported for desktop apps that have
package identity."
Apps with RuntimeBehavior "packagedClassicApp" "implicitly have **AppLifecycleBehavior** of "unmanaged" unless otherwise
specified."

**MSIX containerization overview.** "Full trust apps run with the same permissions as a standard desktop app. Windows
provides *package identity* and some file/registry virtualization, but the app can still access most system resources
directly."

**Mandatory Integrity Control.** "Standard users receive medium, elevated users receive high."

## Injecting input

**SendInput.** "This function is subject to UIPI. Applications are permitted to inject input only into applications that are
at an equal or lesser integrity level."

**inputInjectionBrokered** (capability list): "allows apps to inject various forms of input such as HID, touch, pen, keyboard
or mouse into the system programmatically. This capability is typically used for collaboration apps that can take control
of the system. For a PC, input injection from an app that has this capability will only be received by processes in the same
App Container."

**Simulate user input through input injection** (the WinRT way): "Important APIs: Windows.UI.Input.Preview.Injection". "To use
the input injection APIs in your Windows app you'll need to add the following to the app manifest: ...
`<rescap:Capability Name="inputInjectionBrokered" />`". It says that this input can go "anywhere, including outside your app's
client area", which doesn't fit the sentence in the capability list above.

**InputInjector.** "The APIs in this namespace require the inputInjectionBrokered restricted capability."

## Searched for, and not found

On 2026-12-25 the text of these pages was searched, without regard to case, for
`msix|packag|app ?container|runFullTrust|inputInjection`. Number of lines that match:

| Page | Lines |
|---|---|
| InjectSyntheticPointerInput, CreateSyntheticPointerDevice, SendInput (winuser) | 0, 0, 0 |
| RegisterHotKey (winuser), Shell_NotifyIconW (shellapi) | 0, 0 |
| IDXGIOutput1::DuplicateOutput (dxgi1_2), CryptProtectData (dpapi) | 0, 0 |
| **Control:** App capability declarations | 59 |

So these seven pages name no difference for a packaged program and no capability. They don't say either that there is none.
Two web searches for a report of these functions failing or working in a package found none.
