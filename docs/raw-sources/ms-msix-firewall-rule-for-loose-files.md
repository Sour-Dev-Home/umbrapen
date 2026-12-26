- URL: https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop2-firewallrules (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop2-rule (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop2-extension ;
  https://learn.microsoft.com/en-us/windows/msix/msix-server-2019 (updated 2025-01-27) ;
  https://learn.microsoft.com/en-us/windows/msix/app-package-updates ;
  https://learn.microsoft.com/en-us/powershell/module/appx/add-appxpackage?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/powershell/module/netsecurity/get-netfirewallrule?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/powershell/module/netsecurity/remove-netfirewallrule?view=windowsserver2025-ps (updated 2025-05-14) ;
  https://learn.microsoft.com/en-us/windows/msix/package/create-certificate-package-signing (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.security/about/about_certificate_provider?view=powershell-5.1
  (updated 2025-09-29) ;
  https://learn.microsoft.com/en-us/powershell/module/pki/export-certificate?view=windowsserver2025-ps (updated 2025-05-29) ;
  https://learn.microsoft.com/en-us/powershell/module/pki/import-certificate?view=windowsserver2025-ps (updated 2025-05-29) ;
  https://learn.microsoft.com/en-us/powershell/module/pki/new-selfsignedcertificate?view=windowsserver2025-ps (updated 2026-11-25)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

What the manifest's rule can say is in [`ms-msix-firewall-and-startup.md`](ms-msix-firewall-and-startup.md). This file is about
packages from loose files, administrator rights and updates.

## The place in the manifest

- `desktop2:Extension`, Category: "windows.firewallRules , windows.desktopEventLogging (in Package)". So the rule stands under
  `Package/Extensions`, not in the `Application`. The page of `desktop2:FirewallRules` shows both places.
- `desktop2:FirewallRules`: "desktop2:Rule{0,1000}". `Executable` "must end with ".exe"". `desktop2:Rule` requires `Direction`,
  `IPProtocol` and `Profile`; the ports are optional.
- **Tried:** `makeappx.exe pack` of the Windows SDK 10.0.26100.0 accepted both versions of the manifest in
  `agent/packaging/store-test/firewall`. The control, with an unknown element: "0x80080204 - The specified package format is not
  valid". makeappx doesn't say whether Windows will register the package or make the rule.

## Loose files, administrator rights, updates

- **No page read says that a package from loose files gets no rule, and none says that it gets one.** The same for administrator
  rights and for what an update does with the rule. The pages above, the "Integrate your desktop app" page and the page on loose
  file registration ([`ms-msix-ways-to-install.md`](ms-msix-ways-to-install.md)) were read for it, and Learn's own search was
  asked for "windows.firewallRules" with "administrator", "loose file registration" and "not created". The control: the same
  search finds the pages of `desktop2:FirewallRules` and `desktop2:Rule`. Forums and blogs were not searched.
- One limit is named: "The following package extensions are not supported on Windows Server 2019: windows.firewallRules".
- `Add-AppxPackage -Register`: "registers an application in development mode. You can use development mode to install
  applications from a folder of unpackaged files."
- Updates: "app updates require the version of the new package to be higher than the current one."

## Reading and removing a rule

- `Get-NetFirewallRule -PolicyStore ActiveStore` "retrieves all of the firewall rules in the active store, which is a
  collection of all of the policy stores that apply to the computer."
- `Remove-NetFirewallRule -Name`: "Specifies that only matching firewall rules of the indicated name are removed."
- **Tried** without administrator rights, on one PC with Windows 11, 2026-12-25: both that list and the one of
  `HNetCfg.FwPolicy2` could be read. They didn't have the same number of rules.

## A certificate of one's own

- `New-SelfSignedCertificate` with `-CertStoreLocation "Cert:\CurrentUser\My"`; `Export-PfxCertificate`; then "import it into the
  Local Machine Trusted People store ... from an admin PowerShell session".
- "By adding a certificate to local machine certificate stores , you affect the certificate trust of all users on the
  computer. It is recommended that you remove those certificates when they are no longer necessary to prevent them from being
  used to compromise system trust."
- `Remove-Item` on a certificate: the "DeleteKey dynamic parameter deletes the private key."
- `Export-Certificate`: "The private key is not included in the export." `Import-Certificate` "imports one or more certificates
  into a certificate store"; its examples import a `.cer` file, one of them into a store of the local machine.
- `New-SelfSignedCertificate`: "This cmdlet adds the built-in test certificate to the intermediate certification authority
  (CA) certificate store of the device." The page speaks of its built-in test certificate there, not of ours.
