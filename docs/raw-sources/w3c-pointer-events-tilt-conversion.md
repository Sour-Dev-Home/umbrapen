- URL: https://www.w3.org/TR/pointerevents3/#converting-between-tiltx-tilty-and-altitudeangle-azimuthangle
  (Pointer Events Level 3, W3C Recommendation, 30 June 2026, section 4.1.5)
- Read: 2026-12-21
- Licence: restated for review (W3C Document License)
- Commit: n/a

User agents "MUST use the following algorithm". `spherical2tilt(altitudeAngle, azimuthAngle)`, restated:
- **Altitude 0** (the pen lies flat): tiltX is +90° when the pen points right, -90° left, and 0 when it points exactly
  up or down. tiltY is +90° toward the user, -90° away, and 0 when it points exactly left or right. In between, both
  are ±90°.
- **Otherwise:** `tiltX = atan(cos(azimuth) / tan(altitude))`, `tiltY = atan(sin(azimuth) / tan(altitude))`, in degrees.
- The integer results "SHOULD" be rounded by the rules of Math.round (halves go up).
