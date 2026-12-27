- URL: https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements (updated 2026-08-24) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/view-app-identity-details (updated 2025-12-18) ;
  https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-targetdevicefamily (updated 2026-06-17) ;
  https://learn.microsoft.com/en-us/windows/release-health/windows11-release-information (updated 2026-12-12) ;
  https://learn.microsoft.com/en-us/windows/msix/package/create-app-package-with-makeappx-tool (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-manual-conversion (updated 2026-04-15)
- Read: 2026-12-27
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

What the Store and Microsoft's tools ask of the package that [`agent/packaging/release`](../../agent/packaging/release/README.md) makes.

## The version number (app package requirements)

- "the last (fourth) section of the version number is reserved for Store use"; it "must be left as 0 when you build your package".
- The other sections are 0 to 65535, "except for the first section, which cannot be 0".

## The signature (the same page)

- "The Microsoft Store will automatically re-sign your MSIX/AppX packages".
- "You don't need to purchase a CA-trusted code signing certificate for MSIX/AppX Store submissions."
- **The page doesn't say outright that the Store takes a package without any signature** `[NEEDS VERIFICATION: the first upload]`.

## Where the identity stands (view app identity details)

"expand **Product management** in the left navigation menu. Select **Product identity**." The page lists
Package/Identity/Name, Package/Identity/Publisher and Package/Properties/PublisherDisplayName.

## The Windows version (TargetDeviceFamily; Windows 11 release information)

- MinVersion: "Used for applicability at deployment time. If the device family version of the system is lower than MinVersion, then the
  app is not considered applicable."
- MaxVersionTested: "The maximum version of the device family that your app is targeting that you have tested it against."
- "Version 21H2 (OS build 22000)". The earliest row of the page's table is "2021-10 A | 2021-10-04 | 22000.194". So Windows 11 begins
  with build 22000.

## makeappx

- `/nv`: "Skips semantic validation." So it is never used here. `/h`: the default is SHA256.
- "Packages built by MakeAppx.exe are not guaranteed to be installable."

## Icons of other sizes (packaging a desktop app by hand)

After making the target-size icons without a plate, "you'll have to generate a new PRI file", with `makepri createconfig` and
`makepri new`. The page says nothing about files with `scale-` in their names.
