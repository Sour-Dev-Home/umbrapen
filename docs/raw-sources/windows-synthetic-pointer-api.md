- URL: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-createsyntheticpointerdevice ;
  https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-pointer_pen_info ;
  https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-injectsyntheticpointerinput ;
  https://learn.microsoft.com/en-us/windows/win32/api/winuser/ne-winuser-pointer_feedback_mode (all marked updated 2024-02-22)
- Read: 2026-12-21
- Licence: quoted for review (Microsoft Learn)
- Commit: n/a

CreateSyntheticPointerDevice: minimum client "Windows 10, version 1809" (desktop apps only).
`HSYNTHETICPOINTERDEVICE CreateSyntheticPointerDevice(POINTER_INPUT_TYPE pointerType, ULONG maxCount, POINTER_FEEDBACK_MODE mode)`
- pointerType: "Must be either PT_TOUCH or PT_PEN."
- maxCount: "The maximum number of contacts." For PT_PEN "this value must be 1."

InjectSyntheticPointerInput(device, const POINTER_TYPE_INFO *pointerInfo, UINT32 count): for PT_PEN count "must be 1";
the type "must match the pointerType parameter of the CreateSyntheticPointerDevice call". ptPixelLocation is
"specified relative to top left of the virtual screen".

POINTER_PEN_INFO:
- pressure: "normalized to a range between 0 and 1024. The default is 0 if the device does not report pressure."
- rotation: "clockwise rotation, or twist ... normalized in a range of 0 to 359."
- tiltX: "-90 to +90, with a positive value indicating a tilt to the right."
- tiltY: "-90 to +90, with a positive value indicating a tilt toward the user."

POINTER_FEEDBACK_MODE: DEFAULT = 1, INDIRECT = 2 ("overrides the user's pen and touch settings"), NONE = 3.

Not stated on these pages: pointerFlags sequences for hover vs contact; PEN_FLAGS/PEN_MASK values; any UIPI, integrity
level, uiAccess or foreground requirement on the caller.
