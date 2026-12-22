# Umbrapen Windows agent

Receives pen samples from the iPad and gives them to Windows as a real pen. So far it can read and write the
protocol's messages, move a simulated pen, encrypt a session's packets, pair a device, store its
key and decide which one has the pen. Its window and tray icon (`src/App`) work. "Add iPad"
opens TCP port 47810 on a private network, and so does resuming after a pause that sent an iPad away (ADR 0012). It needs the rule of `scripts/firewall-allow.ps1` and a debug
build made after the Safari page (`pnpm build` in `web/`). An iPad Air 3 with an Apple Pencil 1 drew in Krita this way on 2026-12-22. The app's tests draw every page of the window into `pages/` beside the test program.

**Pen settings** (in the window): the feel (Soft, Normal or Firm: how hard the Pencil has to be pressed) and the
drawing area (the part of the main monitor that the iPad covers). A change counts from the next stroke, without
reconnecting. Both are saved in `settings.json` in `%LOCALAPPDATA%\Umbrapen`. The Soft and Firm curves are first
guesses that nobody has tuned by drawing. A click with the iPad's own pen doesn't change them: put it down and wait two
seconds.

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

Before each step it checks that the chosen window is uncovered and, for `draw`, in front, and stops if not. A window that pops up
right after a check can still get one tap, so close anything important first. It needs the main monitor to be the
leftmost and topmost one.

`dotnet run --project tools/PenTest -- timer` measures the watchdog's timer for 20 seconds. It draws nothing.

**Checking the lock** (threat 30, by hand, with a paired iPad and a new empty drawing in Krita). The tests only simulate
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
