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
