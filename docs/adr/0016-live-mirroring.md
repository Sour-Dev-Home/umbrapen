# 0016. Live mirroring: the iPad shows the monitor it draws on

- Status: **Accepted** (2026-12-22, by the maintainer): the first table and the first six rows of "Chosen". The rest is the
  implementation's, corrected after the security review of the same day. **Steps 0 to 5 are built, and since
  2026-12-29 they are in a release too, without the made-up pictures and the figures (below). The capture of step 4 was run by the maintainer once on 2026-12-23, who reports that mirroring works; the steps by
  hand have no other answer yet:** see "Built so far"
- Deciders: the maintainer
- **Changed on the same day, by the maintainer:** the pen can type on Windows' touch keyboard, so mirroring got the
  limits that remote control has in the native app, see "The pen can type"
- Changes: [0009](0009-v1-scope-and-native-app-before-feel-work.md),
  [0011](0011-security-model-noise-pairing-and-limits.md), [0014](0014-tools-on-the-ipad.md) and
  [0015](0015-remote-control.md), see the end. It keeps the setups and the view of 0014
- **Amended on 2026-12-23, decided by the maintainer: a yes now always covers the whole main monitor.** The drawing area
  is gone (0014, "The view: any part of the screen"), the view can move to any part of the monitor, and the pen can click
  anywhere on it. The question says so each time. Nothing beyond that one monitor shows. The agreement, the sign, the
  limits and the ends are as before. Where the tables below say "drawing area" or "agreed area", it is the whole monitor;
  what they say of a smaller one is the history of steps 3 and 4
- **Amended on 2026-12-23 again, decided by the maintainer: other limits,** because the first ones were too restrictive in
  use. No fixed end; 10 minutes without a touch pause it, for an hour at most (10 minutes since 2026-12-29, below); a lost connection may come back within a
  minute. See "States". Remote control isn't built, and its planned limits (0015) stay. **Reviewed for security on
  2026-12-23,** changed after it, and the changes reviewed the same day: nothing critical or important. **Since then,
  decided by the maintainer the same day:** a hidden page counts as "Away" ("States"). Open: a changed page, and a copied
  key after a real drop, both under "States"; what is left of the steps by hand after
  [2026-12-30](../release-listener-plan.md#what-step-20-showed)
- **Amended on 2026-12-25, decided by the maintainer: the sign is kept out of captures,** the iPad's pictures and screen
  sharing alike. See the note under "Chosen"
- **Amended on 2026-12-28, decided by the maintainer: the sign gives way.** The mouse can move it along the top or the bottom
  edge, and after a few seconds only its icon and "Stop" are left. See the second note under "Chosen"
- **Added on 2026-12-25, decided by the maintainer: the first release for other people has mirroring** ([0020](0020-what-a-release-listens-for.md)).
  **Since 2026-12-29 a release holds the agreement, the limits, the ends, the capture and the making of pictures, and the button,
  the question and the sign, without any start option.** It chooses the parts to read as a development build does, so "Memory" holds for both. **Since the same day it has `/mirror` too** (step 16 of the plan, reviewed on that day), so after a yes the iPad gets the pictures. "Debug builds only, behind a start option" under "Security" was for
  the Safari page, which a release doesn't have. What this record still demands before that is in
  [`release-listener-plan.md`](../release-listener-plan.md), part 3
- **Amended on 2026-12-25, decided by the maintainer, built on 2026-12-29: mirroring ends 10 minutes after the pause, not 60,** so 20
  minutes after the last touch at the latest, in every build and for everybody. This replaces the hour in "Chosen", "States" and the question's words
  below, and the "70 minutes". On the same day: Umbrapen's window is kept out of captures from just before the mirroring question until mirroring is over, besides the code and
  "Allow", in every build, which replaces the decision of 2026-12-23 ("Our own windows"); and the first release may go out without step 7 (lower quality), unless
  the pen's network time (p95) on weak Wi-Fi rises by over 5 ms. **Changed on 2026-12-30, by the maintainer:** that isn't measured before the first release
- **Proposed on 2026-12-26: [0023](0023-pictures-in-tiles.md), pictures in tiles,** which would carry out "Format, next" and step 9. Until it
  is accepted, this record counts as it stands. Its step 3 is built, since 2026-12-29 in a release's code too: only a client that says it takes tiles gets them, so far the maintainer's test builds of
the app. No release is given to anyone before the checks by hand of its step 4. One
  more figure came with it, for such a client only: what was sent, whole or in tiles, and how large (0023, "Step 3 as built")
- Facts: [capture](../raw-sources/ms-screen-capture-apis.md),
  [encoders and crash reports](../raw-sources/ms-video-encoders-and-crash-dumps.md),
  [Safari and noble](../raw-sources/safari-video-decoder-canvas-and-noble-speed.md),
  [visible windows and captures](../raw-sources/ms-window-visibility.md),
  [duplication and copies](../raw-sources/ms-desktop-duplication-and-direct3d-copies.md)

**Mirroring turns the pen into nearly full control.** Without a picture, a thief with the iPad draws blind. With one, they
read the screen and hit every button. So it gets its own agreement on the PC, a time limit and a sign, like
[0015](0015-remote-control.md).

## Decided by the maintainer (2026-12-22)

| Decision | Chosen | Rejected | Revisit when |
|---|---|---|---|
| What it is | **The same picture as one monitor, live** | An extra screen: it needs a display driver ("no kernel drivers, ever") | — |
| When | **Off until switched on,** with a clear sign on the PC; only for a paired iPad; encrypted; never saved; stopped at once by the pause shortcut; nothing sent while the PC is locked | Always on | — |
| Safari page | **Only for the maintainer's own tests at home,** never in a public version | Safari for everyone | The native app exists |
| Feel | **Instant ink:** the iPad draws a thin line at once, which fades when the real one arrives. A switch between mirror and plain tablet | Waiting for the real line | — |
| Weak Wi-Fi | **Picture quality drops first; the pen always goes first** | Equal shares | — |
| Measuring | **Timings of every stage, per picture, from the first version** | — | — |

## What was measured (2026-12-22)

iPad Air 3, iPadOS 26.7.5, Safari 26.6.4, home Wi-Fi, plain http, made-up pictures compressed ahead (JPEG, quality 75),
no encryption. The rule agreed before: go on at about 100 ms or less, and only if it feels good. It looked smooth.

| | 1080p, 60/s | 720p, 60/s | 1080p, 30/s |
|---|---|---|---|
| PC sends to drawn on the canvas, median / p95 | 24.1 / 29.0 ms (worst 62.4) | 18.4 / 21.6 ms | — |
| PC screen lit to iPad screen lit, on film (8.3 ms steps), median / p95 | **61 / 81 ms** | 65 / 83 ms | 81 / 96 ms |
| Size of a picture | 336 KB, about 160 Mbit/s | 286 KB | — |

594 of 600 pictures were shown (1080p, 60/s); decoding took 11 ms (median). The PC's own display delay isn't included.
WebRTC inside the page took 34 ms before any network, so it isn't pursued. **Not measured:** capture, live compression,
encryption at this rate, battery, heat. (Pencil to line in Krita, without mirroring, was read by eye from
six strokes on film later that day: about 50 ms, see the [backlog](../grilling-backlog.md).)

## Chosen

The maintainer decided the first six rows, and approved the reviewer's rule below. The others follow from them.

| Question | Chosen | Rejected | What we give up | Revisit when |
|---|---|---|---|---|
| Agreement | **On the PC, every time** | Remembering it | A trip to the PC for each start | The native app exists |
| How long (2026-12-23) | **No fixed end while the iPad is touched. After 10 minutes without a touch it pauses; a touch within the next hour (10 minutes since 2026-12-29) goes on without a question; after that it ends** | 30 minutes at most and 2 minutes without touch, the limits until then: too restrictive in use | **A limit on a thief who keeps touching:** whoever holds the iPad, or changes the page, can keep it on until somebody at the PC ends it. For 20 minutes after the last touch (70 until 2026-12-29), whoever takes the iPad gets the picture back with one | The native app exists, or remote control is built |
| A lost connection (2026-12-23) | **The same iPad may come back within a minute, without a question** | Ending it, the rule until then; a longer time | For that minute, whoever has the iPad's key gets the pictures | The native app shows how often that happens |
| With remote control | **Never both in the Safari page.** In the native app both, each with its own agreement | One agreement for both | Remote control by sight in the page | **Before both are built in the native app:** the maintainer confirms this again, knowing that the pen can type |
| The sign | **It shows in quiet mode too.** Since 2026-12-25 it is kept out of every capture (note below) | Until then: hiding it from screen sharing, which would mislead the people watching | The people watching a screen share or a recording no longer see it | — |
| Capture | **Desktop Duplication** | Windows.Graphics.Capture; GDI copies (no list of changes) | Windows' own yellow border as a sign; PCs with two graphics cards may fail | It fails on a real PC: then Windows.Graphics.Capture |
| Format, first version | **JPEG on the processor,** by the encoder that WPF already has, whole pictures, only when something changed | H.264 now: conversion, key frames and more code before anything is proven | Data: about 160 Mbit/s when all of the screen moves | Step 9 |
| Format, next | **JPEG of the changed rectangle,** then H.264 only if it is still too slow | H.264 second | Some work twice | Step 9's figures |
| Connection | **A second WebSocket with its own keys,** read in a worker | One connection for both | A second connection to guard | The native app, which needs its own choice (ADR 0010) |
| Falling behind | **At most 2 pictures on their way.** No older one waits, because none is captured | A longer queue | Pictures a second on slow Wi-Fi | — |
| Picture and pen | **Each picture says which part of the monitor it shows; each pen frame says which view it was drawn on** | Assuming both sides agree | 1 byte a frame | — |
| Instant ink | **It fades when a picture changed at the place of the line after the pen was injected,** or after 500 ms | A fixed time | It can fade too early when only the cursor changed there | Seen on film |

**The sign is in no picture (2026-12-25, decided by the maintainer).** This reverses "isn't hidden from screen sharing".
The reason: the sign covered part of the picture on the iPad. Windows can't keep a window out of the iPad's pictures
only, just out of every capture (`WDA_EXCLUDEFROMCAPTURE`,
[visible windows and captures](../raw-sources/ms-window-visibility.md)). **The cost:** people in a call, a recording or
an interview no longer see the sign, nor is it in screenshots, so the person at the PC has to say that an iPad sees the
screen, and the question asks for that. On the monitor the sign is as before, with its Stop button. If Windows refuses,
mirroring goes on and the sign is in the pictures: it holds no secret. Microsoft gives "no guarantee", and doesn't say
whether Desktop Duplication is covered; on the maintainer's PC the sign wasn't on the iPad (2026-12-30). Also: whoever holds the
iPad doesn't see the sign but what lies behind it, which the person at the PC doesn't see, and a click of the pen at its place still
reaches it, "Stop" included (tried on that day). That only ends their own view.

**The sign gives way (2026-12-28, decided by the maintainer).** The reason: in the middle of the top edge it covered browser
tabs. As built, since 2026-12-29 in a release too:
- **The mouse drags it** along the main monitor, and let go it goes to the nearer of the top and the bottom edge, above a
  taskbar that always shows there. One that hides itself takes nothing off the room that Windows leaves for windows
  `[NEEDS VERIFICATION]`, so at the bottom the sign lies over it when it slides in: a known cost, and the sign can be
  dragged to the top or aside. The place is kept in `sign.json` in Umbrapen's folder, as the edge and a share of the free
  width, so it is inside on every monitor. A file that can't be used means the middle of the top edge. Windows' own distance tells a
  drag from a click. **A pen or a finger can't move it,** because whoever holds the iPad must not push it aside: the mark that
  Windows gives the mouse messages of a pen or a finger ([source](../raw-sources/ms-mouse-messages-of-pen-and-touch.md)), what
  WPF says, and any input of the iPad's pen in the last 2 s each refuse it, and end a drag that is under way. Whether Windows
  marks the messages of the pen that Umbrapen injects is `[NEEDS VERIFICATION]`; the 2 s hold without it. "Stop" works with
  all of them, as before.
- **Without a mouse** the sign can't be moved, and "Stop" can't be reached with Tab, because the sign never takes the focus:
  Ctrl+Alt+P is the keyboard's way.
- **After 5 s it shrinks to the icon and "Stop",** both numbers the implementation's. It opens while the pointer is on it and
  for 1 s after, and for 5 s when its words change, and each new sign starts open. It never disappears. The small form has the
  words as its accessible name. "Stop" stands at the end that doesn't move when the size changes, so it stays
  under a pointer that is on it: the right end in the right half of the monitor, the left end in the left half.
- **The iPad's pen doesn't open the small sign** (since 2026-12-30); it only keeps an open one open. The reason: on that day a tap of
  the Pencil on the small "Stop" at the right end did nothing, and only the second one stopped the picture. The pen hovers right
  before it touches, and the hover opened the sign. WPF keeps the pointer's place inside the window
  ([`MouseDevice.cs:121`][wpf-mouse]), so when the left edge moved, it took the pen to be beside "Stop". It sends a pen's press
  there without a new place ([`PlayBackCachedDownInputReport`][wpf-pen]). A mouse isn't affected: it is on the sign before the click.
  Shown by a test with WPF's own handling of the same reports, and by hand on 2026-12-30, on main `0da1960` with the app's Build 11: one
  tap of the Pencil on "Stop" stopped the picture. While the iPad's pen is in use, and for 2 s
  after, pointing at the small sign with the mouse doesn't open it either; "Stop" and Ctrl+Alt+P always work.
  **Known, and rare:** a tap can still miss when the sign opens under the pen: when the pen rests on "Stop" for 2 s and sends
  nothing, or when new words come between the hover and the touch. The next tap stops the picture.
- **The size changes at once,** in the same step as the place. Only the way to the edge is eased, for 0.2 s, and not when
  Windows' animations are off.
- **The cost:** after 5 s nothing on the monitor says in words that an iPad sees it, only the icon does.

### States (2026-12-23)

The maintainer decided the times and the ends; how it works is the implementation's (`MirrorAgreement`, which also holds
every limit as a named value). **The PC decides and measures everything,** with a clock that also counts sleep. The iPad
only shows the state.

| State | On the PC | On the iPad | What leaves it |
|---|---|---|---|
| Running | The sign: "iPad sees this screen." | The pictures | 10 minutes without a touch: paused. The connection is lost, or the page is hidden: away |
| Paused | "Picture paused. A touch on the iPad shows this screen again." (until 2026-12-29 only "Paused.", which the window says when the pen is off) **Nothing is captured:** the capture is closed, its buffers are cleared | Dark: "Paused. Touch the screen to go on." The last picture is wiped, not only covered. "Stop mirroring" stays | A touch: running. 10 minutes (an hour until 2026-12-29): ended. The connection is lost, or the page is hidden: away |
| Away | "iPad lost. It sees this screen again if it is back within a minute." During a pause: "iPad lost while paused. If it is back within a minute, a touch on it shows this screen again." Nothing is captured, and the pen is held | What the page says of a lost connection, no picture; or the page is hidden | The same iPad has taken a new offer: running or paused. A minute without an answer to a picture or to "paused": ended |
| Ended | No sign | The page is a plain tablet | Only a new question |

- **The sign doesn't say less than what happens,** but for one moment, named below. As soon as the iPad has taken the offer, a picture may go out, so from
  then on the sign says "sees" or "Picture paused", although the minute runs on until the first answer. Nothing is captured before
  the window has put "iPad sees this screen." on the sign: after a pause or a loss the sender asks for that at once,
  and waits for it. A window that doesn't answer keeps the capture closed, and after 3 s it ends the mirroring.
  **The moment:** when the window writes "iPad lost" just as the iPad takes the offer, one picture can leave under those
  words. The sender's next turn closes the capture and has them corrected.
- **A touch that gets no picture:** 3 s after it, or after a new connection, the pictures' connection counts as lost
  and is offered again. The pen stays off until the iPad has shown a picture, and without one it ends after the
  minute. The first picture that Windows gives after the capture opens is always sent, also when Windows names no
  change for it. That it holds the whole screen then is `[NEEDS VERIFICATION]`, by hand on a still screen.

- **Ended at once in every state:** "Stop" on the PC, Ctrl+Alt+P, a lock or a lock state that can't be read, sleep and
  waking, another user, an administrator prompt, removing the iPad, "Add iPad", quitting, another main monitor or a
  change of it, the session of another iPad, and a sign that is gone. While the iPad is connected also "Stop mirroring" there.
- **A touch** is a finger or the Pencil that goes down on the drawing surface or the bar. What rests, hovers or slides
  isn't, and nor are "Stop mirroring", a connection, or an answer.
- **The touch that ends a pause does nothing else.** Until the iPad has shown a picture made after it, the PC drops pen
  input, taps, buttons and moves of the view, and the rest of a stroke that began in the dark. The page keeps such
  contacts for itself too. A stroke that began before the page went dark counts, however late it arrives: the PC compares
  its time with the moment the page said that the picture was gone.
- **Coming back** needs a new handshake with the same iPad's key, and gets new picture keys. The yes is bound to that iPad,
  that monitor and that size, is only in memory, and ends when the program quits. **Reconnecting again and again
  stretches nothing:** the minute ends only when the iPad has answered a picture or "paused", and only a touch
  starts the 10 minutes and the hour again. After pictures were shown again, the next loss has its own minute.
- **A second session with the same key** stops the pictures, and the PC asks the first one with a ping whether it is still
  there. An answer within a second means that two devices have the key: it ends. Without one, the pictures are offered to
  the new session, so an iPad that is back before the PC missed it waits that second. A third session during it ends it
  too. **What this doesn't stop:** someone with a copied key who also keeps the iPad's answer from arriving, or who
  comes within the minute after a real drop, gets the pictures without a question.
- **A hidden page counts as away** (decided by the maintainer, 2026-12-23; until then it ended mirroring): the iPad is
  locked for a moment, or another app is in front. The page wipes the picture at once and closes the pictures' connection,
  so the PC captures nothing. When it shows again within the minute, it goes on by itself, running or paused as before.
  - It is the same minute and the same rules, with no timer of its own. **Every end above still counts meanwhile.** A page
    that is hidden before it ever showed a picture ends it, as a drop does.
  - A hidden page takes no offer. It keeps the newest one in memory for when it shows again. One that runs out after its
    10 s is wiped, at the latest when the page shows again, and followed by the next. It neither ends the minute nor
    stretches it.
  - **What we give up:** the PC can't tell a page that was closed from a hidden one, so the minute runs for both. For up to
    a minute, whoever has the iPad, or its key, gets the pictures back without a question.
  - **A lock of over a minute ends it, also during a pause, and so does Auto-Lock,** which still darkens the iPad. To reach
    the pause, set Auto-Lock to longer than 10 minutes (Settings, Display & Brightness).
  - `[NEEDS VERIFICATION]`, by hand: whether Safari's picture in the app switcher can still show the last one, and whether
    Safari stops the page before the connection is closed. Then the PC notices after 3 s without an answer, and until then
    at most 2 pictures are on their way and the sign says "sees".
  - **The native app does the same, but drops the pen's connection too,** because it runs nothing while it is hidden. It sends
    no goodbye then, or mirroring would end. In every other case it says goodbye when the user leaves, also when the pen's
    connection was lost over 65 s ago and no new offer came. **One exception:** after "Stop" on the PC it leaves without a
    goodbye too, because the pen session isn't told of that stop. The PC then notices after 3 s of silence. A stop that the
    PC may not have heard goes out again after the next connection to that PC, as on the page, but not once the app was
    closed. **Leaving while that PC can't hear a goodbye,** as during a loss, counts as such a stop. A goodbye that was sent
    and got lost isn't repeated, and a stop for a pairing that is gone is never sent: the PC's minute is the limit then.
  - [`connection-states.md`](../reference/connection-states.md) shows the native core's states in one page.
- **While the iPad is away, the pen is held** until the iPad has shown a picture again, or mirroring has ended: the user can't
  see where it would land. This is for every lost connection, because the PC can't tell a hidden page from a lost one.
  **Decided by the maintainer on 2026-12-23.** The price: when the picture doesn't come back, the pen does nothing for about
  a minute, unless the user stops the mirroring.
  Before 2026-12-23 the pen drew on, after a drop and when only the pictures' connection was lost. It is held from the
  moment the PC sees the pictures' connection closed. What the page draws by itself meanwhile goes with the next picture.
  - "Stop mirroring" on the iPad stays for up to 65 s after the picture went, by the page's clock, unless the PC said
    goodbye: it ends the mirroring and frees the pen. That is the PC's minute, and 5 s because the PC can notice a loss
    about 3 s late.
  - **Known gap:** an answer that is being read in the very moment the PC notices the loss can undo "away". The pen is then
    free without a picture, and the minute starts only when the next offer has failed, up to 10 s later.
- **The protocol changed** because the page couldn't know: a still screen's keep-alive looks like a pause, and one
  finger's touch sent nothing (`spec-v0.md`, "paused" and `MirrorSignal`).
- **What "no touch" protects against:** an iPad that is forgotten or put away. **Not a changed page:** it can make touches
  up, keep the last picture and stay on until someone at the PC ends it. The PC can't tell.

### Capture: why Desktop Duplication

| | Desktop Duplication | Windows.Graphics.Capture |
|---|---|---|
| From our program (not elevated, not packaged) | Yes; at most 4 programs at a time by default | `CreateForMonitor`; its page names no capability or consent |
| Border | None named `[NEEDS VERIFICATION]` | Yellow, by Windows. Removing it needs consent and a capability in a package manifest, which we don't have |
| Changed areas | **Yes,** and Windows collects them while we are busy | No page found in its reference |
| Mouse pointer | Separate, or already in the picture | On or off |
| Protected windows | Blacked out, and it says so. Windows that exclude themselves: `[NEEDS VERIFICATION]` | The same, `[NEEDS VERIFICATION]` |
| Lock, administrator prompt | **Fails closed:** `ACCESS_LOST` when the desktop switches; "only an application that runs at LOCAL_SYSTEM can access the secure desktop" | Not stated |
| Thread | Its own, waiting at most 100 ms at a time, because a wait can't be cancelled | Windows' worker thread |

- **`ACCESS_LOST` stops the pictures at once.** Mirroring goes on only when the agent **positively knows** that the cause was
  a change of mode, a full-screen program or an administrator prompt, and the monitor's place, size and rotation are the
  same. **When unsure, it ends.** Which signs prove each cause is `[NEEDS VERIFICATION]`; until a test in step 4 shows one,
  every `ACCESS_LOST` ends it.
- **The lock message** (threat 30) always ends it. How soon either comes is `[NEEDS VERIFICATION]`.
- **An administrator prompt may show on the normal desktop,** by a Windows setting (ADR 0015) `[NEEDS VERIFICATION]`. Then
  there is no `ACCESS_LOST`, and the iPad sees the prompt.
- **Administrator windows are probably visible** `[NEEDS VERIFICATION]`: the iPad then sees more than the pen can touch.
- The first version shows the mouse pointer only where Windows draws it into the picture, and refuses rotated monitors.

### Format and encryption

- `crypto.subtle` is missing over http, so the page decrypts with noble. Its own figure is 541 MiB a second **on an Apple
  M5.** This iPad must reach about 20 MB a second just to keep up, and more to add no delay `[NEEDS VERIFICATION]`. **Step 2
  measures it before any screen is captured.**
- That WPF's JPEG encoder works off the window's thread, at 60 pictures a second, is `[NEEDS VERIFICATION]`: step 4.
- JPEG pictures don't depend on each other, so any one can be dropped. H.264 pictures build on the ones before.
- Safari showed `VideoDecoder` over http, against MDN. WebKit's interface file doesn't limit it to secure contexts, which
  fits. It was never used, so nothing may depend on it before a test decodes something.
- Drawing changes a small part of the screen, so the changed rectangle should cut data, decryption and decoding together.
  It comes second because a missed area stays wrong: moved areas count as changed, and a whole picture goes every 2 s.

### Two connections, and the pen first

| Part | How |
|---|---|
| Why not one | A picture ahead of a `Ping` delays it, and the agent judges the age of pen frames by those pings (`SessionLink`). And at 1,200 bytes a message, one picture is about 290 messages |
| Keys | For each start the agent makes two random 256-bit keys, one per direction, and sends them inside the pen session, as it does a device key. So counters start at 0 without repeating a nonce, and no new cryptography is needed |
| Packets | A new kind, `SealedPicture`, of at most 1 MB. **The kind, the mirroring's number and the counter are associated data.** TCP keeps the order, so each counter must be exactly the next one; anything else closes the connection. All that the iPad sends stays within 1,200 bytes |
| Own parts | A channel class and a queue of 2 for pictures only. `SecureChannel` (a window of 64, 1,200 bytes) and `PenSocket`'s queue of 64 stay as they are |
| Opening | Path `/mirror`, with the checks of `/pen`, and since 2026-12-29 only for the address that the pen session's last valid packet came from: everybody else gets the 404 of a path that never existed. **Only a packet that decrypts with the new key spends the offer,** once, within 10 s; anything else closes just the connection it came on. Only the iPad whose pen session is open is offered keys |
| Back-pressure | The iPad answers each picture with `PictureShown`. With 2 unanswered, the agent doesn't capture, and Windows collects the changes. When answers slow down, or the pen's transport time rises, it lowers quality, then size, then pictures a second |
| A still screen | The agent sends a sealed keep-alive every second, and the iPad answers it. **3 s with something unanswered are a lost connection.** While paused, "paused" takes the keep-alive's place. The listener's own limit is 10 s (`ListenerLimits.IdleTimeout`). A keep-alive never counts as touch |
| Locks | The mirror's lock covers only three things: checking "not ended and within the limits", sealing, and handing over to the queue. **Never capture or compression.** None of these holds the server's lock |
| Ending | **Mark mirroring as ended, lift the pen, abort the socket, in this order, and the last also when the lift throws.** The mark is a flag that is set without waiting for any lock, so it can't delay the lift. If the lift hasn't returned after 100 ms, another thread aborts the socket. Ending never waits for a capture: a picture still being made fails the check, and its buffer is cleared by the thread that made it. One that passed the check just before the mark may still be sealed. The queue is closed and dropped, so a late handover is refused and cleared. **Up to 2 pictures from before may still arrive,** that one included |

### The picture and the pen stay together

- **The user agrees to one whole monitor** (until 2026-12-23: to one drawing area on it). The pen can't be anywhere else,
  and nothing from another monitor ever leaves the PC. **Another monitor, or another size, place or rotation of it, ends
  mirroring.**
- **Moving the view doesn't end it,** with one finger or two, because the view stays on the agreed monitor. It can show any
  part of it, never more. A smaller view gets sharper.
- The page puts each picture where it belongs in the current view, so an old picture during a move is blurry,
  never in the wrong place. It uses the calculation of `AreaMapper`, checked with shared test vectors.
- **A view has a number.** A pen frame with another number than the agent's is dropped. That matters on UDP, where a frame
  can overtake the change. A new surface or area also gets a new number, and raises the pen.
- **Changes on the PC:** new scaling alone changes nothing, since all is in pixels. A new resolution, rotation or place, or
  a removed monitor, ends mirroring.

### Instant ink

**In the iPad app only, not on the page** (decided by the maintainer on 2026-12-24), so that it isn't built twice. In this
section "the page" means the app. The same goes for a sharp picture when the screen rests, which has no design yet.

- The agent keeps the last 64 injected samples with place and time. A picture carries the client time of the newest one
  whose place lies in an area that changed after its injection. The page fades the line up to there, in about 100 ms.
- It is drawn above the picture, thinner, and only for the tip: not for the eraser, the side button or the bar.
- It also appears when the pen clicks a menu, and is gone after 500 ms. A switch turns it off.

### The other 37 ms

61 ms on film less 24 ms to the canvas leaves **at least 37 ms between "drawn" and the iPad's light.** Change one thing at
a time, film it the same way, and keep it only if the median falls by 8 ms or more: drawing at once instead of in
`requestAnimationFrame`; decoding and drawing in the worker (`OffscreenCanvas`); `desynchronized` (listed for a 2D canvas
in Safari 15); a canvas no larger than the picture. **One evening, then stop:** the rest belongs to the native app.

## Security

**What an altered page sees.** Whoever changes the page on its way (ADR 0011) gets **everything in the picture, readable,
for as long as mirroring is on,** and can send it anywhere. **They can also use the pen with sight, and so type:** keeping
remote control off in the page makes that slower, it doesn't prevent it. Nobody would notice, and what was seen can't be taken back.
Encryption doesn't help, and nor do the page's headers, which they can change too. So: Debug builds only, behind a start
option, a warning in the question, and **never together with remote control.** Since 2026-12-23 no time limit helps
against such a page, because it can make touches up: the sign on the PC and whoever sees it are what ends it.

**What is on the monitor.** The agent can't tell a password, a notification or a private window from a drawing. A program
may keep its own windows out; the others show. The question says so. The picture also shows window titles, which ADR 0014
keeps out of messages. The size and rhythm of the packets tell a listener on the Wi-Fi when something changes: accepted.

**The question on the PC,** with every rule of ADR 0015's question:

> **Show the main monitor on "iPad"?** Whoever holds that iPad can see the whole screen, whatever part of it the iPad
> shows now: messages, notifications, passwords you make visible. In a call or a recording, people don't see the sign that
> an iPad is watching. Tell them. That is all of the main monitor, 1920 × 1080 pixels. No other monitor is shown. **With the pen they can click anywhere on this screen, control this PC and type on it.** It has
> no time limit while the iPad is touched. It pauses after 10 minutes without a touch on the iPad. A touch within the next
> hour goes on without asking you, and so does the same iPad after up to a minute without a connection. Ctrl+Alt+P ends it
> at once. **What was seen, done or installed by then stays.**
> [Cancel] [Show the monitor]

Since 2026-12-24 the title is "Show the main monitor?" and the iPad's name stands whole in a box of its own below it.
Inside the title, a long name pushed the warnings out of a small window. For the same reason the bold sentence about the
pen comes second, right after what the pictures show: "With the pen, whoever holds that iPad can click anywhere on this
screen, control this PC and type on it."

With the Safari page it also says: "This test page isn't protected against someone who tampers with your
network. They could see everything and control this PC too."

**Since 2026-12-25 it is shorter,** with the look of [ADR 0014](0014-tools-on-the-ipad.md), and every fact is still in it. On 2026-12-29
the maintainer approved these words, which say nothing twice:

> **Show your screen on this iPad?**
> It calls itself: **iPad**
> **Whoever holds it sees your main monitor live: other programs, messages, and passwords wherever they can be read. They
> can also control this PC, click and type.** *(From the source of the pictures. Made-up ones say so instead, and what the pen can do.)*
> Ctrl+Alt+P stops it at once. It pauses after 10 minutes without a touch. For 10 more minutes *(since
> 2026-12-29; an hour before)*, a touch on the iPad starts it again without asking you.
> In a call or a recording, people don't see the sign that an iPad is watching. Tell them.
> Windows is asked to keep Umbrapen's own window out, but promises nothing.
> *(In a development build alone, the sentence about the test page.)*
> **More about this:** That is all of the main monitor, 1920 × 1080 pixels. No other monitor is shown. The iPad can see the
> whole of it, whatever part it shows now: messages, notifications, passwords you make visible. It has no time limit while
> the iPad is touched. The same iPad also goes on without asking you after up to a minute without a connection. **What was
> seen, done or installed by then stays.**
> [Cancel] [Show my screen]

"More about this" opens in its place, and is closed again for each question. The name has a bold line of its own, under
"It calls itself:", so that it doesn't read as Umbrapen's words. Since 2026-12-29 it takes two lines at most and then ends in "…", here and
in the question of pairing: the device chooses its own name, so a long one mustn't push a warning out of view. A screen
reader still hears all of it. What the iPad sees and what the pen can do come right after it, in one text. With large text the window opens taller for
this question, as far as the screen goes, until that text is in view. Where the screen has too little room for that,
"Show my screen" stays grey until the end of that text was in view once, and the window says "Scroll down to read the warning
first." The pairing question's "Allow" waits in the same way (both since 2026-12-29). The number that tells two iPads with one
name apart, "(2)", stands beside the name as a text of its own: it is never cut off, and no name can imitate it. The source's own text and the one about the test page never need a click.

| Risk | Rule |
|---|---|
| **The pairing code or "Allow" on the mirrored screen:** someone who sees the code could pair | "Add iPad" ends mirroring first, and the code is made only after the connection is cut. **While remote control is on, "Add iPad" is off** (ADR 0015), with or without mirroring: the user stops remote control first. Umbrapen's windows with a code or a question are also kept out of captures (`WDA_EXCLUDEFROMCAPTURE`; "no guarantee", so never the only protection). Mirroring can't start while a code still works or a pairing is under way |
| **A stolen iPad sees and draws** | Removing it, pausing or locking the PC ends both, and the thief can't start mirroring again. Until then they have what the pen can do **with sight.** **A thief who keeps touching keeps it alive, without an end,** and one who takes an iPad that is paused, or away for under a minute, gets the picture back without a question (accepted by the maintainer, 2026-12-23). Afterwards the user must treat the PC as ADR 0011 says for a theft |
| **With remote control** | Each question names the other when it is on. In the page never both: together they are a full remote desktop for whoever altered the page. The pen with a picture already comes close |
| **What ends it** | Pause, "Stop" on either side, a lock, sleep, another user, a goodbye, a pairing, the time limits, an unexplained `ACCESS_LOST`, and a change of monitor or area as above. A lost connection or 3 s without an answer only start the minute of "States". The iPad can't start it; its touches keep it on and end a pause |
| **Quiet mode and interviews** | The sign: "iPad sees this screen. Stop (Ctrl+Alt+P)", at the edge of the monitor, never taking the focus. Since 2026-12-25 no screen share or recording shows it ("Chosen"): the person at the PC has to say it. The monitor may show other people, and an interview may forbid a second screen: a help text has to say so ([written on 2026-12-29](../showing-your-screen.md); the maintainer hasn't approved its words yet) |
| **Memory and disk** | Pictures live in a few reused buffers, cleared at the end, and never in a file, a log or an error. The agent asks Windows to leave the heap out of crash reports (`WER_FAULT_REPORTING_FLAG_NOHEAP`). Whether that covers the memory of .NET, the encoder and Direct3D is `[NEEDS VERIFICATION]`. Accepted: Windows' page file, hibernation, and dumps the user switched on |
| **The iPad** | The page clears the canvas when it is hidden, stopped or cut off; whether iPadOS keeps a picture of it for the app switcher is `[NEEDS VERIFICATION]`. A screenshot can't be prevented |
| **What the iPad may ask for** | Stop, lower quality, and the view. Not a start, a monitor, a size, or more time. At most 1920 pixels on the longer side, 1 MB and 60 pictures a second, one mirroring at a time |

### The pen can type (tried by hand, 2026-12-22)

On the maintainer's PC (Windows 11), with the iPad's pen and Notepad (backlog, item 29):
- **The touch keyboard, opened from the taskbar, takes the pen: letters appeared.**
- The older On-Screen Keyboard (Win+Ctrl+O) did nothing and showed a busy pointer. Whether Windows blocked the pen or the
  taps missed the keys wasn't checked, so **nothing may rely on it being blocked.**

So whoever sees the screen can type with the pen alone, without remote control's agreement. **The maintainer then chose
shorter limits for mirroring:** 30 minutes at most, 2 minutes without touch, and a question that says the iPad can
control the PC and type. Rejected: blocking the pen over that keyboard. The pen would still press buttons and menus, and
perhaps write by hand into text boxes (`[NEEDS VERIFICATION]`).

**On 2026-12-23 the maintainer gave up those two limits,** see "States". The pen can still type, so while mirroring is on,
whoever holds the iPad controls the PC for as long as they touch it.

## The build, in order

Each is one pull request with its own security review; stop where the last column says.

| # | Step | Test | Stop when |
|---|---|---|---|
| 0 | Threat 30: a lock, **sleep and a change of user** stop the pen. (Threat 28, the pen in our own window, is fixed; its rule must cover the new question and buttons in step 3) | As in its row, for each of the three | It isn't done |
| 1 | `spec-v0.md`: `SealedPicture`, the offer, `PictureShown`, the view number; both codecs | Vectors; altered, repeated, skipped and oversized packets are refused | — |
| 2 | `/mirror` with **made-up pictures,** in Debug builds only and **behind the start option;** timings of each stage (capture, copy, compress, seal, send, open, decode, draw), in memory, and since 2026-12-26 in the file that the user saves by hand ("More figures") | Slow reader: never more than 2 on their way; the pen still draws. **A release build has no `/mirror`** (until 2026-12-29). A still screen stays on; 3 s unanswered end it. By hand on the iPad | Opening a picture takes over 4 ms (median), or the pen's transport p95 rises by over 5 ms: then smaller pictures or the changed rectangle first |
| 3 | The question, the sign, every end, the time limits, **clearing the buffers, the crash-report flag,** still with made-up pictures | Each end cuts the connection, also when the lift throws or hangs, or a capture hangs; no picture passes the check after the mark; buffers are empty; the pen can't start it. **Before step 4, from the review of step 2:** nothing on the window's thread waits for the server's lock while pictures run (today "Add iPad", "Cancel", "Back", closing the window and "Allow" do, and a hung pen call would then also hold up Ctrl+Alt+P and the lock and sleep messages), or those messages are handled on another thread; the sender stops by itself when the ticks stop; forgetting the iPad while a pen call hangs is tested with the real `PenInput` | Any end leaves a picture going |
| 4 | **Capture of the real screen, cut to the drawing area. It needs the maintainer's explicit OK on the day** | With a fake capture: lock, each cause of `ACCESS_LOST` and an unknown one, removed monitor, another monitor or area; no pixel from outside the area. By hand: lock (optional, never to be asked of the maintainer; threat 30 has the accepted risk), administrator prompt, our own windows (both fine on 2026-12-30) | Anything is sent while locked, or a code is visible; over 100 ms on film (**missed on 2026-12-30 for changes of the whole screen,** typically about 117 ms, and accepted by the maintainer for the first release on that day) |
| 5 | The view: zoom, placing, numbers | Vectors for corners; a frame with an old number moves nothing | The picture and the tip differ by more than 1 pixel of the monitor in the vectors |
| 6 | Instant ink, in the app only ([plan](../native-app-plan.md), step 15) | Fades for a change at the line, not elsewhere; gone after 500 ms | It feels worse than without |
| 7 | Lower quality on weak Wi-Fi | A made-up slow link: quality, size, then rate | The pen's p95 still rises by over 5 ms. **Near the router the step isn't needed:** with the picture the p95 didn't rise on 2026-12-30 (6.7 ms without it, 5.9 with it). Weak Wi-Fi isn't measured |
| 8 | The iPad's 37 ms, one evening | Film | — |
| 9 | The changed rectangle; then decide on H.264 and the native app | Random changes and dropped pictures: no changed area is missing on the page | — |

### Built so far

**Step 2, tried on 2026-12-22,** made-up pictures, 2,866 of them. On the PC (p50 / p95): make 0.2 / 0.2 ms, compress
6.8 / 8.3, seal 0.4 / 0.4, send 0.7 / 1.0, answered 34.4 / 40.9; 47.4 pictures a second. The maintainer found it smooth.
"Open ms" on the iPad wasn't read, and the pen's transport wasn't compared with a run without pictures, so **neither of
the two limits is checked yet.**

**Step 3, still with made-up pictures and behind the start option. Tried by hand in part** (`agent/README.md`):

| Part | As built |
|---|---|
| The question | A page of Umbrapen's window, opened from there or from the tray menu; the window comes to the front. The text above, and a sentence that the source of the pictures gives about itself (now: that they are made up); a source without one doesn't compile. **It names the monitor's size too,** in pixels, and that no other monitor shows, because a yes agrees to just that. "Show my screen" is grey for 2 s after the question appears or comes back to the front. **After pen input it isn't grey:** a click within 2 s of it is refused, and the page says to put the pen down. Cancel has the focus. No answer in a minute is a no, and so is whatever would end mirroring |
| The pen | Lifted before the question opens, and away until the answer. It can't open or accept the question; it can cancel, and stop. **What this doesn't stop** (as in ADR 0015): a program that the pen started earlier and that now clicks "Show my screen". It already runs as the user, and can see the screen without us |
| The sign | "iPad sees this screen.", since 2026-12-23 other words while it is paused or the iPad is away ("States"), and the button "Stop (Ctrl+Alt+P)", in the middle of the main monitor's top edge, or since 2026-12-28 where the user put it, and small after 5 s ("Chosen"), on top, without taking the focus. Visible in screen sharing until 2026-12-25; since then kept out of every capture ("Chosen"). It is placed again whenever it is drawn, when a resolution, a scaling or a monitor changes, and four times a second. **A sign that isn't where it says ends mirroring:** see below |
| The order | A yes shows the sign, and **the iPad is offered nothing before WPF says that the sign was drawn** (`ContentRendered`) **and Windows finds nothing wrong with it.** The server then asks everything once more: the question, the session, the monitor and area, a stop or a pause meanwhile. If that takes over a second, nothing starts. The sign stays until the connection is cut. It stayed visible after Win+D, on another virtual desktop and over a full-screen video (tried by the maintainer on 2026-12-22, one monitor). **Not guaranteed:** that the user can see it, because another window that is also on top can cover it |
| The agreement | **One whole monitor, as it was when the question opened** (`MirrorScope`): its name in Windows, its place, size and rotation. A yes is worth nothing if they changed since. Mirroring ends when any of these changes. The view of step 5 is no part of it. It is looked at ten times a second, at once when Windows says that a monitor changed, and before each picture is sent (step 4). New scaling alone changes nothing. **It doesn't start** on a rotated monitor. **After another resolution it starts again without a restart** (since 2026-12-30): the pen follows the monitor ([0014](0014-tools-on-the-ipad.md), "The view"), and always after mirroring has ended. An open question ends with it too, and a yes to it is worth nothing. In the moment before the pen has followed, nothing can be shown |
| When the monitor ended it (2026-12-30) | The event log says "the monitor changed" (46), whoever noticed it first: the tick, Windows' message, the look before a picture, the look at the sign or a lost picture. The last two end the pictures first and look for the reason after that. The window says what helps now, by how the monitor is when the notice appears: that the iPad no longer shows the screen and that it can be chosen again; on a rotated monitor, to turn it back; when the iPad never showed a picture, to try again in a moment. **Only when Windows shows another monitor or a change.** When it doesn't say how the monitor is, the pictures end just as fast, for the reason that holds then: after a sleep or a stall of the ticks that one, on a locked PC or at an administrator prompt the lock, for a lost picture or a sign that is gone those, and otherwise "Windows took the picture away" (53) with that notice. The words are proposed, not yet approved by the maintainer. While the iPad is away nothing is said, as for the other ends on the PC. **Not noticed:** a change there and back between two looks, unless a picture is lost by it; then the monitor is again the agreed one |
| Only from the area | Each picture says which part of the monitor it shows. One that reaches outside the agreed area isn't sent and ends mirroring. This trusts the source's own word; the capture of step 4 is cut on the graphics card, before the agent can read a pixel |
| A lost picture | The source reports a loss with its reason, or "unknown" (`PictureLoss`). **Every one ends mirroring,** and the window says why. Tested with a fake source only |
| Our own windows | **Since 2026-12-29, in every build:** Umbrapen's window is kept out of captures (`WDA_EXCLUDEFROMCAPTURE`) from just before the mirroring question until mirroring is over, also while paused or away. **If Windows refuses, mirroring doesn't start.** Until then it was with the start option, for as long as the window existed. The confirmation of "Remove" is a message box of Windows, which can't be kept out that way, so opening it ends the pictures. **For the user:** in that time the window is missing from every screenshot, recording and screen sharing too, not only from mirroring. Otherwise it is left out only while a pairing code or the "Allow" question shows (the maintainer's decision, 2026-12-23; ADR 0011). The tray menu, tooltips and notifications are not kept out; none shows a code or a question. The sign is kept out since 2026-12-25 ("Chosen"), and a refusal for it stops nothing |
| Stop on the iPad | A button "Stop mirroring" on the page, also while paused or away. There is none to start. Since 2026-12-23 the page also tells the PC, because a closed connection alone could be a lost one. If the page isn't connected just then, it tells it as soon as it is, before it takes an offer |
| Ink on the iPad | The page's own lines are cleared when the first picture comes and when the pictures end. Nothing is sent to the PC. Old ink goes when the pictures come (tried by the maintainer on 2026-12-22, iPad Air 3). **While pictures show, the page draws no strokes of its own:** on 2026-12-23, with the real screen (Safari, iPad Air 3), the maintainer reported that the page's strokes and the real ones overlap, and asked for an option to hide the page's. A switch there, "Show my strokes", turns them on and off at once, also in a stroke: off takes away what was drawn, on shows only what comes next. The choice lasts while the page is open; nothing is stored. It takes a finger while the Pencil touches, unlike the bar, and needs the contact to go down and lift on it. **Instant ink (step 6) later replaces this** |
| The limits | Counted on the PC, see "States". A touch is a fresh message of the page that a finger or the Pencil went down, or a fresh pen frame in which the Pencil goes down, that the agent followed and that Windows took, also when it is too light to draw ([ADR 0017](0017-adjustable-pressure-curve.md)): no hovering, no Undo or Redo (`ToolEvent`) by itself, no keep-alive, and no Pencil left lying on the glass. **After a pause the capture is opened anew,** which the tests do only with a made-up source: with the real screen it is a step by hand |
| Without the shortcut | If another program has Ctrl+Alt+P, mirroring doesn't start |
| Memory | The agent's own picture buffers are cleared at the end. After a crash of the agent nobody waits for that: the clearing has begun, or can't begin when the thread that failed holds its lock, and the process ends itself, so they may go back to Windows uncleared. Waiting would keep a pen that may be down for longer. **WPF's encoder makes copies that nobody can clear:** of the made-up pictures the pixels too, of the screen's (step 4) pieces of the JPEG and whatever it keeps for itself. If Windows refuses the crash-report flag, mirroring stays off |

**The conditions from the review of step 2:**
- **The messages have their own thread:** Ctrl+Alt+P, a lock and a sleep no longer wait for the window's thread. The key
  ends the pictures there, without the server's lock. Pressed before the offer, it makes the yes worthless.
- **The window:** "Add iPad" ends the pictures before it waits for the lock. "Cancel", "Back" and closing the window don't
  wait for it while pictures run. "Allow" does, but no pictures run while a pairing is open. "Pause" and "Remove" end the
  pictures first and then still wait.
- **The sender stops by itself** when no tick came for a second, also while a slow reader holds up a send.
- **Forgetting the iPad while a pen call hangs,** with the real `PenInput`: the pen then counts as in use, so the removal
  is refused with "Press Pause", but the pictures end at once.

**The look at the sign,** four times a second and after each placing on a change of display
([what Windows says](../raw-sources/ms-window-visibility.md)):

| What Windows says | Then |
|---|---|
| Hidden, minimised, not wholly on the main monitor, or no answer | It ends at once. The regular look comes before the sign is placed again, so what it finds isn't put right first. Two things may put a sign back on the monitor before a look sees that it was off it: a step of its own (a drag, the way to the edge, another size or other words), and a change of scaling, resolution or taskbar. Neither shows a hidden or minimised sign again |
| Not among the windows on top, or kept off the screen by Windows (cloaked) | It ends when that lasts half a second, because both might pass by themselves. Meanwhile the sign is put on top again |
| On the main monitor, but not where Umbrapen put it last, or not as large as it was there (since 2026-12-28) | The same: it is put back, and mirroring ends when that doesn't help for half a second |
| Nothing, because nobody looked for 3 s: Umbrapen's window hangs | It ends, by the server's clock and the sender's own |

- **While it is dragged, on its way or changes its size** (since 2026-12-28) the looks go on, with nothing left out. Each step
  is one call that Windows has carried out when it returns, on the same thread that looks, and is noted as the place where
  the sign should be. So a look never falls between two, and needs no time in which it doesn't count. Only after a change
  of scaling, resolution or taskbar is the sign put in its place right before the next look, because Windows may have made it
  larger than its room. The small sign is narrower than the least width that Windows has for some windows (107 against 136
  pixels, measured without scaling on 2026-12-28). Windows doesn't hold the sign's window to it, and a test checks that the
  size is the one asked for.
- **What it can't find:** another window on top of the sign. Windows says "visible" even for a window that is wholly
  covered. The sign goes back above other windows four times a second, which helps against most, but not against a program
  that does the same, nor against Windows' own surfaces that lie above all programs `[NEEDS VERIFICATION: which do]`.
  Looking for covering windows was rejected: overlays that nobody can see (of a graphics driver, a chat program) would
  end mirroring all the time. It also can't find a screen that is off, or a user who looks elsewhere. Nor does it look
  for a sign that another program running as the user has made transparent, cut to a shape or shrunk to a few pixels:
  such a program can see the screen without us. Since 2026-12-25 it also can't find that somebody looks at this PC through
  a capture, where the sign is missing: Remote Desktop, wireless screens and some USB display adapters may be
  such cases `[NEEDS VERIFICATION]`. The Magnifier isn't: the sign shows when the enlarged part contains it (tried on
  2026-12-30, in one way of using it).
- **Where it might misfire** `[NEEDS VERIFICATION: by hand, steps in agent/README.md]`: Win+D, another virtual desktop and a
  full-screen video left the sign visible, but that was tried **before** this check existed. A sign that is seen should
  pass it. The doubtful one is a change of virtual desktop during which Windows cloaks it for over half a second. The notice says
  which fault it was.
- **Where the agreement might misfire:** a full-screen game that changes the resolution ends mirroring. That is the
  rule, not a mistake.

**Step 4, the capture, built on 2026-12-23.** It has a start option of its own, `--mirror-screen`; with
`--mirror-test` beside it the pictures are made up. **No test makes a capture call:** tests use a made-up
monitor in the memory of Windows' software device, which has no screen, and a guard fails if one names the real calls (`scripts/guards/check_capture.py`). The first
capture needs the maintainer's OK on the day (steps in `agent/README.md`).

**First real capture, 2026-12-23:** the maintainer saw the real drawing area on the iPad and reports that mirroring works,
and that the page's strokes and the real ones overlap ("Ink on the iPad" above). The other steps of the list have no answer yet, so the table and the open points below stand as written before it.

| Part | As built |
|---|---|
| The calls | `DuplicatedMonitor`, the only place that reads the screen: finds the output, starts Desktop Duplication, takes and gives back pictures. No package: each call goes to its place in the interface's table, counted in the headers of the Windows SDK. **Compiled only.** The Direct3D calls that copy and read (`GraphicsDevice`) did run, on the software device |
| The monitor | The output must have the agreed monitor's name, place and size, and not be rotated (`OutputPlace`). Windows counts an output's place from the main monitor, the agreement from the corner of all monitors, so that corner is taken off. None that fits: it doesn't start |
| The cut | **The graphics card copies only the agreed area** out of Windows' picture into a texture of just that size, which is the only one the agent reads. A picture of another size or format than the agreed monitor's isn't read. Tested on made-up pixels: none from around the area is in the buffer, in what the encoder gets or in the JPEG |
| The size | An area of more than 1920 pixels on its longer side is made smaller on the processor, by the average of the pixels that each new one covers |
| Nothing changed | The thread waits up to 100 ms for Windows. A mouse that only moved, or a change **outside the agreed area,** sends nothing: the new pixels are compared with the last ones. So the rhythm of the packets doesn't tell about the rest of the monitor either. Such a look counts for the 60 a second too, so a change in the area up to 17 ms after one waits for the next |
| The last look | Before each picture is sealed: the monitor, its mode, place and rotation, the area, and that the PC isn't locked. That closes the 100 ms between two ticks. It takes 0.1 ms |
| Loss | **Every result but "yes" and "nothing new in 100 ms" ends it,** `ACCESS_LOST` and a removed or reset graphics card included, and the reason is "unknown": no error proves its cause. One reason is known: Windows didn't start the capture. Nothing is opened a second time |
| Protected content | **The pictures go on** (the maintainer's decision of 2026-12-23). Windows can say that protected content "was already blacked", a flag meant for telling the viewer ([source](../raw-sources/ms-desktop-duplication-and-direct3d-copies.md)): what it protects isn't in the picture. The first build ended mirroring there. On that day this happened in the first use of the real screen, and the only visible window on the PC that was kept out of captures was Umbrapen's own. So the flag probably comes whenever our window is open; what else sets it isn't known |
| Memory | The whole monitor's picture stays with Windows and is given back as soon as the copy of the area is finished and before it is read, though Microsoft advises to keep it until the next one. The copy is cleared as soon as it was read. The pixels, the JPEG and the packets are in memory that is used again for each picture and never moves; all of it is cleared at the end. **While a wait for the screen hangs, another thread clears them.** A hang in asking what changed, copying, compressing or closing can't be helped that way: the memory is in use. Windows is asked what changed before the copy is made, so the copy is empty then. **Since step 1 of [ADR 0023](0023-pictures-in-tiles.md)** a second copy of the agreed area stays on the graphics card after a picture that was read only in part, until all of it is read: for up to about 2 s, or about 5 when the iPad stops reading in the middle of a packet. It is overwritten then and at each end, **only by the thread that waits for the screen,** as soon as its wait returns. A wait normally lasts 15 ms at most. While one hangs, that copy stays on the card until it returns or the program ends, and the other thread clears only our own memory. **That promises less than before step 1. Accepted by the maintainer on 2026-12-27** |
| The mouse pointer | Left out, except where Windows draws it into the picture, as chosen above |
| A picture too large for a packet | Compressed again at quality 50, then 25, instead of 75. Made-up noise fits |
| Speed | On the maintainer's PC with made-up pixels and the software device, median: 1920 × 1080 copy 1.0 ms, compress 4.4; 2560 × 1440 copy and make smaller 6.9, compress 5.2; 3840 × 2160 9.7 and 11.2, **so 4K can't reach 60 a second.** A real graphics card's copy isn't measured. `Umbrapen.Core` is now optimised in Debug builds too, without which the second took 61 ms |

**Not verified before the first capture** `[NEEDS VERIFICATION]`:
- Whether anything arrives: the places in the tables, the name of the output, and whether the first picture is the whole
  desktop and not black. On a still screen, nothing may come before something moves.
- Whether Desktop Duplication respects `WDA_EXCLUDEFROMCAPTURE`: our window mustn't show, also while it asks. Now that
  protected content no longer ends mirroring, the step by hand in `agent/README.md` is the only proof of it.
  On 2026-12-30 it wasn't on the iPad, with a release and the app.
- What `ACCESS_LOST` looks like for a lock, an administrator prompt, a change of mode and a full-screen program, and how soon it comes.
  On 2026-12-30 an administrator prompt and another resolution each ended the picture. After another resolution the window asked for a
  restart before it showed the screen again, unless the first one was back. Fixed since, on the same day ("The agreement" above), and
  tried by hand: on main `0da1960` with the app's Build 11, the pen drew in the right place after another resolution and the
  screen was shown again, without a restart. It was logged as "monitor changed" (46).
- Whether WPF's encoder keeps up at 60 a second on its thread with real pictures. On 2026-12-30 it was 51 while moving.
- The time from the PC's light to the iPad's, on film, for small changes such as strokes. For changes of the whole screen it was typically about
  117 ms on 2026-12-30, 75 to about 185 ([all figures](../release-listener-plan.md#what-was-measured)).
- That WPF keeps a bitmap's memory in one place for as long as the bitmap lives: the tests rely on it and pass, no page is cited.

**Step 5, the view, built on 2026-12-23.** The gesture and the PC's rules are in
[0014](0014-tools-on-the-ipad.md), "The view: any part of the screen", the messages in `spec-v0.md` §5, "The view".
Tested with made-up pixels, fingers and a made-up browser. **Confirmed by the maintainer by hand on 2026-12-23,** on the
iPad with the real screen: pinch to zoom; their own strokes no longer show twice; and Umbrapen's window can't be read on
the iPad, as asked for below "Not verified". The view over the whole monitor and one finger came after that and weren't
tried.

| Part | As built |
|---|---|
| Picture and tip | `views.json` holds the corners of the view and of an older picture. The pen's calculation in C# and the page's placing both agree with it to under one pixel of the monitor |
| A frame of another view | Dropped, also one without a number. The watchdog lifts a pen that this would leave down |
| Pictures of the view | The graphics card still copies the whole agreed area, never more. **The agent now keeps that area in full size** for as long as mirroring runs, so that a moved view has its picture at once on a still screen. It is cleared with the other buffers. The view is cut out of it, and made smaller only if it is over 1920 pixels, so a smaller view is sharper |
| What is sent | The view is looked at every 15 ms, and a new one gets a picture even if nothing moved. A change on the screen outside the view makes no picture of the view, but a new backdrop (below) |
| The page | It moves the last picture under the fingers without a transition, and cuts off what lies outside the view. A part that the last picture doesn't hold shows the backdrop until the next one, as after zooming out |
| Speed | The copy of the area in full size is one more per picture; its time isn't measured |

**More figures, 2026-12-26,** in development builds only, to see whether the source, the PC or the Wi-Fi is slow. Not
tried with the real screen yet.

| Part | As built |
|---|---|
| New | The gaps between pictures; the wait from Windows' last change to the start of making; how many of the screen's frames a picture stands for; why there was no picture yet, where a run of the same reason counts once; the size of the pictures; how much of the monitor Windows reports as changed; how much of a picture changed, in tiles; the answer to a keep-alive that went alone |
| Not to be compared | "Pictures a second while moving" with the older "Pictures a second", such as the 21.8 of 2026-12-26: that one counted gaps up to 1 s, this one only up to 100 ms. Make now includes the counting of tiles and the two calls below; for comparing two builds, see the paragraph after this table |
| What is kept | How many pictures fell into each step (0.1 ms, 1 KB, 0.1 %), and of each line the longest one, rounded up to a step. No place, and nothing of what the screen shows. Durations and counts appear from the first picture on, so one can be a single picture's. Two lines wait for 20 answers: "Answered" and "Tiles answered". **Sizes and shares appear only from 20 pictures on,** because those of one picture would tell how large one change was. That makes it hard, not impossible: who looks twice, with one picture in between, can still learn something about that one, most of all while there are few. The areas that Windows reports, and the marks of the tiles that changed, are cleared as soon as they are added up, and what is known about the last picture goes with the capture |
| The saved file | **It holds these figures too, no longer only the delay table:** times, sizes of pictures, shares and counts, as the page shows them, so the rule of 20 holds there too. The user saves it by hand; nothing is sent. The file's name gives the date and the time of day of saving, to the second. **Decided by the maintainer on 2026-12-27: yes.** They were told that whoever has the file can tell from it roughly how much happened on the screen, for example how much was typed |
| What Windows reports | Can be more than changed. Microsoft: "the dirty regions might contain unmodified pixels" when Windows had to merge them ([source](../raw-sources/ms-desktop-duplication-and-direct3d-copies.md)); the figures don't tell when it did. An area that moved and changed counts twice |
| What truly changed | **In tiles, for the design of sending only those** (planned as ADR 0023): the share of the squares of 64 and of 128 pixels that hold a change, against the picture before of the same view; into how many rectangles the changed small ones are joined, and what these cover; and how many pictures changed over 60 % of the small ones. A row that differs is compared and copied tile by tile, so there is no second pass. Neighbours are joined to rectangles of changed tiles only, to the right first and then down, so these cover just the changed tiles; the design doesn't say how it joins, and its limit of 32 isn't applied. Single pixels aren't counted |
| Whether Windows' lists can be trusted | With step 1 of ADR 0023: the share of the full reads that found a change which Windows hadn't named (or which we got wrong), rounded up to a whole percent so that one never vanishes. From 20 full reads on, with their number rounded to tens, because it tells roughly how often something happened. Never where, or how much |
| Cost | On the maintainer's PC with made-up pixels, medians of 200 pictures: the tiles 0.02 to 0.20 ms in three runs with .NET's tiered compilation off, and 0.10 to 0.40 at 1920 × 1080 in two runs as the program runs; the limit is 0.5. Writing down one picture 1 µs, adding up 256 areas and 256 moves 3 µs. Windows' two calls aren't measured |
| The calls | `GetFrameDirtyRects` and `GetFrameMoveRects`. A failure of either only leaves the share out. **Compiled only,** and their cost is `[NEEDS VERIFICATION]` |

**Don't compare Make between two builds by one run each.** How long making a picture smaller takes depends on how .NET
happens to compile it while the program runs. From 2560 × 1440 the same pixels took 6.0 to 7.1 ms in one path and 12.7 to
26.6 in the other, so Make can probably differ by milliseconds between two builds or two starts without a reason in our
code. With .NET's profiles off (`DOTNET_TieredPGO=0`) both paths took 8.2 to 8.5 ms. Two possible remedies,
marking the shrinker's busiest methods with `AggressiveOptimization` or turning the profiles off for the whole program, were timed with step 1 of
[ADR 0023](0023-pictures-in-tiles.md) and not taken: each cost about 1 ms, and the rewritten shrinker was steady without them.

**The backdrop, built on 2026-12-23,** because the maintainer doesn't want to see edges pop in while a finger moves the
view. Besides the pictures of the view, the PC sends a small one of **the whole agreed monitor,** which the page keeps
behind the sharp one. **Agreed by the maintainer on 2026-12-23, in the session:** while mirroring, the iPad gets the less
sharp picture of the whole main monitor. Tested with made-up pixels and a made-up browser; not seen on an iPad yet.

| Part | As built |
|---|---|
| Rejected | A margin around the view: a picture is at most 1920 pixels wide, so it would be less sharp all the time |
| The picture | At most 960 pixels on its longer side, JPEG quality 60. No new message: its header says the whole monitor and view 0, "made for no view". A view of the whole monitor needs none |
| When | The first right after the first picture of the view. A newer one only when the screen changed, at most every half second, **when the view has nothing new and no answer is awaited.** It takes a picture's turn, so both together stay within 60 a second and 2 on their way. **What we give up:** while the view itself never rests, as with a film in it, no newer one goes, so a move can uncover an older screen for a moment |
| While the pen draws | A newer one also waits while the pen touches and for a second after Windows last heard of it, hovering included; the second is a first guess. Fingers that move the view don't count, and the first one doesn't wait. **What remains:** a backdrop that is already on its way when a stroke begins, or a first one, can hold up one sharp picture on slow Wi-Fi |
| Without a view | No picture goes while the PC doesn't know the view, which is only before the iPad has named its surface or after its session. Number 0 is a backdrop's alone |
| The pen | **Only the answer to a picture of the view gives it back** after a pause or a loss. The answer to a backdrop counts as one to a keep-alive. The page doesn't draw a backdrop before a picture |
| What a picture must pass | A backdrop passes it too: the agreed area, the last look, the sign, the pause, every end, and the clearing of its buffers. The page wipes both together |
| Old over new | **The sharp picture always lies on top.** The PC makes a backdrop from the pixels that the last picture was made from or compared with, so it is never newer than that picture. It can be older, so something that moves can show a step at the edge until the next picture |
| After the whole monitor | When a smaller view follows, the page keeps the last whole picture as the backdrop until the next one comes |
| Cost | Made-up writing on the maintainer's PC, to make smaller and compress, median: 2560 × 1440 3.9 ms, 3840 × 2160 4.9 ms, and 104 to 170 KB. A real screen isn't measured |

**What it costs in privacy.** Until then a change outside the view sent nothing, so someone who listens on the network
couldn't tell that something changed there. **That is given up:** they can now see that, and roughly when, for all of the
main monitor, though not what. The iPad also holds the whole monitor, less sharp, while only a part shows. The user
agreed to show the whole main monitor, and the question already says "the whole screen, whatever part of it the iPad
shows now", so its words stay true. Nothing of another monitor is sent, and a change there still sends nothing.

## What changes in older records

| Record | Change |
|---|---|
| 0009 | "Pen-display mode": decided now, not after milestone 3, on the figures above. "Aiming": the live picture replaces "the still picture" as the first aid. The rest of v1 stays |
| 0011 | "What it can do": also sends the picture of one monitor, for as long as "States" says. "The Safari page": a changed page then sees the screen. Consequences: so does whoever holds a stolen, unlocked iPad, until mirroring ends |
| 0014, 0015 | Quiet mode: the mirroring sign shows too. Remote control's question also says when mirroring is on |
| 0012 | Nothing: no new port, and mirroring never opens one |

## Rule 7a of the security reviewer

The maintainer approved it on 2026-12-22. Its text is in
[`security-reviewer.md`](../../.claude/agents/security-reviewer.md), whose description now also lists screen capture and
mirroring.

## Consequences

The agent gains direct calls to Direct3D, with no new package planned. Only the maintainer can use mirroring before the
native app exists.

[wpf-mouse]: https://github.com/dotnet/wpf/blob/a31f4dd281622c75464ce01118524b3f0fae2eaf/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/Input/MouseDevice.cs#L121
[wpf-pen]: https://github.com/dotnet/wpf/blob/a31f4dd281622c75464ce01118524b3f0fae2eaf/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/Input/Stylus/Wisp/WispStylusDevice.cs#L1656
