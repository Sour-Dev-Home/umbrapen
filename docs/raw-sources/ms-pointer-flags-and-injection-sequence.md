- URL: https://learn.microsoft.com/en-us/windows/win32/inputmsg/pointer-flags-contants (updated 2025-03-11) ;
  https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-injecttouchinput (updated 2025-07-01) ;
  https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-pointer_info ;
  https://learn.microsoft.com/en-us/windows/win32/inputmsg/pen-flags-constants (updated 2025-03-11) ;
  https://learn.microsoft.com/en-us/windows/win32/inputmsg/pen-mask-constants (updated 2025-03-11) ;
  `winuser.h` of the Windows SDK 10.0.26100.0, lines 6318-6412 and 6508
- Read: 2026-12-21
- Licence: quoted for review (Microsoft Learn; Windows SDK header)
- Commit: n/a

**Sequences.** The InjectTouchInput page gives them for touch; no page gives them for pen:
- INRANGE|UPDATE "Touch hover starts or moves"; INRANGE|INCONTACT|DOWN "Touch contact down";
  INRANGE|INCONTACT|UPDATE "Touch contact moves"; INRANGE|UP "Touch contact up and transition to hover";
  UPDATE alone "Touch hover ends"; UP alone "Touch ends".
- "All touch injection sequences end with either UPDATE or UP."
- On UP, ptPixelLocation "should be the same as the value of the previous touch injection frame with
  POINTER_FLAG_UPDATE", or the call fails with ERROR_INVALID_PARAMETER and all contacts are cancelled.
- "For press and hold gestures, multiple frames must be sent to ensure input is not cancelled." No time is given.
- "All active contacts are cancelled when a WM_DISPLAYCHANGE is received."

**Time stamps.** With neither dwTime nor PerformanceCount set, the call stamps the frame itself. With both set, it fails.

**Values** (`winuser.h`): POINTER_FLAG_ INRANGE 0x2, INCONTACT 0x4, DOWN 0x10000, UPDATE 0x20000, UP 0x40000.
PEN_FLAG_ BARREL 0x1 "The barrel button is pressed", INVERTED 0x2 "The pen is inverted", ERASER 0x4 "The eraser button
is pressed". PEN_MASK_ PRESSURE 0x1, ROTATION 0x2, TILT_X 0x4, TILT_Y 0x8: the matching field "is valid".

**Not stated:** the sequences for a pen; when ERASER is set rather than INVERTED; how soon a still contact is cancelled.
