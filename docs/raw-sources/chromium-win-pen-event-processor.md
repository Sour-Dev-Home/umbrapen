- URL: https://raw.githubusercontent.com/chromium/chromium/main/ui/views/win/pen_event_processor.cc
- Read: 2026-12-21
- Licence: quoted for review (BSD-3-Clause per Chromium; short excerpts)
- Commit: a95ef459ca0a907c9350154249d2d7f710bf52ed (latest commit touching this path on the chromium/chromium GitHub mirror; file read from `main`)

Lines (as fetched, `sed -n`):

```
 33: PenEventProcessor::PenEventProcessor(...)
 43:     const POINTER_PEN_INFO& pointer_pen_info,
 51:   ui::EventPointerType input_type = ui::EventPointerType::kPen;
 54:   if (pointer_pen_info.penFlags & PEN_FLAG_ERASER) {
 66:   // convert pressure into a float [0, 1]. The range of the pressure is
 67:   // [0, 1024] as specified on MSDN.
 68:   float pressure = static_cast<float>(pointer_pen_info.pressure) / 1024;
 71:   int rotation_angle = static_cast<int>(pointer_pen_info.rotation);
 72:   int tilt_x = pointer_pen_info.tiltX;
 73:   int tilt_y = pointer_pen_info.tiltY;
 77:       pressure, rotation_angle, tilt_x, tilt_y, /* tangential_pressure */ 0.0f);
 82:   // If the flag is disabled, we send mouse events for all pen inputs.
 83:   if (!direct_manipulation_enabled_) {
 84:     return GenerateMouseEvent(message, pointer_id, pointer_pen_info.pointerInfo,
```

Note: `GenerateEvent` consumes `POINTER_PEN_INFO` (the WM_POINTER pen structure that InjectSyntheticPointerInput's PT_PEN also fills). tangentialPressure is hard-coded 0.
