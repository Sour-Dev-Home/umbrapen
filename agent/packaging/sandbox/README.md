# The test on a clean Windows

Windows Sandbox is a fresh, empty Windows in a window. When you close it, everything in it is gone. This kit uses it to find out
whether the test package installs, starts, crashes and uninstalls properly on a PC that has never had .NET or Visual C++.

**Only the maintainer starts the Sandbox,** by hand.

## What the runs showed

**The fourth run,** on 2026-12-30, came to its end: 105 lines ok, 1 failed, 2 prove nothing. The one that failed is a control of the kit, not the package.
([All about it](../../../docs/raw-sources/ms-windows-sandbox-fourth-run.md))

**Shown, for the test package on a Windows that has neither .NET nor `vcruntime140.dll`:**

- It installs, with exactly one firewall rule: its own program, its own port, private networks.
- It starts without administrator rights, with the package's identity, and its window opens. It uses its own .NET, libsodium and `vcruntime140.dll`.
- A made-up iPad's pairing is kept through a crash and a new start, in the package's own `LocalCache\Umbrapen`.
- A forced crash leaves no memory dump, and the control does leave one.
- Uninstalling while it runs leaves no package, program, folder, rule, autostart or list of pairings.

**One thing is left:** Windows' own report about the forced crash, in `C:\ProgramData\Microsoft\Windows\WER\ReportQueue`. What it holds is unknown
`[NEEDS VERIFICATION]`. The run counted it twice, because `All Users` leads to the same folder. Since then such a place counts once.

**`control.plain-data` hasn't been seen to work in the Sandbox yet.** The copy without a package made no folder, most likely because the kit crashed it before it
got that far. Since then the kit waits until Umbrapen has opened its list. No further run is planned for it. In the fourth run, whether uninstalling left that folder is answered all the
same: `left.names` searches the whole drive for files and folders named Umbrapen, and the folder wasn't among the two names. Whether it was there
**before** uninstalling (`present.plain-data`) isn't.

**The earlier runs,** on the same day: in [the first](../../../docs/raw-sources/ms-windows-sandbox-first-run.md), Umbrapen was started with administrator rights
and refused to run, on purpose. [The second and the third](../../../docs/raw-sources/ms-windows-sandbox-second-run.md) stopped at the first start: "Access is denied"
for a second user that the kit had made. Since then the kit tries up to six ways to start it. In the fourth run the first one worked, so the others haven't run.

## The steps

You need the "Windows Sandbox" feature of Windows and the test package (`bash scripts/check.sh package`). Run the commands from the
repository root. The test takes about 16 minutes. Step 6 tries up to six ways to start Umbrapen. A way that Windows refuses costs seconds, and one that
doesn't answer about 2.5 minutes. With the second user's installation and removal, step 6 can take 35 minutes at the very most.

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
   else, close the Sandbox and report it,** with the lines "graphics card:" and "network adapter:". The script then stops by itself, before it installs
   anything. A little later must come `user.administrator=no`. If it says that no way works, close the Sandbox and report the lines above it.
6. Then wait, and **don't click anything.** "Step 3 of 15" and the time show how far it is. You will see:
   - Umbrapen's window opens and closes a few times. That is right.
   - It "crashes" twice, on purpose. A message about the crash may appear.
   - Near the end Windows may show an error that a file is missing. That is the last part.
7. Wait for "Finished. The results are written." If one step hangs for more than 10 minutes, or step 6 for more than 35, go on with step 8.
   The results are written at the start of each step, so what came before isn't lost, and `judge` says at which step it was cut off.
   - **"THE TEST STOPPED EARLY" instead?** Take a photo of the window before you close the Sandbox: the reason's text is shown only there. Then go on
     with step 9. `judge` says at which step it was.
8. Just above "Finished", look for lines with "still there:", and note the names. They are files that were left, and they are shown only here.
9. Close the Sandbox. Windows warns that everything in it will be lost. That is right.
10. Only now: `python agent/packaging/sandbox/kit.py judge`. It refuses while the Sandbox runs. It shows one line for each question, and at the end PASSED or
    FAILED.
    **Don't open anything in the folder `out` by hand.**
11. For another run, delete the folder `agent/artifacts/sandbox` and begin at step 1.

What `judge` prints holds no path and no name, so you can pass it on. The `.wsb` file and what `look` prints hold the path of your
folder: don't paste them anywhere public.

## What a failed line means

- **`network`, `graphics` or `in-folder` failed:** a setting that protects the PC didn't work, and the script stopped there. Don't start
  the Sandbox again before somebody has found out why. For `graphics` it can also be a harmless adapter that the kit doesn't know yet.
- **"proves nothing"** isn't a failure of its own: the line's control failed, so nobody knows. After the first run, `left.pairings` was right only because
  there had never been a list of iPads.
- **`user.way` or `user.administrator` failed:** Umbrapen would refuse to start, so the script stopped before it installed anything.
  The black window says what each way did.
- **`start.way` failed:** no way to start the installed program as an ordinary user worked. `start.way.1` to `.6` say what each gave: `refused-` with Windows' number,
  `no-answer` (it hung), `no-worker` (it wasn't tried, because nothing could take the place of the program that hung), `no-program`, `no-window`, `box` (Umbrapen showed
  a message), `administrator`, `other-user` or `no-identity` (it ran, but not as people run it), `unknown-user` (it ran, but Windows didn't say for whom), or `not-installed` (that user wasn't there, or couldn't install it).
  `refused-80131505` means that nothing came back from inside the package. What didn't need the program was tested all the same.
- **"not tested":** the way that worked can't do it. When only the app's name works, no variables reach Umbrapen, so nothing looks from inside, pairs or crashes. A test
  with such lines never passes.
- **`pen` failed:** Windows makes no pen device in the Sandbox, and the black window shows its error number. Umbrapen makes one at its start and can't run without it. **Then
  failed lines `start.*`, `inside.*`, `crash.*`, `again.*`, `present.*` and `control.*` don't show a fault of the package.**
- **A line `*.autostart` failed:** something is set to start by itself, or a place where that could stand can't be read. For the second, the black window
  says "can't be read". The control has made-up entries in two of the places, not in all of them.
- **`crash.dumps` failed:** .NET wrote its memory dump into a file. **`crash.windows-dumps` failed:** Windows made a crash file of its own, which .NET's
  settings and the missing `createdump.exe` don't stop. Find out what is in it.
- **`install.unsigned` or `install.untrusted` failed:** Windows gave another reason than expected. The black window shows it.
- **`start.kind` or `start.same` failed:** Umbrapen crashed at its first start. The window that you saw may be its message about that.
- **`present.pairings-place`, `present.plain-data` or a line `left.*` about data or pairings failed:** Umbrapen's files weren't in the package's own
  `LocalCache\Umbrapen`, or uninstalling left them. Then the pairings and keys may outlive the program, which must not be
  ([ADR 0020](../../../docs/adr/0020-what-a-release-listens-for.md)), and `PRIVACY.md` is wrong.
- **PASSED, but names are left:** compare the names that you noted with what a clean uninstall may leave. `left.names.windows` says how many of them are
  Windows' own notes about programs, and `left.names.kit` counts the kit's own files, which aren't among them.
- **`vcruntime` or `dotnet` failed:** this Windows has the file already, so the test can't show that Umbrapen works without it. The
  line `inside.vcruntime-file` still says whether Umbrapen used its own.
- **A line that begins with "control:"** says that the search itself doesn't work. Then the line that it belongs to proves nothing.
- **"It stopped at step n":** the script ended early, for the reason named there. Everything after that wasn't tested and counts as one failure. "Windows' number"
  is an error number, and the black window has the text.
- **(missing)** on every line after a certain one, without "It stopped": the results were cut off in a way that the script doesn't know.
- **`control.dumps.before` failed:** a memory dump of the package's crash came only after `crash.dumps` had been counted.

## How it works

| File | What it does |
|---|---|
| `kit.py` | Runs on the PC: makes the kit, checks it, judges the results. It never starts the Sandbox |
| `inside.ps1` | Runs in the Sandbox and refuses to run anywhere else. It looks and writes down, and doesn't judge |
| `parts.ps1` | Its single parts, each of which asks or changes Windows |
| `worker.ps1` | Runs in the Sandbox without administrator rights. It starts the package when `inside.ps1` says so, and for the second user it also installs and removes it |
| `start.ps1` | Starts a program from its file for the worker, also from inside the package |
| `Start.cs` | Starts the worker, either as the same user with a token that has lost its administrator's rights or as another user. Starts an app by its name. Asks Windows for a program's rights and user, and for a pen device |
| `Look.cs` | Finds Umbrapen's window, the package of a process, and the folder that a link leads to |
| `Hook.cs` | Looks from inside Umbrapen, pairs a made-up iPad and crashes it. .NET loads it because a variable names it |

**The PC is safe because** the Sandbox sees two folders only. It can't change the first one, and the second one is empty. It has no
network, clipboard, printer, microphone, camera or graphics card. The `.wsb` file writes each setting out, because several are on without
it ([Microsoft's pages](../../../docs/raw-sources/ms-windows-sandbox-and-signing.md)). The script also tries out three of them: the
network, the graphics card and the folder that can't be changed. Microsoft spells the graphics card's setting in two ways, so the file has
both ([findings](../../../docs/raw-sources/ms-windows-sandbox-local-findings.md)). The first run's Sandbox took
it. The rest of the settings rely on Microsoft's word.

**Each part refuses by itself outside the Sandbox.** Everything in `parts.ps1` that starts, ends, installs, removes or makes something checks first where it runs, and so do
`worker.ps1` and `start.ps1`. The check at the start of `inside.ps1` wasn't enough: on 2026-12-30 a test on the PC called the part that ends every program named
Umbrapen, and the maintainer's own Umbrapen was very probably ended by it. A test that wants to get past the check must replace it, and then loses the parts that end programs too.

**The ordinary user.** The script tries two ways to start the worker, and `user.way` says which one worked: first the Sandbox's own user without
its administrator's rights, and then a second user, `KitUser`, made in the Sandbox and gone with it. It asks the worker the same question that Umbrapen asks, before it
installs anything. What the worker starts has the worker's rights. Straight after the installation the script tries to start Umbrapen from its file, by Windows' command
for looking into a package, and by the app's name, for the first user and then for the second. The first way that works is `start.way`, and the running program itself is asked for
its rights and its identity. ([Why these two](../../../docs/raw-sources/ms-windows-start-as-an-ordinary-user.md))

**The signature.** Windows doesn't install a package without one, or with one that it doesn't trust. So a key and a certificate are
made **inside** the Sandbox, and end with it. Microsoft: "the certificate must be imported into the Local Machine Trusted People
certificate store" ([source](../../../docs/raw-sources/ms-windows-sandbox-and-signing.md)). The other way, `-AllowUnsigned`, wants a special
publisher name (the same source), so it would need another package than the one that the guard checked.

**The results are untrusted.** The judge takes one plain file of at most 8 KB, with exactly the lines it knows, and doesn't show anything else
that is in it. A missing line is a failure. After a stop there are three lines more: the step, a word from a fixed list, and a number of eight digits. The judge
says them in its own words, and a stop is always a failure.

## What it can't show

- **A restart.** Microsoft says that a Sandbox keeps its data through one, but this kit doesn't do it. That nothing starts by itself is read from the lists of what Windows starts, and from 30 seconds of waiting.
- **The Store:** its signature, its delivery and its updates. And no update from one version to the next: there is one version only.
- **A click in the Start menu,** unless `start.way` ends in `activated`. The worker starts the program in another way. It has the package's identity all the same (`start.identity`).
- **An iPad,** the pen's strokes, or a connection. `pen` only says that Windows makes the device. The Sandbox has no network, so the release finds none to listen on.
- **Whether the firewall rule works.** Only that it is there, with the manifest's values.
- **Every kind of crash.** It forces the one that Umbrapen's own handler can't catch. `crash.dumps` is about .NET's memory dump. Windows' own
  crash report stays after uninstalling, and the kit doesn't look into it. `crash.windows-dumps` only looks for files called `.dmp`, `.mdmp` or `.hdmp`, and has no control.
- **That Umbrapen never uses another .NET.** `dotnet` says that there is none here, and `start.dotnet` that it used its own.
  `control.no-dotnet.ran` adds little: a copy without `coreclr.dll` should fail on any PC.
- **The program exactly as people start it, in the lines `inside.*` and `crash.*`:** the hook is loaded then. The lines `start.*` are without it.
- **Everything that is left.** `left.names` counts files with "Umbrapen" in their name. Entries in Windows' logs and in the registry
  aren't searched, except for what starts by itself.
- **Another PC.** The Sandbox is made from the Windows on this PC, so it is the same version of Windows.
