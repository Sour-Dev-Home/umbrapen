- URL: https://github.com/microsoft/winget-pkgs/blob/5f1d6d5187125da144bc44c275b2ade496219d5f/manifests/d/dorssel/usbipd-win/5.3.0/dorssel.usbipd-win.installer.yaml
- Read: 2026-12-21
- Licence: MIT (microsoft/winget-pkgs); quoted for review
- Commit: 5f1d6d5187125da144bc44c275b2ade496219d5f (last commit touching the 5.3.0 folder)

Lines 25-30:

```yaml
- Architecture: x64
  InstallerUrl: https://github.com/dorssel/usbipd-win/releases/download/v5.3.0/usbipd-win_5.3.0_x64.msi
  InstallerSha256: 1C984914AEC944DE19B64EFF232421439629699F8138E3DDC29301175BC6D938
- Architecture: arm64
  InstallerUrl: https://github.com/dorssel/usbipd-win/releases/download/v5.3.0/usbipd-win_5.3.0_arm64.msi
  InstallerSha256: EFD7C4EB99B144C1623E616064A7B262F83D0994B0D7FDE16C95D4B07528B24D
```

The manifest is submitted by the upstream `winget.yml` workflow (dorssel/usbipd-win, aa3db8b, lines 10-27,
`vedantmgoyal9/winget-releaser@4ffc7888...`, identifier `dorssel.usbipd-win`, on `release: released`).
