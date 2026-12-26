- URL: https://github.com/MicrosoftDocs/sdk-api/blob/docs/sdk-api-src/content/dwmapi/ne-dwmapi-dwmwindowattribute.md (the
  source of the page at https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute),
  https://learn.microsoft.com/en-us/windows/apps/design/accessibility/high-contrast-themes and
  https://learn.microsoft.com/en-us/windows/apps/develop/input/text-scaling
- Read: 2026-12-25
- Licence: CC-BY-4.0 for the first, as recorded for its repository in `ms-screen-capture-apis.md`; the other two are
  Microsoft Learn pages, quoted in short excerpts. Markup removed
- Commit: 16e04dd1c5e594d8bc33c120261258c0c237da1f, the latest that changed the first page. The others name none

## The colour of a window's title bar

- DWMWA_CAPTION_COLOR: "Specifies the color of the caption. The pvAttribute parameter points to a value of type COLORREF."
- "Specifying DWMWA_COLOR_DEFAULT (value 0xFFFFFFFF) for the color will reset the window back to using the system's default
  behavior for the caption color."
- "This value is supported starting with Windows 11 Build 22000."
- DWMWA_TEXT_COLOR says the same three things of "the caption text color".

The page doesn't say what an older Windows does with them. That it returns an error and changes nothing is
`[NEEDS VERIFICATION]`: the agent ignores the answer, and `LookTests` shows only that a refusal throws nothing.

## Contrast themes

- "Do not hard-code colors in HighContrast. Use SystemColor Color and ColorBrush resources."
- SystemColorHighlightTextColor: "Pair with SystemColorHighlightColor".
- SystemColorButtonTextColor: "Pair with SystemColorButtonFaceColor".

## Text size

- Windows' "Text size" goes from 100 % to 225 %, and a program hears of a change through
  `UISettings.TextScaleFactorChanged`.

Neither page says where Windows keeps the number. The registry value that the agent reads
(`HKCU\Software\Microsoft\Accessibility`, `TextScaleFactor`) is `[NEEDS VERIFICATION]`; without it, text has its normal
size.
