- URL: https://learn.microsoft.com/en-us/windows/uwp/debug-test-perf/loose-file-registration (updated 2025-07-17) ;
  https://learn.microsoft.com/en-us/powershell/module/appx/add-appxpackage?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/powershell/module/appx/remove-appxpackage?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/windows/advanced-settings/developer-mode (updated 2026-03-06) ;
  https://learn.microsoft.com/en-us/windows/msix/package/unsigned-package (updated 2026-04-15) ;
  https://learn.microsoft.com/en-us/windows/msix/package/create-certificate-package-signing (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/package-flights (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/visibility-options
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## Loose files

**Deploy an app through loose file registration** (written for UWP):
- "Loose file layout is simply the act of placing app contents in a folder instead of going through the packaging process."
- "You will need to enable developer mode and device discovery on all devices." The next page says that device discovery is
  for a PC that is the target of another one.
- `Add-AppxPackage -Register <path to manifest file>`
- "Loose file layout registration is for developers and designers to quickly validate their apps during active development.
  ... We recommend that the final validation be performed on a packaged app that is signed with a trusted certificate."

**Add-AppxPackage, -Register.** "Indicates that this cmdlet registers an application in development mode. You can use
development mode to install applications from a folder of unpackaged files."

**Remove-AppxPackage.** "removes an app package from a user account." -PreserveApplicationData: "Specifies that the cmdlet
preserves the application data during the package removal. ... only applicable for apps that are ... registered from file layout".
Only -AllUsers says: "you must run the command with administrator permissions."

## Developer mode

- Windows 11 25H2 and later: Settings, "System > Advanced", section "For developers". Before that: the page "For developers".
- "Enabling Developer mode requires administrator access."
- "Device Portal is only enabled (and firewall rules are only configured for it) when the **Enable Device Portal** option is
  turned on." The mode also "Installs and configures firewall rules for SSH services that allow remote installation of apps.
  Enabling **Device Discovery** will turn on the SSH server."
- On when the SSH service runs, the page says two things. "This includes starting an SSH service to allow deployment to this
  device. In order to stop this service, you need to disable Developer Mode." And: "SSH services are enabled when you enable
  Device Discovery on your device. ... The names of the services are *SSH Server Broker* and *SSH Server Proxy*." "To turn off
  the SSH services, turn off Device Discovery." "This is not Microsoft's OpenSSH implementation".
- "When you enable Developer Mode on desktop, a package of features is installed". It is listed under "Settings → System →
  Optional features" as "Windows Developer Mode". The page doesn't say that switching the mode off removes the package or
  its firewall rules.
- "You should enable Device Discovery only if you intend to make the device a deployment target."
- Its value: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock\AllowDevelopmentWithoutDevLicense`, 1 for on.

## Unsigned package (Windows 11)

"In most scenarios, the unsigned package will contain executable content; so you'll need to run PowerShell as administrator."

## Self-signed certificate

"In order to install an app signed with this certificate, the certificate must be imported into the Local Machine Trusted
People certificate store", "from an admin PowerShell session". "By adding a certificate to local machine certificate stores, you
affect the certificate trust of all users on the computer. It is recommended that you remove those certificates when they are
no longer necessary".

## Through the Store, for a few people

- Package flights: "After you have published a submission for your app, you'll see a **Package flights** section". "the
  certification process is applied to package flights just the same as any submission".
- Private audience: "the app will not be discoverable or available to anyone other than people in the group(s) you specify."
  "If you submit a product with this option set to **Public audience**, you can't choose **Private audience** in a later
  submission."
