# 0022. Umbrapen's windows are drawn in software, not by the graphics card

- Status: **Accepted** (2026-12-27), after two rounds of the trial below in the real program
- Deciders: the maintainer
- Where: one line in the constructor of `App` (`agent/src/App/App.xaml.cs`)

## Context

Umbrapen runs for days, and its handles added up. One run of the real program on 2026-12-26, with `watch-usage.ps1` once a
minute:

| When | Handles | Of them events | Private memory |
|---|---|---|---|
| Before the first iPad | 1,276 | 756, counted at the start of the program | 154 MB |
| After the first time with the screen on the iPad | 1,860 to 1,880 | 1,283 | 260 MB |
| The monitor had been off, the window was opened, and the pictures had **not** begun | 2,967 | not counted | 307 MB |
| After the second time with the screen on the iPad | 2,911 to 2,930 | 2,306 | 357 to 361 MB |

So the jump came before the pictures, not from them. Tests with made-up pixels, in a process of its own, agree. Handles after
three garbage collections, on the PC's real graphics card:

| Repeated | Handles |
|---|---|
| Mirroring from start to end, 1 and 64 times | 431 and 451 |
| Pause and go on, 1 and 32 times | 449 and 456 |
| Pictures in one mirroring, 10 and 900 | 1,002 and 1,008 |
| A Direct3D 9 device made and given back, 1 and 16 times | 421 and 422 |
| **A see-through window, like the outline, beside an ordinary one:** none, 1 and 8 times | **955, 1,468 and 1,469** |
| The same, drawn in software | 433, 435 and 436 |

WPF draws on the graphics card through a Direct3D 9 device, and makes another one for a see-through window. **Each costs 512
events with a graphics driver we measured.** The steps in the real program, 527 and 1,023 events, are about one and two of
them.

What isn't known:

- WPF seems to keep the old devices once the monitor was off and a window shows again `[NEEDS VERIFICATION]`. The order in
  time fits three jumps, but no test has shown it. WPF's source deletes a device with its last reference, by the review of
  this change `[NEEDS VERIFICATION]`, so it may be the driver that keeps something. That driver did give everything back
  when a device was simply released.
- Whether every such time adds more, and how other graphics drivers behave.
- Where all of the memory goes. About 45 MB came with each jump; buffers of the pictures are another part, which this
  decision doesn't change.

## Decision

`RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly`, before the first window. Then WPF makes no such device, for any
window. The pictures for the iPad never used it: their capture, pauses and wiping (ADR 0016) stay as they are.

What it costs, at 200 frames a second, measured once each, in percent of one processor core:

| What moves | Graphics card | Software |
|---|---|---|
| The outline, in a window as large as the monitor (2560 x 1440) | 26.9 | 12.5 |
| A page with a large button that fades | 0.6 | 15.0 |

The outline moves while fingers zoom, so that gets cheaper. Pages move only for moments (ADR 0014).

## Rejected

| Alternative | Why not |
|---|---|
| `HwndTarget.RenderMode`, for single windows | Each new window would have to remember it, and one that forgets brings the devices back. For the outline alone, the ordinary windows would keep theirs |
| Fewer frames a second | Less work, but the same devices |
| Nothing | A program that runs for days would go on collecting handles, if each time adds more |

**Take it out only if** a trial with the monitor off stays level without it.

## The trial

**Result on 2026-12-27, on the maintainer's PC, with `watch-usage.ps1` once a minute:** nothing added up. When the monitor was off
is read from Windows' log.

| When | Handles without this change | With it |
|---|---|---|
| The monitor had been off, the window was opened | 2,896, then 3,412 | 749, then 753 |
| 3 minutes after the first iPad had gone, with the screen on it before | — | 837, private memory 149 MB |
| The same after the monitor had been off for half an hour | — | 837, private memory 152 MB |

- The second and third row are rounds 1 and 2 below, both with the screen on the iPad. While it showed, the handles went up to 1,450
  and 1,503.
- Without this change it is one sample, taken on 2026-12-27 as well. That the monitor had been off then is only probable.
- **Two rounds were done, not the three planned:** the maintainer decided that they are enough. So a slow rise over many rounds isn't
  ruled out.
- The maintainer found the moving pages smooth. The sign and the outline weren't looked at one by one.

**How to repeat it.** In Task Manager, "Details", a right click on the column titles and "Select columns" adds "Handles". Read the row of
`Umbrapen.exe`. While the port is open the number climbs by about 60 a minute and falls back now and then, so **read only when
no iPad has been connected for 3 minutes** and "Connect iPad" isn't waiting, and take the lowest of three looks, 10 seconds
apart.

1. Start Umbrapen, connect the iPad and zoom with two fingers, so that the outline shows once. Disconnect the iPad, wait 3
   minutes and write the number down.
2. Let the monitor go off by itself and stay off for 3 minutes. Wake it, open Umbrapen's window, connect the iPad and zoom
   again. Disconnect it, wait 3 minutes and write the number down.
3. The same again, this time with "Show my screen on it" for a minute.
4. The same as 2 once more.

**Passed:** each of the three rounds adds fewer than 30 handles, and the rounds don't go on rising: the third adds no more than
the first. One jump of about 500 or more fails it. Look at the windows too: the pages in both themes, the sign and the
outline must look as before.

## Consequences

- A test (`Every_page_shows_its_texts_in_both_themes`) holds the choice. It can't hold the handles: no test shows a window.
- An animation that runs for long would now cost the processor more. It needs a measurement first.
