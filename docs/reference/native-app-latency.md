# Least delay in the native iPad app

Research of 2026-12-23. All pages were read on that day, and quotes are short. Nothing here has been tried on the iPad.
Paths under `apple:` belong to `https://developer.apple.com/documentation/`, those under `ms:` to
`https://learn.microsoft.com/en-us/windows/win32/`.

## Proposed order

1. **Film the page again,** the same way as in ADR 0016, as the figure to beat.
2. **The pen in the app:** `touches…` methods with coalesced and predicted touches, `UIUpdateLink` for early delivery, our own
   ink with Metal, and the present encrypted connection. Film with each option on and off.
3. **Pictures stay JPEG:** send only changed rectangles, then a sharper picture once the screen is still.
4. **Transport stays TCP** with `noDelay`, and only the latest picture counts. UDP only by the proposed limits (not
   yet decided) in [`tcp-and-udp-for-the-pen.md`](tcp-and-udp-for-the-pen.md), "What would decide it" (until 2026-12-26: "if the slowest 5% stay
   bad", which doesn't show the harm of 1% loss).
5. **Video only if JPEG fails** on bandwidth or on the slowest 5%. A cable comes last.

## The pen and its ink

| Finding | Source |
|---|---|
| UIKit calls at the screen's rate. The samples in between, "up to 240 Hz", come through `coalescedTouches(for:)`. The rate of the first Pencil on the iPad Air 3 isn't stated | `apple:uikit/getting-high-fidelity-input-with-coalesced-touches` |
| Predicted touches are guesses: "discard them upon receipt of each new touch event". So they may be drawn, never sent | `apple:uikit/minimizing-latency-with-predicted-touches` |
| Pressure, tilt and direction can come as estimates and be corrected later, "even after touch has ended". The protocol has `EstimateUpdate` for that | `apple:uikit/handling-input-from-apple-pencil`; WWDC 2019, session 221 |
| Touches can arrive in the middle of a screen update instead of at its start | `apple:uikit/uiupdatelink/wantslowlatencyeventdispatch` |
| Immediate presentation shows a picture "one frame duration sooner", so 16.7 ms at 60 Hz | `apple:uikit/uiupdatelink/wantsimmediatepresentation` |
| A gesture recogniser can delay the end of a touch, so the drawing view uses the `touches…` methods | `apple:uikit/uigesturerecognizer/delaystouchesended` |
| A Metal layer can work with 2 drawables instead of 3 | `apple:quartzcore/cametallayer/maximumdrawablecount` |
| Clear layers, blurs and views on top cost time. So ink and picture belong in one opaque layer | WWDC 2019, session 221 |
| PencilKit reports that a drawing changed. No live stream of samples was found in its documentation | `apple:pencilkit/pkcanvasviewdelegate` |

## Pictures: JPEG or video

| | JPEG, as now | Video (HEVC or H.264) |
|---|---|---|
| A lost or late picture | Any one can be dropped | Needs a new key frame or repair data |
| Thin coloured lines and text | Sharp at high quality | Softer. AMD's encoder library lists only profiles with reduced colour (`AMF_Video_Encode_HEVC_API.md`, `AMF_Video_Encode_API.md` in GPUOpen's AMF repository, MIT) |
| Bandwidth | High: about 160 Mbit/s with everything moving at full HD (ADR 0016) | Far lower, no figure found |
| New work | Little | Encoder, decoder, repair of losses |

- Windows' encoders have a low-latency setting, which "might also reduce" quality (`ms:medfound/codecapi-avlowlatencymode`).
- On the iPad, VideoToolbox decodes. `AVSampleBufferDisplayLayer` can show a picture "as soon as possible"
  (`apple:coremedia/kcmsampleattachmentkey_displayimmediately`).
- Apple lists the iPad Air 3's H.264 only up to level 4.2 (<https://support.apple.com/en-us/111939>). Whether 1920 × 1440 at
  60 a second works must be tried.
- From C#, Vortice.Windows (MIT) has the Media Foundation calls; so would a few hand-written ones, as the capture has.

## Transport

- Network framework offers WebSocket, `noDelay` and service classes (`apple:network/nwprotocoltcp/options/nodelay`,
  `apple:network/nwparameters/serviceclass-swift.property`).
- Links from device to device are off unless asked for (`apple:network/nwparameters/includepeertopeer`). They stay off.
- **Only from a forum:** AirDrop's own radio link can cause short delays on normal Wi-Fi
  (<https://developer.apple.com/forums/thread/751839>). No call to turn it off was found.
- **Only from other vendors:** a cable needs Apple's driver on Windows. A network cable with an adapter might avoid that
  `[NEEDS VERIFICATION]`.

## Comparable programs

| Program | What it publishes | Licence |
|---|---|---|
| Moonlight and Sunshine | Hardware video, repair data, new key frames on loss | GPL-3: ideas with credit, no code |
| Weylus | H.264 to a browser, input over WebSocket | AGPL-3: ideas with credit, no code |
| DualPad | Safari page, video from the graphics card | MIT |
| Astropad | Sends changed tiles; claims "often under 16 milliseconds", method not given (<https://astropad.com/liquid-technology>) | Closed |
| Duet, SuperDisplay | No details of their video found | Closed |

## Measure before deciding

- On film: pen tip to the app's ink, pen tip to Windows' ink, the PC's light to the iPad's.
- Samples per screen update with this Pencil, and how far predictions overshoot.
- Each stage of a JPEG at 1920 × 1440, and the real bandwidth while drawing and while scrolling.
- The slowest 5% and 1% over 10 minutes, with AirDrop on and off.
- Before any video code: a throwaway test of encoding on the PC, decoding on the iPad, and thin coloured lines side by side.

**No sourced milliseconds were found** for decoding on this iPad, encoding on an AMD card, `UIUpdateLink`, or UDP against TCP on
home Wi-Fi. A way to draw straight into the shown picture on iPadOS wasn't searched for thoroughly.
