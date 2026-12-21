- URL: https://developer.apple.com/tutorials/data/documentation/uikit/uitouch.json and the same path pattern for
  uitouch/force, maximumpossibleforce, altitudeangle, azimuthangle(in:), estimatedproperties,
  estimatedpropertiesexpectingupdates, estimationupdateindex, timestamp; uiresponder/touchesestimatedpropertiesupdated(_:);
  uievent/coalescedtouches(for:), uievent/predictedtouches(for:); uihovergesturerecognizer, uihovergesturerecognizer/zoffset;
  uipencilinteraction, uipencilinteraction/squeeze; applepencil/handling-squeezes-from-apple-pencil
- Read: 2026-12-21
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

- `force` (iPadOS 9.0): "a value of 1.0 represents the force of an average touch"; Pencil force is "measured along the
  axis of the pencil". `maximumPossibleForce`: "The maximum possible force for a touch." No numeric bounds stated.
- `altitudeAngle` (9.1): "The altitude (in radians) of the stylus"; 0 is "parallel to the surface", Pi/2
  "perpendicular to the surface".
- `azimuthAngle(in:)` (9.1): "the azimuth angle (in radians)"; zero when the cap end points along the view's positive x
  axis, increasing "in a clockwise direction around the tip".
- `estimatedProperties` / `estimatedPropertiesExpectingUpdates` (9.1): when the latter is empty "no more updates are
  expected". `estimationUpdateIndex`: "An index number that lets you correlate an updated touch with the original
  touch." Updates arrive in `UIResponder.touchesEstimatedPropertiesUpdated(_:)`. Altitude and azimuth may also stay
  estimated.
- `timestamp`: "The time when the touch occurred or when it was last mutated", "in seconds since system startup".
- `UIEvent.coalescedTouches(for:)` (9.0): all touches merged into the main touch, in report order; some devices gather
  "up to 240 Hz". `predictedTouches(for:)` (9.0): "the system's estimation"; discard on the next event.
- `UIHoverGestureRecognizer.zOffset` (iPadOS 16.1): "the normalized distance between the screen and a hovering pointing
  device"; 1 at maximum distance, approaching 0 near the screen; "0 for devices that don't support zOffset".
- `UIPencilInteraction` (12.1): double tap and squeeze. `UIPencilInteraction.Squeeze` (17.5). "Only Apple Pencil Pro
  supports squeeze interactions." Hover needs "a supported model of Apple Pencil" (models not listed).
