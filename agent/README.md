# Umbrapen Windows agent

Receives pen samples from the iPad and gives them to Windows as a real pen. So far it can read and write the
protocol's messages, move a simulated pen, encrypt a session's packets, pair a device, store its
key and decide which one has the pen. Its window and tray icon (`src/App`) work. "Add iPad" (before the first one, "Show the code")
opens TCP port 47810 on a private network, and so does resuming after a pause that sent an iPad away (ADR 0012). With a
paired iPad, "Connect iPad" opens it too, for 10 minutes (ADR 0018), and in a debug build so does the start. It needs a rule in [Windows Firewall](#windows-firewall). A debug
build also serves the Safari page, so it must be made after that (`pnpm build` in `web/`); a release has only the app's connection. An iPad Air 3 with an Apple Pencil 1 drew in Krita this way on 2026-12-22. The app's tests draw every page of the window into `pages/` beside the test program:
in light and dark, two contrast themes, the smallest window, a low one, and with Windows' text size at 225 %.

**The window's look** ([ADR 0014](../docs/adr/0014-tools-on-the-ipad.md), "The PC window's look"). Colours, sizes and
durations are in `src/App/Tokens.xaml` only, once for each of light, dark and contrast. The shared parts are in
`Parts.xaml` and `Buttons.xaml`. To check by hand, because no test opens a window (**not done yet**):
1. Switch Windows between light and dark, and to a contrast theme and back, while the window is open: page and title bar
   follow at once, and in a contrast theme every colour is Windows' own and the pencil is gone.
2. Set Windows' text size (Settings, Accessibility) to 225 %, then click on the window: the text grows, the words
   scroll, and the buttons stay.
3. Snap the window to half the screen, maximise it, and make it as small as it goes.
4. Go through every page with Tab, Enter and Escape, and once with Narrator: each page says its headline and its buttons.
5. Connect an iPad, press "Pause" and "Go on", the last two quickly one after the other: the pencil moves to each state
   without a jump, and the title bar darkens with the page. Then once more with Windows' "Animation effects" off: everything
   is there at once.

**After an error that nothing caught,** on any thread, Umbrapen lets go of the pen, writes one entry into the event log,
starts a second copy that shows only the message (`--after-problem`), and ends. A crash of that copy shows a plain Windows box.
Some errors can't be caught: after a stack overflow, a fail-fast or an access violation in native code, Windows ends
Umbrapen at once, without a message, an entry or a lift of its own.

**Everything about drawing is set on the iPad:** how hard to press (ADR 0017), what fingers do ("Fingers") and what is on the
bar (ADR 0014). The PC passes the pressure on as it gets it and has no switches of its own. A `settings.json` that an earlier
version left in `%LOCALAPPDATA%\Umbrapen` counts no more, also not a switch that was off in it. Umbrapen leaves it as it is.

**The part of the screen that the iPad covers** is chosen on the iPad alone. It starts as the largest part in the middle
with the iPad's shape and can move to any part of the main monitor: "Checking the view" below.

**Trying "Connect iPad"** (ADR 0018, by hand). Done so far (2026-12-22, iPad Air 3): the first part of step 3, a Quit and
a new start; the iPad came back without a code within about 17 s, and the pen drew. Build the page (`pnpm build` in `web/`), start a development
build and pair the iPad with "Add iPad" once. The page keeps its key only while it stays loaded, so never reload it here.
1. **Away and back.** Press the iPad's side button and wait until the window says "No iPad is connected" (a little over
   10 minutes; a little over 2 if the PC is locked in between). Press "Connect iPad": the window says "Waiting for your
   iPad". Wake the iPad: it connects without a code.
   - **Stop waiting.** Press the side button again. The window says "Waiting for your iPad": press "Stop waiting". It
     says "No iPad is connected" at once, and the woken iPad doesn't connect until you press "Connect iPad".
2. **A restart with the iPad asleep.** Let the iPad sleep until the window no longer says "Ready to draw", then quit Umbrapen (tray icon, Quit) and start it again.
   Within about 2 seconds the window says that it waits. Wake the iPad: it connects without a code. If the page asks for
   one, write down how long the iPad slept: Safari may have dropped the page. Do it once more with a restart of the PC.
3. **A restart with the iPad connected.** Scan a new code first if the page was loaded before this build, because an older
   page forgets its key here. Quit Umbrapen while the page says "Connected": the page says "Umbrapen was closed on your
   PC" and keeps trying. Start Umbrapen again: within about 15 seconds the iPad connects without a code. Then:
   - Quit, start it again, and put the iPad to sleep for a minute in between: it connects when you wake it.
   - Quit and leave Umbrapen closed for over 10 minutes, once with the iPad awake and once with it asleep: the page says
     that it couldn't connect again within 10 minutes, asleep as soon as you wake it. Starting Umbrapen doesn't bring it back.
   - Quit and reload the page: it asks for a new code.
   - Quit, start it, and remove the iPad in the window before it connects: it doesn't come back.
   - Restart Windows with the iPad connected. Write down what the page says while the PC goes down: "closed on your PC"
     means that the goodbye got out. Sign in and start Umbrapen within 10 minutes: it connects without a code.
4. **Every end.** Start the wait again for each: "Stop waiting"; Ctrl+Alt+P, then again to resume; an
   administrator prompt, answered with No; "Add iPad", then "Cancel". Within about a second the window no longer waits, and
   it doesn't start again by itself. *Optional, never to be asked of the maintainer:* the same with Win+L and unlock.
5. **Ten minutes.** Leave it alone: it ends at 0:00, and the window says "No iPad is connected".
6. **Without an iPad.** Remove every iPad (under "iPads"): the window says "Add your iPad", without "Connect iPad", also
   after a restart.

**Trying a release** (ADR 0020, by hand, on the maintainer's own PC with the app). Do steps 1 to 6 of
["Trying a release"](../docs/release-listener-plan.md#trying-a-release-on-the-maintainers-pc) first, then the ones here, and then
its step 7, which removes the iPad and brings the usual Umbrapen back. **Done in part on 2026-12-30** by the maintainer, with a
release build of `9ee788b` and the app's Build 11 ([what came out](../docs/release-listener-plan.md#what-step-20-showed)).

**Nobody asks the maintainer to lock the PC for a test, here or in any list below** (decided on 2026-12-30). Automatic
tests show only how Umbrapen reacts to a made-up lock. How Windows behaves at a real one stays unverified, and the maintainer accepts
that risk ([threat 30](../docs/threat-model.md)). Steps that need a lock are marked as optional, for whoever wants to do them.

**Build it** (step 2 there) from the repository root. This also runs the guards, and never starts the program:

```bash
bash scripts/check.sh package
```

The program is then `agent/artifacts/publish/Umbrapen.App/release_win-x64/Umbrapen.exe`.

**A made-up code** for the Camera app (step 3 there): a test draws the release's page with a random secret and a made-up
address. In this folder:

```bash
dotnet run -c Release --project tests/App.Tests -- -method "*Every_page_shows_its_texts_in_both_themes"
```

Open `tests/App.Tests/bin/Release/net10.0-windows/pages/code-light.png` and point the iPad's Camera app at it. The picture in `bin/Debug` holds the
development build's code, which is another one: its page says "For the test page, use the Camera app."

What a release does otherwise:
1. **Nothing is open at the start.** Start it with a paired iPad and don't click anything. The window offers "Connect iPad" and
   doesn't wait. The app doesn't connect, however long you leave it, and in PowerShell
   `Get-NetTCPConnection -LocalPort 47810 -State Listen` finds nothing.
2. **Open after the click.** Press "Connect iPad": the command finds the port on one address, and the app connects without a code.
   Quit: it finds nothing again.
3. **Closed again.** "Stop waiting", Ctrl+Alt+P and 10 minutes without an iPad each close it, as in "Every end" above. After
   each of them it takes a new click, but for the 2 minutes after a pause that sent an iPad away.
   *Optional, never to be asked of the maintainer:* Win+L closes it too.
4. **The code.** "Add iPad": the words don't name the Camera app or a test page. The app reads the code, and "Allow" pairs it.
5. **A browser gets nothing.** While the code shows, open `http://`, the PC's address and `:47810/` on another device: an empty page
   or the browser's own error.

**Finding out why a stroke was lost** (development builds only, off unless you ask for it). Quit Umbrapen (tray icon, Quit), because
a second start only shows the running one's window. Then start it in this folder with the switch:

```bash
dotnet run --project src/App -- --log-lost-strokes
```

It writes to `umbrapen-lost-strokes.log` in [Umbrapen's own folder](../PRIVACY.md#on-the-pc), and only these three kinds of line:

```text
2026-12-24 14:03:21 nothing drawn: OlderView
2026-12-24 14:03:25 start missing: TooFast
2026-12-24 14:20:10 fine strokes: 132
```

- **One line for each lost stroke,** written when it is over: the PC's time and the first reason that kept its start from
  being drawn. "Start missing" means that a later part was drawn. At most 10 of these lines a second; more are left out.
- **One count at the end of each session** that had any stroke: how many were drawn from their start, also when that is 0.
- **Never the stroke itself:** no place, pressure, tilt, tool, length or duration, no window or program, no picture, no
  key, address or device, and no error text. It is never sent anywhere.
- **What the file does show:** when a stroke was lost, when a session ended and how many of its strokes were fine.
  `PenWaits` also tells that at that second the PC was locked, asleep or at a prompt, or that Umbrapen was asking
  something, and `MirroringWaits` that mirroring was on.

| Reason | What happened |
|---|---|
| `OlderView` | The iPad drew it on a part of the screen that no longer counted |
| `NoSurface` | The size of the iPad's page wasn't known yet |
| `TooFast` | The samples came faster than the agent takes them |
| `AfterInterruption` | The pen had been taken away, and only a new touch may draw again |
| `StartNotReceived` | The start got lost on the network, or a later part overtook it |
| `WindowsRefused` | Windows didn't take the pen's touch |
| `TooOld` | It was more than 250 ms on its way |
| `ClockWrong` | Its time lay more than 250 ms in the future: the estimate of the iPad's clock was off |
| `ClockUnknown` | There was no estimate of the iPad's clock, so its age wasn't known |
| `PenWaits` | The pen waited: a lock, a sleep, an administrator prompt, or an open question of Umbrapen's own |
| `MirroringWaits` | Mirroring was paused, or had no picture to show yet |

**A stroke is missing on the screen, and there is no line for it?** Then it was lost before the agent (on the iPad or the network)
or after Windows took it (in the drawing program). First check that the file works: draw a few strokes and quit
Umbrapen, and its last line is the count. Cases to know:

- **These leave no line either:** a stroke too light to draw; one that was cut off after its start; one made while Umbrapen
  was paused or the iPad not connected; a whole stroke that the next one overtook on the network; and lines that couldn't
  be written, which nothing tells you. Nothing is written when `umbrapen-lost-strokes.log` is a symbolic link; a hard
  link, or a folder on the way that leads elsewhere, isn't noticed.
- **This leaves a line although nothing is missing:** a stroke that was dropped before the pen, but would have been too light
  to draw. The agent can't know that when it drops it.

**The file** holds at most 256 KB; then it begins afresh. To delete it, delete `umbrapen-lost-strokes.log` in that folder,
at any time. Before 2026-12-28 it was in `%TEMP%`, and one from then is still there. Start Umbrapen without the switch, and this file isn't written. The event log behind "Report a problem" is another
file, and always on ([threat model](../docs/threat-model.md), row 13).

Needs the .NET SDK version in `global.json`. From the repository root, in Git Bash:

```bash
bash scripts/check.sh agent
```

**Trying the pen** (`tools/PenTest`, for developers). It takes over the pointer for a few seconds, so CI doesn't run
it. In this folder:

```bash
dotnet run --project tools/PenTest -- self         # draws in its own window and checks what arrives
dotnet run --project tools/PenTest -- draw krita   # draws in Krita, once it is in front
```

Before each step it checks that the chosen window is uncovered and, for `draw` and `panel`, in front, and stops if not. A window that pops up
right after a check can still get one tap, so close anything important first. It needs the main monitor to be the
leftmost and topmost one.

`dotnet run --project tools/PenTest -- panel krita` asks how a stroke must begin so that Krita draws it right after a
pen tap on a panel. It asks you to rest the mouse on four places, then taps and draws lines for under a minute, and
prints which row began in which way. Moving the mouse stops it too.

`dotnet run --project tools/PenTest -- timer` measures the watchdog's timer for 20 seconds. It draws nothing.
`timer minimised` does the same while a window of its own is minimised, as Umbrapen's may be.

**Checking that the code can't be captured** (by hand, any build, while the screen isn't shown on it, with an iPad). While a
pairing code or the "Allow" question shows, Windows is asked to leave Umbrapen's window out of screenshots, recordings
and screen shares. No test takes a capture, so only these steps show that it works. **Not done yet.**

1. On the first page, take a screenshot (Win+Shift+S): the window is in it.
2. Press "Add iPad". While the code shows, take a screenshot, record the screen (Snipping Tool) and share your screen in
   the program you usually use: you see what is behind the window, never the code. On your own monitor it stays visible.
3. Scan the code. While "Allow … to use the pen?" shows, do the same.
4. Allow the iPad, or choose "Deny". About half a second after the next page shows, the window is in screenshots again.
5. Start the recording first, then press "Add iPad" and "Cancel" a few times, and close the window while a code shows.
   Step through the recording picture by picture: no frame shows a code or part of one, also not as the window comes back.
6. Press "Add iPad", minimise the window, wait until the code has expired (2 minutes) and restore it: no code appears in
   the recording.
7. The same, but restore it while the code is still valid: the code shows on your monitor, and not in the recording.
8. While a code shows and you record, look at the small preview above Umbrapen's button in the taskbar, and at Alt+Tab.
   Write down whether the code shows there, on your monitor and in the recording. The saved page doesn't say.

It doesn't stop a camera pointed at the monitor, or a program that gets around this setting. Windows says that there is
"no guarantee", and before Windows 10 version 2004 the window's place shows, without its content
([the saved page](../docs/raw-sources/ms-window-visibility.md)). If Windows refuses, pairing still works and the code
page says that others may see the code.

**Trying mirroring** (ADR 0016, steps 2 and 3 and what must hold before step 4, by hand, with a paired iPad). A development build can send
made-up, moving pictures to the page: a page of fake writing with a grey square that moves for 20 s and stands still
for 5 s. **Nothing looks at your screen.** It is behind a start option that is off by default. A
release has neither the option nor the made-up pictures: it always offers the real screen, by the same question, and after a yes the iPad
sees it.

**Start.** Quit Umbrapen first (tray icon, Quit), because a second start only shows the running one's window. Build the
page (`pnpm build` in `web/`), then in this folder:

```bash
dotnet run --project src/App -- --mirror-test
```

Press "Add iPad", scan the code and allow the iPad. Nothing is shown on the iPad until you say yes
on the PC. **Before you draw, minimise Umbrapen's window or move it off the canvas:** the iPad doesn't show it, and a
stroke over it goes to it.

**The question:**
1. Right-click the tray icon and choose "Show my screen on the iPad". Umbrapen's window comes to the front and
   asks "Show your screen on this iPad?", with the iPad's name below. The button for it in the window is "Show my screen on
   it". The question says that whoever holds the iPad can control this PC and see everything on the main monitor. "More about
   this" opens the rest, with the monitor's size in pixels: check it. With Windows' text size at 225 % and the window at its
   smallest, it opens taller, as far as the screen goes, and is small again after "Cancel". If you don't see "control this
   PC, click and type" then, "Show my screen" stays grey and the window says "Scroll down to read the warning first." Scroll
   with the wheel, a finger, or Page Down: it goes on once the end of that text was in view.
2. "Show my screen" is grey for the first 2 s. "Cancel" has the focus, so Enter, Space and Esc all say no.
3. While it asks, the pen does nothing on the PC. So neither can it press "Show my screen".
4. Switch to another window and back: the 2 s start again. Left alone, the question goes away after a minute.
5. Try to choose "Show my screen on the iPad" with the pen: the window comes, says to put the pen down, and
   doesn't ask.

**The sign.** Say yes with the mouse. At the top edge of the main monitor stands "iPad sees this screen." with
"Stop (Ctrl+Alt+P)":
1. It is there before the first picture, and goes when the pictures go.
2. Type in another program and click "Stop" in the sign: the pictures end, the pen still draws, and typing goes on in that
   program without a click.
3. It stays on top of other windows, and is in no capture: take a screenshot (Win+Shift+S) and look at the iPad. The sign
   is in neither, and both show what is behind it. People you share your screen with don't see it either, so tell them that
   an iPad sees your screen. On 2026-12-30 it wasn't on the iPad; nothing is reported about screenshots and screen shares. Then tap with
   the Pencil at the place where "Stop" stands unseen: **one tap** ends the pictures, the pen still draws, and no button stays
   pressed. Do it with the open and the small sign, in each corner. On 2026-12-30 the small one at the top right needed two
   taps. With the fix, on main `0da1960` and the app's Build 11, one tap on "Stop" was enough on the same day; each corner and both sizes aren't reported. The Magnifier doesn't hide the sign (tried on that day).
4. **No false alarm.** While it shows, press Win+D twice; go to another virtual desktop and back (Win+Ctrl+Right, Win+Ctrl+Left),
   slowly and several times fast; play a video on the full screen; start a full-screen program; open the Start menu and
   Win+Tab. The sign stays visible and **the pictures go on.** If they stop, the window says why ("because its sign ..."):
   write down the words and what you did. On 2026-12-22 the sign stayed visible after Win+D, on another virtual desktop and over a
   full-screen video (one monitor, iPad Air 3), but Umbrapen didn't check it yet.
5. **Scaling.** Change only the scaling, from 100 to 200 %: the pictures go on, and the sign is back at its place, whole and
   sharp, within a second. The same when the taskbar hides itself or comes back.
6. **Another screen ends it.** Start again for each: change the resolution; rotate the monitor; with a second monitor
   unplug the main one, make the other one the main monitor, or move the second one to the left of the main one. The pictures
   and the sign go within a second, and the window says why. **Then, without a restart** (since 2026-12-30; on
   that day, on main `0da1960` with the app's Build 11, the pen drew in the right place after another resolution and the screen was shown again. The rest of this list isn't reported):
   - Draw a line to each corner of the main monitor: it lands under the Pencil's place, and never on the other monitor.
   - Choose "Show my screen" again: the question names the new size, and the pictures come. On a rotated monitor the window
     says to turn it back first, and the pen draws all the same.
   - Once, change the resolution while you draw a long line: it ends, and the next one lands right. Undo what went astray.
   - Do the resolution once more without showing the screen: the pen lands right too.
7. **A moved view doesn't end it.** Move and zoom the part on the iPad to every edge of the monitor: the pictures go on.
8. **It gives way** (since 2026-12-28; on 2026-12-30 it shrank and was dragged to the top right, the rest is open). Leave it alone for 5 s: only
   the icon and "Stop" stay. Point at it with the mouse: the words are back at once, and go 1 s after the mouse has left. Under
   the Pencil the small one stays small. Click the small "Stop" quickly: it doesn't jump away from the
   mouse. Let the pictures pause, or take the Wi-Fi away: it opens with the new words by itself.
9. **Move it with the mouse,** slowly and very fast, while another program is in front: it stays under the pointer, and
   goes to the nearer of the top and the bottom edge when you let go. At the bottom it stands above the taskbar. It lies over
   a taskbar that hides itself, when that slides in: known, so drag it to the top or aside. The other
   program keeps the focus. Put it into each corner, also beside a second monitor with another scaling, and let it shrink and
   open there. Press Alt+Tab in the middle of a drag: it goes to an edge. The pictures go on all the time. Restart Umbrapen and
   start the pictures: it stands where you left it.
10. **Only the mouse moves it.** Try to drag it with the Pencil, and on a PC with a touch screen with a finger: it stays. Drag
    it with the mouse and touch the iPad with the Pencil meanwhile: it lets go of the mouse and goes to an edge.
    With the Pencil this can't show whether Windows marks the injected pen's messages as a pen's: Umbrapen refuses every drag
    within 2 s of the pen's last input anyway. That stays open, and does no harm, because the 2 s are enough alone.
11. Switch Windows' "Animation effects" off: it is at the edge at once. With Narrator on, each change of its words is read once.

**Our window stays out of pictures.** From the question on, while the pictures run and while they are paused, open Umbrapen's
window and take a screenshot (Win+Shift+S): the window isn't in it, and you see what is behind it. A second after "Stop" it is
in a screenshot again. Do the same once in the program you share your screen with. Press "Remove" while the pictures run: they end as the confirmation opens, also if you say no.
Otherwise the window is left out only while a code or the "Allow" question shows: see "Checking that the
code can't be captured".

**The pictures:**
1. The square moves smoothly, and for 5 s of every 25 it stands still; the picture stays through that.
2. You can draw all along, with no new delay that you feel. New lines are dark with a light edge, so they show on any
   picture. Lines from before the pictures keep their colour.
3. **On the iPad,** top right, only while the pictures run: "Open ms" (decrypting one picture), "Decode ms", "Draw ms",
   all medians. The text has a solid ground; it is easy to read in light and in dark mode.
4. **On the PC,** under "Measurements", below the table, under "Picture": make, compress, seal, send and answered (handed over
   to the iPad's answer), and what the pictures were like. "Start again" clears it, "Save to a file" saves it.

**Every end.** Start it again for each, with the question each time. The picture and the sign go away at once, and
nothing comes back by itself:
1. "Stop" in the sign, and "Stop mirroring" on the iPad. The pen goes on.
2. Ctrl+Alt+P. The pen is off too; press it again to resume. Then once more while Umbrapen's window is busy: hold its
   title bar with the mouse, as if to move it, and press Ctrl+Alt+P. The picture still goes at once.
3. An administrator prompt (start a program with "Run as administrator", then say no): the pictures don't come back after it.
   *Optional, never to be asked of the maintainer:* the same with Win+L, and on another try with sleep, after which Windows
   may ask for the password.
4. "Add iPad" in the window: the pictures are gone before the code shows.
5. "Remove" and yes.
6. Quit in the tray menu.

**The pause and a lost connection.** First set the iPad's Auto-Lock (Settings, Display & Brightness) to longer than 10
minutes: when its screen goes off, the page is hidden, and after a minute of that mirroring ends. Then, most important first:
1. **The pause.** Use `--mirror-screen`. Leave the iPad alone for 10 minutes. It goes dark and says "Paused. Touch the
   screen to go on."; the sign on the PC stays and says that it is paused.
2. **The touch that wakes it.** Before the pause, put something under the pen on the PC that a click would change, such as
   a drawing. Once it is dark, draw a stroke across the iPad with the Pencil. The picture comes back within a second, **and
   nothing was drawn or clicked.** The next stroke draws. Do the same with one finger, and with a tap of two fingers, which must
   not undo. Do it once with nothing at all moving on the PC: **the first picture must show the screen, not
   black.** A black one would also release the pen, although you can't see where it lands.
3. **An end while it is paused.** Press Ctrl+Alt+P during the pause and touch the iPad: no picture, and the sign is gone.
   The same with "Stop mirroring" on the dark iPad. *Optional, never to be asked of the maintainer:* the same with a lock:
   press Win+L during the pause, unlock and touch the iPad.
4. **A short drop.** Switch the iPad's Wi-Fi off in its settings app only if the page stays in front, as with Split View;
   otherwise take the Wi-Fi away at the router. The sign says "iPad lost." Bring it back within half a minute: the pictures
   go on without a question. On a second try wait for over a minute: the sign goes, and nothing comes back.
5. **Stop while it is away.** Take the Wi-Fi away again, press "Stop" in the sign, and bring the Wi-Fi back: nothing comes back.
6. **The end of the pause.** Leave the iPad alone for a little over 20 minutes: the sign goes, and a touch brings nothing back.
7. **No fixed end.** Draw now and then for over 30 minutes: the pictures go on.
8. **A short lock.** Lock the iPad while the pictures run. The sign says "iPad lost." within about 3 s. Unlock it after about
   5 s, on another try after 30 s: the pictures come back by themselves, without a question. Write down how long that takes.
   Draw at once after unlocking: nothing is drawn on the PC before the picture is back. Do the same with another app in front, and
   once during the pause: the iPad is dark again, and a touch brings the picture back.
9. **The app switcher.** While the pictures run, open the app switcher, and then once more from another app: does Safari's
   small picture show the PC's screen? Write down what you see.
10. **A long lock, a closed page, and Stop.** Lock the iPad for over a minute: the sign goes, and nothing comes back. Start
    again and close the page: the sign says "iPad lost." and goes after a minute. Start again, lock the iPad, press "Stop" in
    the sign and unlock it at once: nothing comes back, and the pen draws. Start again, take the Wi-Fi away as in step 4,
    press "Stop mirroring" on the iPad before the picture is back, and bring the Wi-Fi back: the sign goes, no picture
    comes back, and the pen draws.

**The two limits. Stop, and write the figures down, if either is crossed** (ADR 0016; then smaller pictures or the
changed rectangle come first):
- **Opening a picture takes over 4 ms (median):** "Open ms" on the iPad. Safari's clock may be coarse, so a figure near
  the limit is uncertain.
- **The pen's transport p95 rises by over 5 ms.** Compare the **"slow"** column (p95 in the saved file) of the row **"Network"** (named
  "Network, less waiting" once a frame has waited) under "Measurements" in the Umbrapen window. It takes two runs, both
  from this folder with the page already built:
  1. **Without mirroring.** Quit Umbrapen (tray icon, Quit). Run `dotnet run --project src/App`. Press "Add iPad", scan
     the code with the iPad and allow it. Under "Measurements" press "Start again", draw for one minute, and write down
     the Network p95.
  2. **With mirroring.** Quit Umbrapen (tray icon, Quit). Run `dotnet run --project src/App -- --mirror-test`. Press
     "Add iPad", scan the new code and allow the iPad. Choose "Show my screen on the iPad" and say yes. When
     the square moves, open the window, under "Measurements" press "Start again", draw the same way for one minute, and write down the Network
     p95.

  The limit is crossed if the second figure is more than 5 ms above the first. "Pictures a second" under the table says
  how fast the pictures went.

**The first capture of the real screen** (ADR 0016, step 4, by hand). **This sends your real screen to the iPad. Nobody but the
maintainer starts it, and not before saying yes to it on that day.** The maintainer ran it once on 2026-12-23 and reports
that mirroring works, and went through part of the steps on 2026-12-30 with a release and the app
([what came out](../docs/release-listener-plan.md#what-step-20-showed)). The pictures are encrypted, but the page itself travels
over plain http, so do it only on your own network at home.

**Before you start:**
1. Try the made-up pictures once with this build (above): the question, the sign and Ctrl+Alt+P work.
2. **Close everything except an empty document in Krita.** Look at the taskbar and the tray too: browser, mail, chat, password
   manager, notes. Turn on "Do not disturb" in Windows. With a second monitor, unplug it.
3. No remote control or screen sharing runs, and nobody else has the iPad.
4. Quit Umbrapen (tray icon, Quit). Build the page (`pnpm build` in `web/`), then in this folder:

```bash
dotnet run --project src/App -- --mirror-screen
```

5. **Minimise the terminal** that you started it from: it shows local paths. Don't close it, which would end Umbrapen.
6. Press "Add iPad", scan the code and allow the iPad. Only Krita and Umbrapen are to be seen on the PC now.

**The first picture.** In Krita, fill the document with one colour. **The iPad can reach all of the main monitor,** so
everything on it counts as shown. Then "Show my screen on the iPad".
1. **Read the question.** It must say "Whoever holds it sees your main monitor live". If it says "made-up", stop: it is the wrong option. Check
   the monitor's size in pixels ("More about this"). Say yes with the mouse. Then minimise Umbrapen's window and click Krita once.
2. The sign appears first, then a picture. If none comes, move something on the screen once: a still screen may send nothing.
   **If it ends by itself,** write down the words and stop for today, also when they say that you can try again.
3. **Zoom in on the iPad, wait a second, and drag with one finger,** slowly and fast, to every edge of the monitor. What
   comes in at the edges is a little blurry and then sharp, **never empty,** without a flash or a line around the sharp
   part. Zoom out fast: the same. Then open a menu outside the part that the iPad shows, wait a second and drag there: the
   menu is there from the first moment. Nothing of another monitor ever shows, and nothing in the empty strips.
4. Draw. The line appears in Krita, and then on the iPad at the same place. The mouse pointer is probably missing there: that is expected.
5. **Open Umbrapen's window over that part** (tray icon; it couldn't be read on the iPad on 2026-12-23). It must not be on the iPad: you see what is behind it, or
   a black place. The pictures go on. **Do this step again with every build that changes the capture:** nothing else shows that
   the window stays out. Then put the window beside the part that the iPad shows, wait a second and drag there: it isn't in
   the blurry picture either.
6. Stop with Ctrl+Alt+P. The picture is gone from the iPad at once.

**Stop for good and write down what you saw** if the iPad shows anything from another monitor, anything readable of
Umbrapen's window, a code, the lock screen or an administrator prompt; or if a picture still comes after an end.

**Each end, with the question each time.** Write down the words in Umbrapen's window:
1. An administrator prompt (Win+R, `regedit`, then say no). On 2026-12-30 the picture went and didn't come back by itself.
2. Another resolution, then back. On 2026-12-30 the picture ended and the window asked for a restart; with the first resolution
   back it worked without one. Fixed since, and tried on the same day, on main `0da1960` with the app's Build 11: the pen drew in the right
   place and the screen was shown again, without a restart; the log said "monitor changed" (46). So now the window says that the monitor changed, and the screen can be
   shown again at once, in the other resolution and in the first one.
3. A full-screen program. A video didn't end it on 2027-01-01. Another program, such as a game, isn't tried yet.
4. "Add iPad": the pictures are gone before the code shows. So it was on 2026-12-30.
5. *Optional, never to be asked of the maintainer:* Win+L while you draw. Unlock: nothing comes back by itself, and the iPad
   never showed the lock screen.

**The figures,** zoomed out to the whole monitor, after a minute of drawing: under "Measurements" make, compress, seal, send,
answered and pictures a second; "Open ms" on the iPad; and the pen's Network p95 with and without, as above. Then film the
monitor and the iPad together in slow motion: **over 100 ms from the PC's light to the iPad's is a reason to stop** (ADR 0016).

**Afterwards:**
1. Quit Umbrapen, and start it without the option.
2. Close the page in Safari on the iPad.
3. Once the figures are written down, delete the film, and every screenshot on the iPad that shows the screen. Also from
   "Recently Deleted" in Photos.

**Checking the lock** (threat 30, by hand, with a paired iPad and a new empty drawing in Krita). **Optional, never to be asked of the
maintainer,** who doesn't lock the PC for a test and accepts the risk (2026-12-30); only step 2 needs no lock. The tests only simulate
Windows. In steps 1, 2 and 4, **while the PC is locked or shows the other screen, keep making new strokes for 10 s:** put
the Pencil down, drag, lift it, again and again, also upwards from the bottom edge and across the middle, where the
buttons are. A single stroke held through the lock proves nothing, because a broken check would send only its
continuation.

**Nothing got through** when, during those 10 s, the lock screen never slid, woke to the password field or showed a
pressed button, and no pointer followed the Pencil; and after unlocking the drawing holds no line newer than the lock, no
program was opened, clicked or moved, and no text was typed. Watch the screen, or film it.

1. **Win+L in the middle of a stroke.** Make the strokes on the lock screen, then again on the password screen. Unlock
   holding the Pencil down: the old stroke ends where the lock came and doesn't go on. Lift the Pencil, wait a second and
   draw: that stroke appears.
2. **An administrator prompt in the middle of a stroke** (Windows' default, which dims the screen): press Win+R
   beforehand, type `regedit`, and press Enter while drawing. Make the strokes, also over Yes and No. Answer No with the
   mouse. Only a new stroke draws, after about a second. Do it again with Ctrl+Alt+Del and Cancel.
3. **Sleep from the Start menu in the middle of a stroke.** After waking, wait on the lock screen until the iPad says
   that it is connected again: without a connection this step proves nothing. If it doesn't connect, say so and stop.
   Then keep making new strokes for 10 s on the lock screen, and check as above. Unlock holding the Pencil down. Nothing draws before a new stroke. If Windows asks for no password after waking, do this
   step with that setting too: then only a new stroke draws, after about a second.
4. **Switch user** (Ctrl+Alt+Del) in the middle of a stroke. Make the strokes on the sign-in screen, then come back: as in
   step 1.
5. **Lock with the QR code shown, and again with the "Allow" question open.** After unlocking, both are gone.
6. **Pause, lock, unlock:** the pen is still paused.
7. **The time from lock to lift:** film the monitor and the Pencil in slow motion during step 1. Count the frames from the
   first one of the lock screen to the last one in which the pen's pointer moves. More than 100 ms is a fault.

**Checking finger taps** (threat 21, by hand, with a paired iPad). This is the first time Umbrapen sends real keys: the
tests only write them down. Do it only when you are ready for that. Stop at the first surprise, press Pause and
note what happened.

**Setup.** Save your work in every other program. Build the current page (`pnpm build` in `web/`), then start a
development build in this folder (`dotnet run --project src/App`) and connect the iPad. Open an empty Notepad.
Step 1 needs the app, which has the switches.

1. **Switched off on the iPad.** Type `one two` in Notepad and leave it in front. Under "Fingers" in the app, switch undo and
   redo by finger taps off. Tap the iPad with two fingers: the text stays.
2. **Switch it on again.** Click into Notepad. Tap with two fingers: the last typing is undone. Tap with three:
   it comes back. Notepad decides how much one undo takes.
3. **No key stays down.** Type `z`: a small `z` appears and nothing else happens. A capital would mean that Shift
   stayed down, an undo that Ctrl did.
4. **A held key blocks the tap.** Hold Shift on the PC's keyboard and tap: nothing happens. The same with Ctrl, Alt and
   the Windows key (tap while holding it, then press Esc to close the Start menu). Nothing happens later either.
5. **While drawing.** Maximise Notepad and delete its text, so that an undo would show. Hold the Pencil where it falls
   inside Notepad's empty text area, and nowhere else, and tap with two fingers: nothing happens. The iPad also holds
   taps back then, so this step doesn't test the agent's own rule.
6. **Off means off.** Pause, tap: nothing. Then choose "Go on" (in the window or the tray menu), and wait until the iPad is connected again.
   *Optional, never to be asked of the maintainer:* lock it, tap, unlock: nothing happens, also not late.
7. **German and French keyboards.** Add the layout in Windows' settings, choose it, and repeat step 2.
8. **An administrator window in front.** Open Notepad with "Run as administrator" and type `one two` in it first. Tap: it
   is expected to do nothing, and the text stays. Afterwards, type in a normal window: no key is stuck.
9. **False taps.** Draw as usual for a while, with your palm on the glass: nothing is undone.
10. **Clean up.** Remove the keyboard layouts you added in step 7.

**Checking the buttons on the iPad** (threat 21, by hand, with the setup above; these send real keys too). In the app,
switch the taps off for all of it ("Fingers"), so that only the buttons can act.

1. **Undo and redo.** Type `one two` in Notepad. **Undo** undoes and lights up, **Redo** brings it back, with a finger and with
   the Pencil. Type `z` afterwards: a small `z` and nothing else.
2. **One press, one undo.** Hold a finger on **Undo**: nothing happens until it lifts, and then only one undo.
3. **A held key blocks it.** Hold Shift on the PC's keyboard and press **Undo** on the iPad: nothing happens, also not
   later.
4. **Palm.** While drawing, touch **Undo** with a finger of the other hand: nothing happens.
5. **Folded.** Fold the bar: Eraser, Undo and Redo stay, at each of the four edges.

**Checking the view** (threat 23, by hand, with a paired iPad and a new drawing in Krita). First without mirroring,
then steps 1 to 9 again with `--mirror-screen`. In the app, switch everything under "Fingers" on. **Confirmed on 2026-12-23 with the version before,**
which moved with two fingers inside a drawing area: pinch to zoom, the palm, and no accidental undo. Everything about one
finger, the start and "Recenter" is new.

1. **The start.** Connect the iPad, held sideways. A stroke along each of its four edges draws along an edge of one part in
   the middle of the monitor, and a circle stays a circle: no strip of the iPad stays empty. Turn the iPad upright: the
   part is in the middle again, now higher than it is wide. There is no **Recenter** on the bar.
2. **One finger.** Move one finger: the part follows up to every edge of the monitor, and never beyond. **Recenter**
   appears. While it moves, put a second finger down and pinch: nothing jumps.
   - **Right after drawing.** Draw a line and swipe with one finger at once, twenty times: the first swipe moves the part each
     time. Note how often it doesn't.
   - **Beside a resting hand** (new on 2026-12-24). Rest your palm on the glass, wait a second and swipe with one finger of
     the other hand, twenty times without lifting the palm: the part moves and glides on after a fast swipe. Pinch beside
     the palm, five times. Then draw a line, leave the palm where it is, and swipe. Note how often nothing moves, and each
     zoom that you didn't make: another part of the palm that touches down during a swipe zooms (ADR 0014). Then write for
     five minutes with the palm down, also shifting it between the words. The part should stay where it is, but that isn't
     certain: a little finger that slides along between two strokes can move it. Note how often it moves or zooms.
   - **The glide.** Swipe fast and let go: the part goes on a little and slows down. It doesn't after a slow move, after a
     pinch, or when the finger rests before it lifts. Swipe fast again and put a finger down, once on the glass and once on
     the bar: it stands still. Swipe fast and draw while it still glides, twenty times: the part jumps to where it would
     have come to rest, and the line is whole and lies under the tip, also when your palm lands just before the Pencil. After
     a very short flick it may jump back to where it was before. Only a Pencil that lands within a moment of the lift, before
     the PC has answered, can lose the start of its line (ADR 0014). Note how often it does. Turn on Reduce Motion in
     the iPad's settings: nothing glides. Note whether it goes too far or not far enough.
3. **Zoom in and out.** Spread two fingers. A thin outline on the monitor shows the part that the iPad covers now, and
   goes about a second after you stop. Then pinch until it goes no further: the iPad covers the whole screen, with empty
   strips. Pinch twenty times with thumb and finger flat on the glass: each one counts.
   - **The outline moves smoothly.** Drag slowly, drag fast, swipe so that the part glides on, and zoom: the outline follows
     without steps, and in the glide it comes to rest a little before the iPad. Its size doesn't tremble in a move,
     and in a zoom all four edges stay whole and sharp, also with Windows' scaling at 125 and 150 percent, and when you
     change the scaling while Umbrapen runs. Note whether it stays too far behind the finger, and whether a zoom
     stutters. After two seconds without a move, it appears in its new place and doesn't fly in. Turn off "Animation
     effects" in Windows' settings: it jumps.
4. **Draw near each corner of the iPad.** Every line lies inside the outline you saw, and larger movements of the hand
   make smaller lines. With mirroring, the line comes out exactly under the tip, also in the corners.
5. **Move and pinch together.** With mirroring, the picture stays under the fingers without a jump, and gets sharp right
   after. Moving the part doesn't end mirroring.
6. **Never an undo.** Draw three lines, then zoom and move twenty times, with one finger and with two, fast and slowly:
   all three lines stay. Tap with two fingers: one undo. With three: one redo. A tap with one finger does nothing.
7. **The Pencil goes first.** Rest your palm and draw for five minutes, zoomed in, as you would write: **the outline never
   shows. This is the step that matters most for one finger.** Put the Pencil down while one finger moves, then while two
   do: the part stands still, and the line is whole. Then slide your palm over the glass for a moment before the Pencil
   lands, ten times: that can move the part (a known gap, ADR 0014). Do the same right after the Pencil lifts, which counts
   since 2026-12-23. Note how often it does, and in the app
   again with "Move with one finger" off, under "Fingers".
8. **Go back.** Press **Recenter**, once with a finger, once with the Pencil and once with the bar folded: the iPad covers
   the part of step 1 and the button goes. Move the part again and drop the Wi-Fi for five seconds: when the iPad is back,
   it covers the part of step 1.
9. **The bar.** Put a finger on the bar and slide it off: the part doesn't move.
10. **The outline is out of the way.** While it shows, click on it, inside it and outside it with the mouse, and hover and
    draw across it with the Pencil: the program below gets everything and keeps the focus, and the taskbar stays.
    A notification that arrives while the outline shows appears as always. With mirroring, the iPad doesn't show the
    outline.
11. **The iPad's switches** (in the app, under "Fingers"). Move the part, then switch moving with one finger off: the part
    stays, one finger does nothing and two still move it. Switch zooming and moving with two off too: the part still stays, no
    finger moves it, and a tap still undoes. Switch only one finger on, then both.
12. **Old settings.** On a PC where something was switched off in an earlier version, the first start after the update says
    nothing about a file, and taps, buttons and both ways to move work.
13. **A long zoom, with mirroring only.** With the monitor at its full resolution, zoom in and out for a minute: the picture keeps following, and lines drawn right after come without a delay. Then
    zoom so that the outline runs across the sign on the monitor, and press its Stop under the outline with the mouse
    while it shows: mirroring ends at the first click.

## Windows Firewall
Until there is an installer, an administrator lets the iPad in once. In a PowerShell window that was opened with "Run as
administrator", in the repository's folder:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\firewall-allow.ps1 -Program <path to Umbrapen.exe>
```

When Umbrapen says that another rule is in the way, the same script lists the rules that it found and changes nothing.
Windows makes such rules when its own question about the program is answered. Remove them under "Inbound Rules" in "Windows
Defender Firewall with Advanced Security", then run the script again. `scripts/firewall-remove.ps1` takes the rule away.
