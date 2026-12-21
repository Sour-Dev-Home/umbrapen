- URL: https://github.com/excalidraw/excalidraw/blob/9743fa54f920249a594305c9306e8204b6dbeaf7/packages/excalidraw/components/App.tsx
- Read: 2026-12-21
- Licence: MIT (excalidraw); quoted for review
- Commit: 9743fa54f920249a594305c9306e8204b6dbeaf7

```
App.tsx:7802   if (!this.state.penDetected && event.pointerType === "pen") {
App.tsx:8384   const simulatePressure = event.pressure === 0.5;
App.tsx:9461   const pressures = newElement.simulatePressure
App.tsx:9463     : [...newElement.pressures, event.pressure];
```
`grep -c "tiltX|tiltY"` on App.tsx = 0 (tilt not read there; only that file searched).
Control: the same grep for `\.pressure` hit lines above, so the zero-hit for tilt is meaningful for this file only.

CoderPad uses Excalidraw (see interview-whiteboards.md).
