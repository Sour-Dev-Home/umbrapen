# 0016. Live mirroring: the iPad shows the monitor it draws on

- Status: **Accepted** (2026-12-22, by the maintainer): the first table and the first six rows of "Chosen". The rest is the
  implementation's, corrected after the security review of the same day. **Steps 0 to 5 are built, in development builds
  only, but for the view of step 5, which works in every build. The capture of step 4 was run by the maintainer once on 2026-12-23, who reports that mirroring works; the steps by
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
| Agreement | **On the PC, every time; 30 minutes at most, 2 minutes without touch,** as for remote control in the native app. The same with the Safari page, where remote control gets only 10 | Remembering it; 2 hours and 10 minutes, chosen before the keyboard test | A trip to the PC, at least every 30 minutes | The native app exists |
| A lost connection | **It ends mirroring** | Going on by itself | The same | The native app shows how often that happens |
| With remote control | **Never both in the Safari page.** In the native app both, each with its own agreement | One agreement for both | Remote control by sight in the page | **Before both are built in the native app:** the maintainer confirms this again, knowing that the pen can type |
| The sign | **It shows in quiet mode too, and isn't hidden from screen sharing** | Hiding it, which would mislead the people watching | A clean screen in interviews | — |
| Capture | **Desktop Duplication** | Windows.Graphics.Capture; GDI copies (no list of changes) | Windows' own yellow border as a sign; PCs with two graphics cards may fail | It fails on a real PC: then Windows.Graphics.Capture |
| Format, first version | **JPEG on the processor,** by the encoder that WPF already has, whole pictures, only when something changed | H.264 now: conversion, key frames and more code before anything is proven | Data: about 160 Mbit/s when all of the screen moves | Step 9 |
| Format, next | **JPEG of the changed rectangle,** then H.264 only if it is still too slow | H.264 second | Some work twice | Step 9's figures |
| Connection | **A second WebSocket with its own keys,** read in a worker | One connection for both | A second connection to guard | The native app, which needs its own choice (ADR 0010) |
| Falling behind | **At most 2 pictures on their way.** No older one waits, because none is captured | A longer queue | Pictures a second on slow Wi-Fi | — |
| Picture and pen | **Each picture says which part of the monitor it shows; each pen frame says which view it was drawn on** | Assuming both sides agree | 1 byte a frame | — |
| Instant ink | **It fades when a picture changed at the place of the line after the pen was injected,** or after 500 ms | A fixed time | It can fade too early when only the cursor changed there | Seen on film |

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
| Own parts | A channel class and a queue of 2 for pictures only. `SecureChannel` (a window of 64, 1,200 bytes) and `PageSocket`'s queue of 64 stay as they are |
| Opening | Path `/mirror`, with the checks of `/pen`. **Only a packet that decrypts with the new key spends the offer,** once, within 10 s; anything else closes just the connection it came on. Only the iPad whose pen session is open is offered keys |
| Back-pressure | The iPad answers each picture with `PictureShown`. With 2 unanswered, the agent doesn't capture, and Windows collects the changes. When answers slow down, or the pen's transport time rises, it lowers quality, then size, then pictures a second |
| A still screen | The agent sends a sealed keep-alive every second, and the iPad answers it. **3 s with something unanswered end mirroring.** The listener's own limit is 10 s (`ListenerLimits.IdleTimeout`). A keep-alive never counts as touch |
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
option, 30 minutes at most, a warning in the question, and **never together with remote control.**

**What is on the monitor.** The agent can't tell a password, a notification or a private window from a drawing. A program
may keep its own windows out; the others show. The question says so. The picture also shows window titles, which ADR 0014
keeps out of messages. The size and rhythm of the packets tell a listener on the Wi-Fi when something changes: accepted.

**The question on the PC,** with every rule of ADR 0015's question:

> **Show the main monitor on "iPad"?** Whoever holds that iPad can see the whole screen, whatever part of it the iPad
> shows now: messages, notifications, passwords you make visible. That is all of the main monitor, 1920 × 1080 pixels. No
> other monitor is shown. **With the pen they can click anywhere on this screen, control this PC and type on it.** It ends after
> 30 minutes, after 2 minutes without the pen touching, or when you press Ctrl+Alt+P. **What was seen, done or installed
> by then stays.**
> [Cancel] [Show the monitor]

With the Safari page it also says: "This test page isn't protected against someone who tampers with your
network. They could see everything and control this PC too."

| Risk | Rule |
|---|---|
| **The pairing code or "Allow" on the mirrored screen:** someone who sees the code could pair | "Add iPad" ends mirroring first, and the code is made only after the connection is cut. **While remote control is on, "Add iPad" is off** (ADR 0015), with or without mirroring: the user stops remote control first. Umbrapen's windows with a code or a question are also kept out of captures (`WDA_EXCLUDEFROMCAPTURE`; "no guarantee", so never the only protection). Mirroring can't start while a code still works or a pairing is under way |
| **A stolen iPad sees and draws** | Removing it, pausing or locking the PC ends both, and the thief can't start mirroring again. Until then they have what the pen can do **with sight.** The 2 minutes count from the last accepted pen frame in contact, **so a thief who keeps drawing keeps it alive,** up to the 30 minutes. Afterwards the user must treat the PC as ADR 0011 says for a theft |
| **With remote control** | Each question names the other when it is on. In the page never both: together they are a full remote desktop for whoever altered the page. The pen with a picture already comes close |
| **What ends it** | Pause, "Stop" on either side, a lock, sleep, another user, the session's end, a pairing, the time limits, 3 s without an answer, an unexplained `ACCESS_LOST`, and a change of monitor or area as above. Never extended or restarted from the iPad |
| **Quiet mode and interviews** | The sign: "iPad sees this screen. Stop (Ctrl+Alt+P)", at the edge of the monitor, never taking the focus. The monitor may show other people, and an interview may forbid a second screen: the help text says so |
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

## The build, in order

Each is one pull request with its own security review; stop where the last column says.

| # | Step | Test | Stop when |
|---|---|---|---|
| 0 | Threat 30: a lock, **sleep and a change of user** stop the pen. (Threat 28, the pen in our own window, is fixed; its rule must cover the new question and buttons in step 3) | As in its row, for each of the three | It isn't done |
| 1 | `spec-v0.md`: `SealedPicture`, the offer, `PictureShown`, the view number; both codecs | Vectors; altered, repeated, skipped and oversized packets are refused | — |
| 2 | `/mirror` with **made-up pictures,** in Debug builds only and **behind the start option;** timings of each stage (capture, copy, compress, seal, send, open, decode, draw), in memory only | Slow reader: never more than 2 on their way; the pen still draws. **A release build has no `/mirror`.** A still screen stays on; 3 s unanswered end it. By hand on the iPad | Opening a picture takes over 4 ms (median), or the pen's transport p95 rises by over 5 ms: then smaller pictures or the changed rectangle first |
| 3 | The question, the sign, every end, the time limits, **clearing the buffers, the crash-report flag,** still with made-up pictures | Each end cuts the connection, also when the lift throws or hangs, or a capture hangs; no picture passes the check after the mark; buffers are empty; the pen can't start it. **Before step 4, from the review of step 2:** nothing on the window's thread waits for the server's lock while pictures run (today "Add iPad", "Cancel", "Back", closing the window and "Allow" do, and a hung pen call would then also hold up Ctrl+Alt+P and the lock and sleep messages), or those messages are handled on another thread; the sender stops by itself when the ticks stop; forgetting the iPad while a pen call hangs is tested with the real `PenInput` | Any end leaves a picture going |
| 4 | **Capture of the real screen, cut to the drawing area. It needs the maintainer's explicit OK on the day** | With a fake capture: lock, each cause of `ACCESS_LOST` and an unknown one, removed monitor, another monitor or area; no pixel from outside the area. By hand: lock, administrator prompt, our own windows | Anything is sent while locked, or a code is visible; over 100 ms on film |
| 5 | The view: zoom, placing, numbers | Vectors for corners; a frame with an old number moves nothing | The picture and the tip differ by more than 1 pixel of the monitor in the vectors |
| 6 | Instant ink | Fades for a change at the line, not elsewhere; gone after 500 ms | It feels worse than without |
| 7 | Lower quality on weak Wi-Fi | A made-up slow link: quality, size, then rate | The pen's p95 still rises by over 5 ms |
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
| The question | A page of Umbrapen's window, opened from there or from the tray menu; the window comes to the front. The text above, and a sentence that the source of the pictures gives about itself (now: that they are made up); a source without one doesn't compile. **It names the monitor's size too,** in pixels, and that no other monitor shows, because a yes agrees to just that. "Show the monitor" is grey for 2 s after the question appears or comes back to the front. **After pen input it isn't grey:** a click within 2 s of it is refused, and the page says to put the pen down. Cancel has the focus. No answer in a minute is a no, and so is whatever would end mirroring |
| The pen | Lifted before the question opens, and away until the answer. It can't open or accept the question; it can cancel, and stop. **What this doesn't stop** (as in ADR 0015): a program that the pen started earlier and that now clicks "Show the monitor". It already runs as the user, and can see the screen without us |
| The sign | "iPad sees this screen." and the button "Stop (Ctrl+Alt+P)", in the middle of the main monitor's top edge, on top, without taking the focus, visible in screen sharing. It is placed again whenever it is drawn, when a resolution, a scaling or a monitor changes, and four times a second. **A sign that isn't where it says ends mirroring:** see below |
| The order | A yes shows the sign, and **the iPad is offered nothing before WPF says that the sign was drawn** (`ContentRendered`) **and Windows finds nothing wrong with it.** The server then asks everything once more: the question, the session, the monitor and area, a stop or a pause meanwhile. If that takes over a second, nothing starts. The sign stays until the connection is cut. It stayed visible after Win+D, on another virtual desktop and over a full-screen video (tried by the maintainer on 2026-12-22, one monitor). **Not guaranteed:** that the user can see it, because another window that is also on top can cover it |
| The agreement | **One whole monitor, as it was when the question opened** (`MirrorScope`): its name in Windows, its place, size and rotation. A yes is worth nothing if they changed since. Mirroring ends when any of these changes. The view of step 5 is no part of it. It is looked at ten times a second, at once when Windows says that a monitor changed, and before each picture is sent (step 4). New scaling alone changes nothing. **It doesn't start** on a rotated monitor, or on one that changed since Umbrapen started: the pen would still draw on the old one |
| Only from the area | Each picture says which part of the monitor it shows. One that reaches outside the agreed area isn't sent and ends mirroring. This trusts the source's own word; the capture of step 4 is cut on the graphics card, before the agent can read a pixel |
| A lost picture | The source reports a loss with its reason, or "unknown" (`PictureLoss`). **Every one ends mirroring,** and the window says why. Tested with a fake source only |
| Our own windows | With the start option, Umbrapen's window is kept out of captures (`WDA_EXCLUDEFROMCAPTURE`) for as long as it exists. **If Windows refuses, mirroring doesn't start.** The confirmation of "Remove" is a message box of Windows, which can't be kept out that way, so opening it ends the pictures. **For the user:** with the start option the window is missing from every screenshot, recording and screen sharing too, not only from mirroring. Without the option, in every build, it is left out only while a pairing code or the "Allow" question shows (the maintainer's decision, 2026-12-23; ADR 0011). The sign, the tray menu, tooltips and notifications are not kept out; none shows a code or a question |
| Stop on the iPad | A button "Stop mirroring" on the page. There is none to start |
| Ink on the iPad | The page's own lines are cleared when the first picture comes and when the pictures end. Nothing is sent to the PC. Old ink goes when the pictures come (tried by the maintainer on 2026-12-22, iPad Air 3). **While pictures show, the page draws no strokes of its own:** on 2026-12-23, with the real screen (Safari, iPad Air 3), the maintainer reported that the page's strokes and the real ones overlap, and asked for an option to hide the page's. A switch there, "Show my strokes", turns them on and off at once, also in a stroke: off takes away what was drawn, on shows only what comes next. The choice lasts while the page is open; nothing is stored. It takes a finger while the Pencil touches, unlike the bar, and needs the contact to go down and lift on it. **Instant ink (step 6) later replaces this** |
| The limits | Counted on the PC. Only a fresh pen frame in which the Pencil touches, that the agent followed and that Windows took counts as touch, also when it is too light to draw ([ADR 0017](0017-adjustable-pressure-curve.md)): no hovering, no finger tap, no Undo or Redo button (`ToolEvent`), no keep-alive, and no Pencil that has rested on the glass since before the question |
| Without the shortcut | If another program has Ctrl+Alt+P, mirroring doesn't start |
| Memory | The agent's own picture buffers are cleared at the end. **WPF's encoder makes copies that nobody can clear:** of the made-up pictures the pixels too, of the screen's (step 4) pieces of the JPEG and whatever it keeps for itself. If Windows refuses the crash-report flag, mirroring stays off |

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
| Hidden, minimised, not wholly on the main monitor, or no answer | It ends at once. It isn't moved back first |
| Not among the windows on top, or kept off the screen by Windows (cloaked) | It ends when that lasts half a second, because both might pass by themselves. Meanwhile the sign is put on top again |
| Nothing, because nobody looked for 3 s: Umbrapen's window hangs | It ends, by the server's clock and the sender's own |

- **What it can't find:** another window on top of the sign. Windows says "visible" even for a window that is wholly
  covered. The sign goes back above other windows four times a second, which helps against most, but not against a program
  that does the same, nor against Windows' own surfaces that lie above all programs `[NEEDS VERIFICATION: which do]`.
  Looking for covering windows was rejected: overlays that nobody can see (of a graphics driver, a chat program) would
  end mirroring all the time. It also can't find a screen that is off, or a user who looks elsewhere. Nor does it look
  for a sign that another program running as the user has made transparent, cut to a shape or shrunk to a few pixels:
  such a program can see the screen without us.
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
| Memory | The whole monitor's picture stays with Windows and is given back as soon as the copy of the area is finished and before it is read, though Microsoft advises to keep it until the next one. The copy is cleared as soon as it was read. The pixels, the JPEG and the packets are in memory that is used again for each picture and never moves; all of it is cleared at the end. **While a wait for the screen hangs, another thread clears them.** A hang in copying, compressing or closing can't be helped that way: the memory is in use |
| The mouse pointer | Left out, except where Windows draws it into the picture, as chosen above |
| A picture too large for a packet | Compressed again at quality 50, then 25, instead of 75. Made-up noise fits |
| Speed | On the maintainer's PC with made-up pixels and the software device, median: 1920 × 1080 copy 1.0 ms, compress 4.4; 2560 × 1440 copy and make smaller 6.9, compress 5.2; 3840 × 2160 9.7 and 11.2, **so 4K can't reach 60 a second.** A real graphics card's copy isn't measured. `Umbrapen.Core` is now optimised in Debug builds too, without which the second took 61 ms |

**Not verified before the first capture** `[NEEDS VERIFICATION]`:
- Whether anything arrives: the places in the tables, the name of the output, and whether the first picture is the whole
  desktop and not black. On a still screen, nothing may come before something moves.
- Whether Desktop Duplication respects `WDA_EXCLUDEFROMCAPTURE`: our window mustn't show, also while it asks. Now that
  protected content no longer ends mirroring, the step by hand in `agent/README.md` is the only proof of it.
- What `ACCESS_LOST` looks like for a lock, an administrator prompt, a change of mode and a full-screen program, and how soon it comes.
- Whether WPF's encoder keeps up at 60 a second on its thread with real pictures, and the time from the PC's light to the
  iPad's, on film.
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
| What is sent | The view is looked at every 15 ms, and a new one gets a picture even if nothing moved. **A change on the screen outside the view sends nothing** |
| The page | It moves the last picture under the fingers without a transition, and cuts off what lies outside the view. A part that the last picture doesn't hold stays empty until the next one, as after zooming out |
| Speed | The copy of the area in full size is one more per picture; its time isn't measured |

## What changes in older records

| Record | Change |
|---|---|
| 0009 | "Pen-display mode": decided now, not after milestone 3, on the figures above. "Aiming": the live picture replaces "the still picture" as the first aid. The rest of v1 stays |
| 0011 | "What it can do": also sends the picture of one monitor, for an agreed period. "The Safari page": a changed page then sees the screen. Consequences: so does whoever holds a stolen, unlocked iPad, until mirroring ends |
| 0014, 0015 | Quiet mode: the mirroring sign shows too. Remote control's question also says when mirroring is on |
| 0012 | Nothing: no new port, and mirroring never opens one |

## Rule 7a of the security reviewer

The maintainer approved it on 2026-12-22. Its text is in
[`security-reviewer.md`](../../.claude/agents/security-reviewer.md), whose description now also lists screen capture and
mirroring.

## Consequences

The agent gains direct calls to Direct3D, with no new package planned. Only the maintainer can use mirroring before the
native app exists.
