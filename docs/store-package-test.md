# Does the pen work from a Windows package?

The Microsoft Store delivers Umbrapen as an MSIX package ([ADR 0004](adr/0004-release-through-the-stores-open-core-licence.md)).
**Part 1 passed on 2026-12-25: the pen works from a package.** Part 2 isn't done yet.

**The result of part 1** (Windows 11 build 26300, one monitor, an ordinary account, a package from a folder, not from the Store):

- `self`: "Runs from the Windows package UmbrapenPenTestPackage_1.0.0.0_x64__...", "sent 384 samples", "received 387 samples, 363 touching;
  pressure 1 to 1024 (61 levels), tilt -56 to 56 degrees", "PASSED". Outside a package it was the same, but with 384
  received ([target-apps.md](reference/target-apps.md)). The 3 more didn't touch; where they came from wasn't looked into.
- `draw krita`: the maintainer saw the expected lines.
- After "remove" and with developer mode off again, the package, its data and its command were gone, and the number of inbound
  firewall rules was the same as before.

- **[Part 1](#part-1-the-pen-alone), first:** a small tool draws with a made-up pen. About 15 minutes. No iPad, no
  firewall rule for Umbrapen, and your own Umbrapen and its files stay as they are.
- **[Part 2](#part-2-the-whole-program), later,** and only when part 1 passed: all of Umbrapen, with the iPad.
- **Another test,** about the firewall rule that Windows makes from a package:
  [own-network-check.md](own-network-check.md#step-0-by-hand-what-rule-does-windows-make). And
  [the attack test's package](own-network-check.md#the-attack-tests-package), which has the same name as part 2's: Windows takes one of the two.
  That one is a release, has two versions, and also tries an update. **It passed on 2026-12-30:** pairing, drawing and an update that kept the iPad.
  It doesn't replace part 2, which also tries pressure, tilt, undo, the pause key and mirroring.

**What we expected: it works.** A packaged program can run with the same rights as an ordinary one, and Microsoft's pages for the
functions that Umbrapen uses name no exception for packages. None of them promises it either. That is why we tested.
The reasons and sources are under [What Microsoft's pages say](#what-microsofts-pages-say).

## Part 1: the pen alone

**What it changes on your PC:**

| Change | Administrator? | How it goes away |
|---|---|---|
| Developer mode, if it is off | **yes, once: the only step that needs it** | step 10 |
| With developer mode, Windows also installs developer features and **firewall rules for SSH**, a way to reach the PC from the network | the same step | step 10, perhaps not completely: see [below](#developer-mode-look-before-and-after) |
| A command `umbrapen-pen-test`, for your account only | no | step 9 |
| A build in `agent/packaging/store-test/bin/pen`, which git ignores | no | step 9 |

No certificate is added, and nothing goes to the Store.

### Developer mode: look before and after

Developer mode lets Windows take programs from a folder, without a signature. Three things to know ([source][install]):

- **It opens more than this test needs.** It "installs and configures firewall rules for SSH services that allow remote installation of apps". The
  page says in one place that the mode starts such a service, and in another that "Device discovery" does.
- **Leave "Device discovery" and "Device Portal" off.** Device discovery turns the SSH server on, and Device Portal opens the PC too.
- **Turn it off the same day.** While it is on, any program that runs in your account can register unsigned packages, just as
  this test does.

**On the maintainer's Windows 11 nothing of it was left** after it was off again: the SSH services, their firewall rules and the number of inbound rules were
the same as before (2026-12-30). Whether the feature "Windows Developer Mode" stays installed wasn't looked at `[NEEDS VERIFICATION]`, and another version of
Windows can differ. So look before and after. This command only reads, and needs no administrator:

```powershell
Get-Service | Where-Object { "$($_.Name) $($_.DisplayName)" -match 'ssh' } | Format-Table Name, DisplayName, Status, StartType
$rules = Get-NetFirewallRule -Direction Inbound
$rules | Where-Object { "$($_.Name) $($_.DisplayName)" -match 'ssh' } | Format-Table Name, DisplayName, Enabled, Profile
"Inbound rules: $(@($rules).Count)"
```

**Before** (step 2): copy the whole answer into a note. It may already list something, such as `sshd`: that is Windows' OpenSSH server, which
isn't part of developer mode. **It was there before, so leave it alone,** whatever the second look says.

**After** (when step 10 is done): run it again and compare with your note. All the same? Then you are done. If something is new:

1. Check that "Device discovery" and "Device Portal" are off, restart the PC, and look once more.
2. Still there? Open "Windows Defender Firewall with Advanced Security" as administrator, find under "Inbound Rules" the rules that
   are **not** in your note, and choose "Disable Rule" for each. Don't delete them.
3. If a new service still runs, open Settings, **System > Optional features**, and remove "Windows Developer Mode", if it is listed. Don't
   remove "OpenSSH Server".
4. Write down what stayed. If only the number of rules differs, write that down too: other programs add rules as well.

### The steps

1. Open PowerShell from the Start menu, the normal way, **not** as administrator. Go to the repository's folder with `cd`.
2. Take the first look, with the command above. Copy the answer into a note.
3. Open Settings, search for "Developer Mode" and **write down whether it is on or off.** Turn it on, and nothing else on that page. (On Windows 11
   25H2 and later it is under **System > Advanced**, in the part **For developers**.)
4. Build the package. You should see "Ready:" at the end.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare
   ```

5. Register it. Read what it says, type `yes` and press Enter. You should see "Done."

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 register
   ```

6. Type `umbrapen-pen-test self` and press Enter. Then don't touch the mouse, the keyboard or the window that opens until it closes. **Write down every line that it
   shows.**
7. Open Krita with a blank picture and a brush that reacts to pressure, such as Ink.
8. Go back to PowerShell and type `umbrapen-pen-test draw krita`. Click Krita's title bar within 30 seconds, then don't touch
   anything until it is done. **Write down the lines in PowerShell, and what you see in Krita.**
9. Remove it. Type `yes` and press Enter. You should see "The program is gone: UmbrapenPenTestPackage."

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 remove
   ```

10. If developer mode was off in step 3, turn it off again, **today**. Then take the [second look](#developer-mode-look-before-and-after).

**What you should see.** In steps 6 and 8 the first line must be:

```text
Runs from the Windows package UmbrapenPenTestPackage_1.0.0.0_x64__...
```

**Does it say "No package"? Then stop:** you ran an ordinary copy, and the result says nothing. After that line, `self` should say
"sent 384 samples", a line of what arrived, and "PASSED". Outside a package it was 384 of 384
([target-apps.md](reference/target-apps.md)). In Krita you should see a line that goes thin, thick, thin, and an even one. The third,
very light one may be invisible with some brushes.

| Result | What it means for the release |
|---|---|
| `self` says PASSED, and Krita shows the lines | **The biggest unknown is gone.** The Store stays the way. Go on to part 2 |
| `self` says PASSED, but Krita shows nothing | The package may inject, so something else is wrong. Do step 8 once more, and then with the ordinary copy |
| `self` shows an error or differences | Run the ordinary copy to compare: `dotnet run --project tools/PenTest -- self` in the folder `agent`. If only the package fails, ADR 0004 needs a new decision: try `inputInjectionBrokered`, or offer a signed download beside the Store |
| "needs the main monitor to be the leftmost and topmost one" | Says nothing about packages. Change the order of the monitors in Windows' display settings, or use one |
| "covered", "in front" or "stopped" | Something got in the way. Do the step again |
| The command isn't found | The package isn't registered, or its command is switched off: search for "App execution aliases" in Settings. Write it down |
| The text doesn't appear in PowerShell, or a second window shows it and closes | The command works differently than expected. Write it down: the result can't be read this way |

Part 1 doesn't try undo, the hotkey, the tray icon, the network, saved files or mirroring.

## Part 2: the whole program

**Only after part 1 passed.** Every command here ends with `app`. Plan about 45 minutes. You need the iPad, the Pencil and Krita.

**What it changes on your PC:**

| Change | Who does it | Administrator? |
|---|---|---|
| A program "Umbrapen package test" in your Start menu, for your account only | the script, after you type yes | no |
| A build of Umbrapen in `agent/packaging/store-test/bin/app`, which git ignores | the script | no |
| Developer mode, if it is off | you, by hand | **yes, once** |
| With developer mode, developer features and **firewall rules for SSH** ([what to know](#developer-mode-look-before-and-after)) | Windows, by itself | the same step |
| A firewall rule for the test program. **It replaces the rule of your ordinary Umbrapen** | you, with `scripts/firewall-allow.ps1` | **yes** |
| A new name for your folder with paired iPads and settings, so that the test can't change them | you, by hand | no |

### Get ready

1. Quit Umbrapen: right-click its icon near the clock and choose "Quit".
2. Take the first look and turn on developer mode, as in part 1, steps 1 to 3. Write down how it was.
3. Press Win+R, type `%LOCALAPPDATA%` and press Enter. A folder opens.
4. Find the folder `Umbrapen` in it and rename it to `Umbrapen-before-test`. No such folder? Then go on.
   - **Are both folders there already? Then stop:** an earlier test wasn't undone. Don't rename or merge anything. First do steps 6 and 7
     of [Undo everything](#undo-everything), and then begin here again.
   - **Don't give the folder its old name back before `remove app`** (step 2 of "Undo everything"). The test would then change your own
     iPads and settings.
5. Open PowerShell from the Start menu, the normal way, and go to the repository's folder with `cd`.
6. Build the page for the iPad: in the folder `web`, run `pnpm install --frozen-lockfile`, then `pnpm build`. Go back with `cd ..`.
7. Build the package. You should see "Ready:" and a folder. Keep this window open.

    ```powershell
    powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare app
    ```

8. Register it. Read what it says, type `yes` and press Enter. You should see "Done."

    ```powershell
    powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 register app
    ```

9. Open a second PowerShell with "Run as administrator" and go to the repository's folder with `cd`.
10. Let the iPad in. Use the folder that step 7 showed, with `\Umbrapen.exe` at the end. You should see "Done:". Close this window.

    ```powershell
    powershell -ExecutionPolicy Bypass -File scripts\firewall-allow.ps1 -Program <that folder>\Umbrapen.exe
    ```

### The test

Write down **yes**, **no** or what you saw, for each number. If the pen doesn't work, still do the rest.

1. Open the Start menu, type "Umbrapen package test" and start it **from there**. Started from the folder, it isn't a package,
   and the test proves nothing. *Does the window open? Is there an icon near the clock?*
2. Look at the list of iPads. *Is it empty?* It should be: the package has a folder of its own. **Does Umbrapen say instead that Windows didn't say clearly
   where its files are? Then stop,** write it down and go to [Undo everything](#undo-everything).
3. Press "Add iPad" and scan the code with the iPad. *Does the page open on the iPad?* If Umbrapen names Windows Firewall
   instead, write down its exact words.
4. Allow the iPad on the PC. *Does the window say that it is connected?*
5. Open Krita and make a new picture. Draw a line with the Pencil. *Does the pen draw?*
6. Draw one line, light at first and then hard. *Does it get wider or darker?* (Use a brush that reacts to pressure.)
7. Choose a brush that reacts to tilt. Draw upright, then with the Pencil lying flat. *Does the line change?*
8. Draw a line, then tap with two fingers on the iPad, or press Undo on its bar. *Is the line gone?*
9. Press Ctrl+Alt+P while Krita is in front. *Does the pen stop?* Press it again. *Does the pen draw again?*
10. This step sends a picture of your real screen to the iPad. **Close anything private first; doing this step is your OK for today.**
    Right-click the icon near the clock and choose "Show the main monitor on the iPad". Say yes on the PC. *Does the iPad show
    the screen?* Draw a line. *Does the pen draw?* Stop mirroring again.
11. Leave the page open on the iPad. Quit Umbrapen from its icon, wait 10 seconds, and start it from the Start menu again. Wait up to half a
    minute. *Does the iPad connect without a new code?*
12. Quit Umbrapen from its icon. *Is the icon gone?*
13. Open `%LOCALAPPDATA%\Packages` and in it the folder whose name begins with `UmbrapenPackageTest_`. *Are `devices.dat` and `events.log` in its folder
    `LocalCache\Umbrapen`?* Don't open them.
14. Go back to `%LOCALAPPDATA%`. *Is there a new folder `Umbrapen`?* There must be none: the package may never write there.

### Undo everything

1. Quit Umbrapen from its icon, if it runs.
2. In the first PowerShell window, run:

    ```powershell
    powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 remove app
    ```

3. It says where the test kept its files. **Write all three answers down.** They should be yes, yes and no: Umbrapen chooses the place itself, but only a real
   package shows that Windows leaves the files there.
4. Type `yes` and press Enter. You should see "The program is gone: UmbrapenPackageTest." **This doesn't show that Windows deletes the files,**
   because the script deletes what Windows left. The [test on a clean Windows](../agent/packaging/sandbox/README.md) shows it, in its lines `left.*`.
5. Open the Start menu and type "Umbrapen package test". It should find no program.
6. Open the folder `%LOCALAPPDATA%` again, as before. If there is a new folder `Umbrapen`, rename it to `Umbrapen-from-test`, delete nothing, and
   write it down: it is from the test, or yours if you started your ordinary Umbrapen after step 4 of "Get ready".
7. Rename `Umbrapen-before-test` to `Umbrapen`.
8. Open PowerShell with "Run as administrator", in the repository's folder, and take the rule away:

    ```powershell
    powershell -ExecutionPolicy Bypass -File scripts\firewall-remove.ps1
    ```

9. For your ordinary Umbrapen, run `scripts\firewall-allow.ps1` again with the path of its `Umbrapen.exe`.
10. If developer mode was off before, turn it off again, **today**. Then take the [second look](#developer-mode-look-before-and-after).

### What the result means for the release

| Result | What it means |
|---|---|
| Everything works | A signed package from the Store still has to be tried once, with a private audience |
| The iPad is connected, but the pen doesn't draw, or without pressure or tilt | Part 1 passed, so the package may inject. First compare with the ordinary build |
| Undo fails, the pen works | `SendInput` differs in a package. Not a reason to stop: undo can be left out of the first release |
| The iPad doesn't find the PC | Check the rule (step 10) and try again |
| The iPad needs a new code after step 11 | The list of iPads or its key isn't kept. That must be solved before a release |
| Ctrl+Alt+P fails | Pausing by key is a safety feature. That must be solved before a release |
| Mirroring fails | It must be solved before the first release, which has mirroring (decided on 2026-12-25, [ADR 0020](adr/0020-what-a-release-listens-for.md)). It doesn't stop the work on the pen's part |
| The test's files were in the usual folder, or not in `LocalCache\Umbrapen` | Umbrapen didn't see its package, or Windows redirects the files. Uninstalling may leave keys behind. That must be solved before a release ([ADR 0020](adr/0020-what-a-release-listens-for.md)) |
| Umbrapen says that Windows didn't say clearly where its files are | It can't start from a package at all. That must be solved before a release |

## What may stay after either part

Lines about the installation in Windows' own event logs `[NEEDS VERIFICATION]`, the ordinary build output (`bin`, `obj`) in the
repository, and perhaps something that developer mode installed. No service or firewall rule for SSH was left on 2026-12-30, and the
[second look](#developer-mode-look-before-and-after) tells. Don't delete the repository's folder before `remove`: Windows would
point at nothing.

## What these tests can't show

- **Loose files aren't a Store install.** Microsoft calls registering a folder "development mode" and recommends that "the final
  validation be performed on a packaged app that is signed" ([source][install]). Different are at least: the folder (the Store's is
  `WindowsApps`, locked and read-only, [source][data]), the signature, the updates and the review.
- **They are development builds,** as the test was written before a release could listen (it does since 2026-12-29, for the app alone).
  A release does some things otherwise: nothing connects after a start until "Connect iPad" is clicked, and it has no page for Safari.
- **They use the .NET that is installed on this PC.** A package for other people must bring its own .NET, and the Visual C++ files
  that `libsodium` needs (`DEPENDENCIES.md`).
- **The crash message** isn't tried. See the table below.

## Ways to install a package for a test

| Way | Certificate | Administrator | How close to the Store |
|---|---|---|---|
| **Register a folder** (these tests) | none | not for the package; once for developer mode | Has a package's identity and rights. No signature, no locked folder |
| Unsigned package, `-AllowUnsigned` | none | yes, for a package with a program in it | A little closer: a real package file |
| Self-signed certificate | added for **every user of the PC** | yes | Closer: signed and installed |
| Store, private audience | the Store's | no | The real thing. Needs a developer account and Microsoft's review |
| Store, package flight | the Store's | no | The same, but only after a first submission was published |

All from [this source][install]. So: these tests first, then a private audience. The certificate gives little in between.

## What Microsoft's pages say

**Rights.** A full-trust packaged program "runs with an integrity level of *medium*", not in an AppContainer, "with the same
permissions as a standard desktop app" ([source][trust]). It must declare `runFullTrust`, and the tests declare nothing else.

**The pen.** The pages for `CreateSyntheticPointerDevice`, `InjectSyntheticPointerInput` and `SendInput` don't mention packages or
capabilities. The same search on another page did find them ([the search and its control][trust]). `SendInput` depends on the integrity
level, which is the same.

**`inputInjectionBrokered`** is required for the WinRT `InputInjector` ([source][trust]). No page says that the Win32 functions need
it, so the tests leave it out. Whether they do `[NEEDS VERIFICATION: part 1]`. One page adds that on a PC such input "will only be
received by processes in the same App Container", which would make it useless for us.

**The command** `umbrapen-pen-test` is an app execution alias for the console, declared the way Microsoft's own Windows Sandbox does it
([source][alias]). The tool's first line comes from `GetCurrentPackageFullName` ([source][alias]).

| Part of Umbrapen | In a package | Source |
|---|---|---|
| Pen, `SendInput` | Expected the same. No page says so directly | [trust] |
| Files in local application data | **Differs.** New files go to a private folder; files that exist already in the usual folder are opened and changed there. Another page says that full-trust programs write to the usual folder. **So Umbrapen doesn't rely on either:** in a package it uses the package's `LocalCache\Umbrapen` itself (`OwnFolder.cs`, [ADR 0020](adr/0020-what-a-release-listens-for.md)) | [data], [family] |
| Key protection (DPAPI) | Expected the same: it depends on the user, and the page names no packages. After uninstalling, the package's files should be gone, so every iPad pairs again | [data], [trust] |
| Firewall rule | **Differs.** The package's rule is accepted in a Store install since 2026-12-30, reviewed for security on that day; a real Store install is still unseen: [ADR 0012](adr/0012-when-and-where-the-agent-listens.md#the-firewall-rule-of-a-store-install) | [firewall] |
| Start at login (Umbrapen has none yet) | Differs: a `startupTask` in the manifest, active after the first start. The user can turn it off in Task Manager, and then the program can't turn it on again | [firewall] |
| A second copy that Umbrapen starts (the crash message, `--after-problem`) | **Unknown.** By default, a process that a packaged program starts runs outside the package. So the first copy tells it the package's family name, and it finds the same event log either way. Outside the package its "Start again" says "Windows couldn't start Umbrapen. Please open it yourself.", because a copy started from there would be an ordinary one, with other files. No page says whether the package's own program is an exception | [data] |
| Showing the running copy at a second start | Unknown: no page read names events between processes `[NEEDS VERIFICATION]` | - |
| Ctrl+Alt+P, tray icon | Expected the same: their pages don't name packages | [trust] |
| Mirroring (Desktop Duplication) | Expected the same: its page doesn't name packages | [trust] |
| Umbrapen's own folder | Differs in the Store: read-only, and its path has the version in it | [data] |

## What Microsoft wants to know at submission

From [this source][policies]:

- **`runFullTrust`** is a restricted capability: say why Umbrapen declares it and how it is used, in detail. Without approval the
  submission fails.
- **Input:** no policy names injected input. Ours to explain, under "supported methods" (10.2.8) and "security of the device" (10.2):
  the pen uses Windows' documented functions, only after the user allowed that iPad, with a visible icon, a pause key, and no
  way into administrator windows.
- **The port:** no policy names one either. Explain that it is open only while the user connects an iPad, on private
  networks, to devices of the same network.
- **Testing** (10.3): a reviewer needs an iPad and our app, or another way to see that it works. This is the likeliest reason for a refusal,
  so send a video and clear steps in "Notes for certification".
- **The iPad app** must be named at the beginning of the description, because Umbrapen needs it.
- **A privacy policy** is required, also when nothing is collected (10.5.1).

[trust]: raw-sources/ms-msix-full-trust-and-injection.md
[data]: raw-sources/ms-msix-app-data-and-processes.md
[family]: raw-sources/ms-package-family-name-local-findings.md
[install]: raw-sources/ms-msix-ways-to-install.md
[alias]: raw-sources/ms-msix-alias-and-identity.md
[firewall]: raw-sources/ms-msix-firewall-and-startup.md
[policies]: raw-sources/ms-store-policies-input-and-network.md
