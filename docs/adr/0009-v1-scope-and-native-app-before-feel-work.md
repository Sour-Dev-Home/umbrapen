# 0009. v1 maps the pen absolutely without a hover aid, and the native app comes before the feel work

- Status: **Accepted** (2026-12-21, by the maintainer, grilling round 1)
- Deciders: the maintainer
- Amends: [0001](0001-csharp-agent-swift-app-typescript-page.md) (the Safari page served milestones 1 to 3) and
  [0003](0003-contracts-first.md) (native recovered full-rate samples only in milestone 5)

## Context

- **Test device:** an iPad Air (3rd generation, 2019) on iPadOS 26.7.5 with an Apple Pencil (1st generation), the
  Pencil that Apple's compatibility page lists for it (https://support.apple.com/en-us/108937, read 2026-12-21).
- **It has no hover:** the model isn't in Apple's list of iPads with Pencil hover (https://www.apple.com/apple-pencil/,
  read 2026-12-21).
- **iPadOS 27 doesn't list it** (https://www.apple.com/os/ipados/, read 2026-12-21).
- **Pressure and tilt from this Pencil:** `[NEEDS VERIFICATION: measure in milestone 1]`. No Apple page read says so.
- **Safari over plain http on the LAN gives no coalesced events** (`web-pointer-webrtc-crypto.md`), so feel work there
  would tune on reduced data.

Excerpts of the Apple pages: `docs/raw-sources/apple-pencil-compatibility-and-hover.md`.

## Decision

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Order | **Safari page for milestones 1 and 2 only; the native app moves ahead of milestone 3** | Safari through milestone 3; native from the start | Swift and xtool arrive sooner | — |
| Minimum iPadOS | **26.7.5's major version (26)** | 27 only: the test device can't run it | APIs new in 27, unless guarded | The test device changes |
| Aiming | **Absolute mapping with no hover aid** in v1 | Light touch as hover (loses the lightest pressure); a finger that moves the cursor; a still picture of the PC screen; webcam tracking | The last correction before the tip lands | The target test below shows misses that don't shrink. First candidate: the still picture, once the channel is encrypted |
| Real hover | **Stays in the protocol** for iPads that have it | Removing it | It can't be tested on the maintainer's device; say so in the README | A tester has a hover iPad |
| Finger touches | **Ignored**, which also rejects the palm. Changed by [0013](0013-undo-and-redo-by-finger-taps.md): two- and three-finger taps undo and redo; and by [0014](0014-tools-on-the-ipad.md): one finger or two move Umbrapen's own view | Gestures | Two-finger undo, pan and zoom | Users ask |
| Screen mapping | **A monitor picker, aspect lock, and a drawing area:** a rectangle inside the monitor, at least a quarter of its width and height, set in the PC's window (changed 2026-12-22, by the maintainer, who asked for it). Built of the aspect lock: one scale both ways, so a circle stays a circle, and resizing the area keeps its proportions; there is no switch for it. The picker isn't built: the main monitor is used. Changed by [0014](0014-tools-on-the-ipad.md): **on 2026-12-23 the maintainer dropped the drawing area,** and the iPad's view moves over the whole monitor | Custom regions, until 2026-12-22 | No message can set the area, a paired iPad's pen can't set it directly in this window (its clicks are ignored within 2 s of pen input, within the limits of threat 28), and there is no area across two monitors | Users ask for either |
| Filling the iPad | **Replaced on the same day by [0014](0014-tools-on-the-ipad.md), "The view: any part of the screen":** each session starts that way, without a button. Before: **a button, "Fill the iPad"** (2026-12-23, approved by the maintainer): the largest area in the middle of the monitor with the shape of the surface that the connected iPad reported, so that nothing on the iPad is left empty. It is an ordinary area after that: it doesn't change when the iPad is turned or another one connects. The iPad's report gives only the shape, and nothing changes until the button on the PC is pressed. A shape so long that a side would be under a quarter gets a quarter, and keeps some empty strips | Guessing 4:3; an area that follows the iPad by itself | Parts of the monitor at two edges can't be reached or seen | Turning the iPad during work is common |
| Wintab | **Dropped**, only on demand (`docs/reference/target-apps.md`) | A Wintab DLL | Apps that read only Wintab | A target app needs it |
| Pen-display mode | **Decided after milestone 3's latency numbers.** Changed by [0016](0016-live-mirroring.md): decided earlier, live mirroring of one monitor | Deciding now | — | Milestone 3 closes |
| .NET | **10 (LTS), SDK 10.0.405** in `global.json`, roll-forward off. Support ends 2028-11-14 (`dotnet/core` `releases-index.json`, read 2026-12-21) | 11: standard-term support only | Newer features | 2028, or a security fix |

**Also in v1:** reconnect after sleep without pairing again, a left-handed layout, VoiceOver labels, strings ready for
translation (English only), and an "Export diagnostics" button instead of telemetry.

**Note, 2026-12-23:** the left-handed layout is covered by dragging the bar to the other edge, by the maintainer's
decision ([0014](0014-tools-on-the-ipad.md), "The bar").

**Direction:** a portfolio piece first. About 5 artists are interviewed before any paid-release work, and that decides
whether it becomes a product.

**Schedule:** fixed review dates, flexible scope. First review: 2027-01-18.

## The target test (milestone 1)

A page on the PC shows dots; the user taps where they expect each one, and it records the miss distance. Run it on day
one and again after one and two weeks. The results go in `docs/learning-log.md`, and whether the misses shrink enough
decides if an aiming aid is built. It checks one person, so it is evidence for the maintainer's use, not for everyone's.

## Consequences

- Hover code ships without a test on a real device until someone with a newer iPad tries it.
- The transport for the native app is needed by milestone 3, not milestone 5. That belongs to the transport ADR.
