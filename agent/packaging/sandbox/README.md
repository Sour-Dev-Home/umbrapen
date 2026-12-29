# The test on a clean Windows

Windows Sandbox is a fresh, empty Windows in a window. When you close it, everything in it is gone. This kit uses it to find out
whether the test package installs, starts, crashes and uninstalls properly on a PC that has never had .NET or Visual C++.

**It has never run yet.** The first run also tests the kit. **Only the maintainer starts the Sandbox,** by hand.

## The steps

You need the "Windows Sandbox" feature of Windows and the test package (`bash scripts/check.sh package`). Run the commands from the
repository root. The test should take about 10 minutes `[NEEDS VERIFICATION: the first run]`.

**Don't copy a password, or anything else that is secret, while the Sandbox runs.** The clipboard should be shut off, but the test
can't check that.

1. `python agent/packaging/sandbox/kit.py make`. It puts the files together and says "The kit is ready".
2. `python agent/packaging/sandbox/kit.py look`. It lists every file that the Sandbox will see, and must end with "Nothing was started"
   and the name of a file. **If it says STOPPED, don't go on.**
3. Straight afterwards, double-click that file, `umbrapen-test.wsb`, in File Explorer.
   - **An error about the file, and no Sandbox?** That does no harm. Stop here and report the message.
4. The Sandbox opens, and after a while a black window with text.
   - **No black window after a few minutes, or no folder `C:\UmbrapenIn` in the Sandbox?** Close the Sandbox and report it. Windows may have ignored
     the file's settings, and then the network and the clipboard are on.
5. Read the first lines in the black window. They must say `network=off`, `graphics=none` and `in-folder=read-only`. **If one says something
   else, close the Sandbox and report it,** with the lines "graphics card:". The script then stops by itself, before it installs anything.
6. Then wait, and **don't click anything.** You will see:
   - Umbrapen's window opens and closes a few times. That is right.
   - It "crashes" twice, on purpose. A message about the crash may appear.
   - Near the end Windows may show an error that a file is missing. That is the last part.
7. Wait for "Finished. The results are written." If one step hangs for more than 10 minutes, go on with step 8.
8. Look for lines with "still there:", and note the names. They are files that were left, and they are shown only here.
9. Close the Sandbox. Windows warns that everything in it will be lost. That is right.
10. Only now: `python agent/packaging/sandbox/kit.py judge`. It shows one line for each question, and at the end PASSED or FAILED.
    **Don't open anything in the folder `out` by hand.**
11. For another run, delete the folder `agent/artifacts/sandbox` and begin at step 1.

What `judge` prints holds no path and no name, so you can pass it on. The `.wsb` file and what `look` prints hold the path of your
folder: don't paste them anywhere public.

## What a failed line means

- **`network`, `graphics` or `in-folder` failed:** a setting that protects the PC didn't work, and the script stopped there. Don't start
  the Sandbox again before somebody has found out why. For `graphics` it can also be a harmless adapter that the kit doesn't know yet.
- **`install.unsigned` or `install.untrusted` failed:** Windows gave another reason than expected. The black window shows it.
- **`start.kind` or `start.same` failed:** Umbrapen crashed at its first start. The window that you saw may be its message about that.
- **`present.pairings-place`, `present.plain-data` or a line `left.*` about data or pairings failed:** Umbrapen's files weren't in the package's own
  `LocalCache\Umbrapen`, or uninstalling left them. Then the pairings and keys may outlive the program, which must not be
  ([ADR 0020](../../../docs/adr/0020-what-a-release-listens-for.md)), and `PRIVACY.md` is wrong.
- **PASSED, but names are left:** compare the names that you noted with what a clean uninstall may leave.
- **`vcruntime` or `dotnet` failed:** this Windows has the file already, so the test can't show that Umbrapen works without it. The
  line `inside.vcruntime-file` still says whether Umbrapen used its own.
- **A line that begins with "control:"** says that the search itself doesn't work. Then the line that it belongs to proves nothing.
- **(missing)** on every line after a certain one: the script stopped there. The black window says why.

## How it works

| File | What it does |
|---|---|
| `kit.py` | Runs on the PC: makes the kit, checks it, judges the results. It never starts the Sandbox |
| `inside.ps1` | Runs in the Sandbox and refuses to run anywhere else. It looks and writes down, and doesn't judge |
| `parts.ps1` | Its single parts, each of which asks or changes Windows |
| `Look.cs` | Finds Umbrapen's window and the package of a process |
| `Hook.cs` | Looks from inside Umbrapen, pairs a made-up iPad and crashes it. .NET loads it because a variable names it |

**The PC is safe because** the Sandbox sees two folders only. It can't change the first one, and the second one is empty. It has no
network, clipboard, printer, microphone, camera or graphics card. The `.wsb` file writes each setting out, because several are on without
it ([Microsoft's pages](../../../docs/raw-sources/ms-windows-sandbox-and-signing.md)). The script also tries out three of them: the
network, the graphics card and the folder that can't be changed. Microsoft spells the graphics card's setting in two ways, so the file has
both ([findings](../../../docs/raw-sources/ms-windows-sandbox-local-findings.md)). **If the Sandbox refuses to start because of the file,
that is the first thing to look at.** The rest of the settings rely on Microsoft's word.

**The signature.** Windows doesn't install a package without one, or with one that it doesn't trust. So a key and a certificate are
made **inside** the Sandbox, and end with it. Microsoft: "the certificate must be imported into the Local Machine Trusted People
certificate store" ([source](../../../docs/raw-sources/ms-windows-sandbox-and-signing.md)). The other way, `-AllowUnsigned`, wants a special
publisher name (the same source), so it would need another package than the one that the guard checked.

**The results are untrusted.** The judge takes one plain file of at most 8 KB, with exactly the lines it knows, and doesn't show anything else
that is in it. A missing line is a failure.

## What it can't show

- **A restart.** Microsoft says that a Sandbox keeps its data through one, but this kit doesn't do it. That nothing starts by itself is read from the lists of what Windows starts, and from 30 seconds of waiting.
- **The Store:** its signature, its delivery and its updates. And no update from one version to the next: there is one version only.
- **An iPad,** the pen, or a connection. The Sandbox has no network, so the release finds none to listen on.
- **Whether the firewall rule works.** Only that it is there, with the manifest's values.
- **Every kind of crash.** It forces the one that Umbrapen's own handler can't catch. `crash.dumps` is about .NET's memory dump. Windows' own
  crash reports may be off in the Sandbox, and there is no control for them.
- **That Umbrapen never uses another .NET.** `dotnet` says that there is none here, and `start.dotnet` that it used its own.
  `control.no-dotnet.ran` adds little: a copy without `coreclr.dll` should fail on any PC.
- **The program exactly as people start it, in the lines `inside.*` and `crash.*`:** the hook is loaded then. The lines `start.*` are without it.
- **Everything that is left.** `left.names` counts files with "Umbrapen" in their name. Entries in Windows' logs and in the registry
  aren't searched, except for what starts by itself.
- **Another PC.** The Sandbox is made from the Windows on this PC, so it is the same version of Windows.
