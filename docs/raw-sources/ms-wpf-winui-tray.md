- URL: https://learn.microsoft.com/en-us/windows/apps/get-started/windows-developer-faq ;
  https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.notifyicon ;
  https://github.com/microsoft/microsoft-ui-xaml/issues/2020 ;
  https://github.com/microsoft/WindowsAppSDK/issues/713 ;
  https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/packaging/ ;
  https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows
- Read: 2026-12-21 (through a research agent; short quotes, the rest summarised)
- Licence: quoted for review (Microsoft)
- Commit: n/a

- **Support:** the FAQ recommends WinUI 3 for new apps, and says WPF "is supported and continues to receive feature,
  performance, accessibility, and Fluent-style improvements".
- **Tray icon:** both WinUI requests (the two GitHub issues) are open. WPF can use the Windows Forms `NotifyIcon`,
  whose page lists .NET 10.
- **Packaging:** both can ship as MSIX. WinUI 3 also brings the Windows App SDK runtime.
- **DPI:** WPF scaling is handled by the framework from Windows 10 1607; the app declares PerMonitorV2. The page doesn't
  cover WinUI 3.
