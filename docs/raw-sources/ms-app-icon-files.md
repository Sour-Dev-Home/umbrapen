- URL: https://learn.microsoft.com/en-us/windows/apps/design/iconography/app-icon-construction (updated 2026-08-05) ;
  https://learn.microsoft.com/en-us/windows/uwp/app-resources/images-tailored-for-scale-theme-contrast (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.icon (updated 2026-05-27) ;
  https://learn.microsoft.com/en-us/dotnet/api/system.drawing.icon.fromhandle (updated 2026-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/gdi/wm-displaychange (updated 2024-01-06)
- Read: 2026-12-26
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## Icon scaling

"When Windows displays your app's icon, it will look for an exact size match first. If there is no exact match it will look
for the next size above and scale down."

| Windows 11 scale factor | 100% | 125% | 150% | 200% | 250% | 300% | 400% |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Context menu, title bar, system tray | 16px | 20px | 24px | 32px | 40px | 48px | 64px |
| Taskbar, search results, Start all apps list | 24px | 30px | 36px | 48px | 60px | 72px | 96px |
| Start pins | 32px | 40px | 48px | 64px | 80px | 96px | 256px |

"Apps should have, at the bare minimum: 16x16, 24x24, 32x32, 48x48, and 256x256."

## The logos of a manifest

"The manifest points to a base image filename (for example, `Square44x44Logo.png`), and you provide pre-scaled variants using
qualifiers (for example, `Square44x44Logo.scale-200.png`)."

| Manifest entry | Base size | 100% | 125% | 150% | 200% | 250% | 300% | 400% |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Square44x44Logo | 44 px | 44 px | 55 px | 66 px | 88 px | 110 px | 132 px | 176 px |
| Square150x150Logo | 150 px | 150 px | 188 px | 225 px | 300 px | 375 px | 450 px | 600 px |
| StoreLogo | 50 px | 50 px | 63 px | 75 px | 100 px | 125 px | 150 px | 200 px |

The page's lists of files for the tiles and the Store logo have the scales 100, 125, 150, 200 and 400.

**Target sizes** (the page calls the file `AppList`): 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256. Each as
`targetsize-16.png`, `targetsize-16_altform-unplated.png` ("Dark theme (Required)") and
`targetsize-16_altform-lightunplated.png` ("Light theme (Required)").

"Separate files for all three theme variations (default, light theme, dark theme) are required, even if the icon is the same. If
you do not provide these files, your icon will appear on a system icon plate to ensure a minimum contrast ratio."

"Windows 11 does not use the tile assets, but currently at minimum the Medium tile assets at 100% are required to publish to the
Microsoft Store."

From the second page: "you need to define at least one variant without a `TargetSize` qualifier", and `scale` and
`targetsize`: "you can't use them both on a single variant of a resource". Its examples use the name
`Square44x44Logo.targetsize-24.png`.

## The icon of a WPF window

**Window.Icon:** "A WPF window always displays an icon. When one is not provided by setting Icon, WPF chooses an icon to display
based on the following rules: 1. Use the assembly icon, if specified." That is the project's `<ApplicationIcon>`. "For each
window, this icon is used in its title bar, its task bar button, and in its ALT-TAB application selection list entry."

## Handles and messages

**Icon.FromHandle:** "When using this method, you must dispose of the original icon by using the `DestroyIcon` method in the
Windows API to ensure that the resources are released."

**WM_DISPLAYCHANGE:** "sent to all windows when the display resolution has changed." The page doesn't mention the scaling.
