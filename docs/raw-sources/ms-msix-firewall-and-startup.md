- URL: https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/desktop-to-uwp-extensions (updated 2026-09-28) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop2-firewallrules ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop2-rule ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop2-extension ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-desktop-startuptask (the schema pages
  updated 2026-06-17)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## Firewall rule in the manifest

- "If your application requires communication through a port, you can add your application to the list of firewall
  exceptions." "To use the "windows.firewallRules" extension category ..., your package needs the **Full Trust Permission
  Level** restricted capability."
- `desktop2:FirewallRules` has one attribute, `Executable`: "The application executable."
- `desktop2:Rule` has exactly these attributes: `Direction`, `IPProtocol`, `Profile` ("domain", "private", "domainAndPrivate",
  "public", or "all"), `LocalPortMin`, `LocalPortMax`, `RemotePortMin`, `RemotePortMax`. **None of them limits who may connect:
  there is no remote address and no local subnet.**
- The pages don't say what remote address Windows puts into the rule, whether it is made when a user without administrator
  rights installs the package, or whether it is made for loose files. (The words admin, elevat and firewall were searched in
  the page of `desktop2:Extension`: only firewall was found, which is the control.)

## Start at login

- "Startup tasks allow your application to run an executable automatically whenever a user logs on." "The user has to start
  your application at least one time to register this startup task."
- "Users can manually disable your app's startup task by using Task Manager. If a user disables a task, you can't
  programmatically re-enable it."
- `Enabled`: "A packaged desktop app can set this value to true to enable the startup behavior when the app is first launched,
  without requiring a call to RequestEnableAsync."
