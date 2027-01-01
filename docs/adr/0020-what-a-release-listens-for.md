# 0020. A release listens for the pen and for the picture of the screen, and for nothing else

- Status: **Accepted** (2026-12-25). **The pen's part is built since 2026-12-29** (the plan, steps 7 to 9). It was reviewed on that day before it was merged (two security reviews and a re-review, nothing critical or important), and part A of the attack test passed on it afterwards. **Since the same day a release also asks the question about mirroring and has its sign** (step 15), with the two rows about the pause and the window, which are built in every build, **and it shows the screen at `/mirror`** (step 16, reviewed for security on that day, too). That round of part A was run before a release had `/mirror`; part A with it passed on the same day, after the review of mirroring as a whole (steps 19 and 21). In place of part B, one short test by hand passed on 2026-12-30 (below). **Since that day a Store install accepts the firewall rule of its package** (ADR 0012, condition 6), reviewed for security on that day, too. The conditions under "Before anyone else gets a release" still hold.
  Rows marked **M** were put to the maintainer one by one (the plan, part 7). They also said yes to 0018, to count once its own security review has passed
- Deciders: the maintainer
- Carries out "What a release of the PC program must gain" of [0019](0019-native-app-through-testflight.md). Builds on
  [0011](0011-security-model-noise-pairing-and-limits.md) and [0012](0012-when-and-where-the-agent-listens.md), whose conditions all
  still apply, on [0016](0016-live-mirroring.md), whose rules for mirroring stay but for the two rows below that say so, and on [0018](0018-waiting-for-a-paired-ipad.md), whose
  own security review took place on 2026-12-26. It replaces 0018's "A release opens nothing", for a release 0018's row "At the start", and 0019's "no `/mirror`"
- The plan, the steps and each decision with its price: [`release-listener-plan.md`](../release-listener-plan.md)

## Context

When this was decided, only development builds listened, because their listener also serves the Safari page, which somebody on the
network could change (threat 14). A release threw instead. The native app is a release's only client, and it
needs no page: address, port and secret are in the pairing code.

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| What it answers | **The WebSocket at `/pen`,** which pairing uses too, **and the one at `/mirror`,** only while an offer waits after a yes on the PC, and only for the address of the open pen session. Every other request, `/mirror` without an offer included, gets one empty 404, and the connection closes | A path for pairing: one more to guard. Closing without an answer: the attack test couldn't tell who got through | The reasons that 400, 403 and 503 gave | — |
| At the start (**M**) | **The port stays closed until somebody clicks "Connect iPad", then for 10 minutes, or "Add iPad"** | 10 minutes at each start, as in development builds: strangers reach the listener, and a stolen iPad that is still paired connects, with nobody asking for it. 2 minutes: the same, shorter | One click on the PC per start | Umbrapen starts with Windows, or people find the click annoying |
| Where the page goes | **Left out of the program when it is built,** and so are the code as a web address and the delay table | A switch: a mistake or a start option could turn it on | Testers can't look at delay figures | — |
| One listener or two | **One, in both kinds of build,** from which a release leaves parts out | A second listener for the release: daily use would test the other one | Conditions in the code, and tests that run in both kinds | — |
| What reads the first request | **Kestrel** | Our own reader before .NET's WebSocket: new code where strangers send. Plain TCP: the smallest surface, but a new transport in the app | A large library, most of it unused. A hole in it is ours to ship a fix for | USB or UDP is built, or a hole in Kestrel reaches us |
| .NET | **The release brings it along,** in the Store and as a download | The installed one: two installers with administrator rights, and for a Store package no way was found ([source](../raw-sources/dotnet-websocket-stream-and-runtime-updates.md)) | Microsoft's own updates. We must notice each fix and ship it, and old copies can't be switched off | Windows brings .NET 10 itself, or the Store offers it to packages |
| A serious fix in .NET that reaches us (**M**) | **A new version is submitted within 7 days.** Otherwise the download is taken down and testers are told | No promise | A small regular duty, also in holidays and illness. The Store's own time comes on top | It can't be kept |
| The code (**M**) | **Plain text, as 0019 decided, also if the Camera app offers a web search for it.** The words beside it say to scan it inside the app | Stopping for another form: a change in the core and a new app build | **Accepted:** somebody who taps such a search sends the secret to a search engine. It works once and for 2 minutes, and still needs "Allow" | — |
| Browsers | **Refused by `Origin` and `Host`,** as today. No page that a release serves has the allowed origin | A header of our own: the app would need a new version, and it would stop nobody else | A program that isn't a browser can send the same, and so can a page from whoever took over the PC's address. The key stops them | — |
| Limits | **As they are,** 12 connections and 4 WebSockets per address included. An iPad with the picture uses two of the 4 | 6: little gain, because one device can claim several addresses, and the Safari page may need more | Nothing limits new connections in a second | The attack test's flood from the same network misses its limits, or two drops within 10 s keep the picture away |
| Mirroring (**M**) | **In the first release.** The pen's path is finished and reviewed first; mirroring joins with a security review of its own; nobody gets a release before both are done | The second release, as this record first proposed: testers couldn't try it until then | A later first release, and a mistake in it can show somebody's screen | — |
| How mirroring starts in a release | **From the window or the tray menu, by the question on the PC each time** | A start option or a saved setting: neither is an agreement | A trip to the PC for each start | — |
| After mirroring's pause (**M**) | **It ends after 10 minutes more, in every build,** so 20 minutes after the last touch at the latest. Replaces 0016's 60 minutes | 60 minutes: the app keeps the iPad awake, so one left on a table stays open for whoever picks it up | After a longer break, one more trip to the PC | — |
| Weak Wi-Fi (**M**) | **The first release may go out without lower picture quality.** It is measured on weak Wi-Fi first, and built if the pen's network time (p95) rises by over 5 ms there. **Changed on 2026-12-30:** it isn't measured before the first release | Building it in any case | Fewer pictures a second on weak Wi-Fi | That figure |
| An iPad's `key_id` (**M**) | **It stays the same and readable, so an iPad can be recognised again,** in the first release. The privacy text says so | A new handshake on both sides now | A change later is harder: PCs and iPads that know only the old way are out there | A new handshake is made anyway |
| Umbrapen's window in captures (**M**) | **Kept out from the mirroring question until mirroring is over,** besides the code and "Allow". Replaces the decision of 2026-12-23 | For the whole run, as with today's start option: a release always offers mirroring, so the window would be missing from every screenshot | — | — |
| Memory in Windows' crash reports | **Left out in every build,** because it holds keys, not only pictures. If Windows refuses, there is no mirroring and the pen works. **A release also leaves out .NET's `createdump.exe`** (2026-12-27), because the variable `DOTNET_DbgEnableMiniDump`, set for a whole PC, could have it write the memory into a file past that flag; development builds use the installed .NET with its own copy and stay as they are. Tried on 2026-12-30 in Windows Sandbox, with the variable set: a forced crash of the package left no dump, and the same crash of a copy with `createdump.exe` left one ([first](../raw-sources/ms-windows-sandbox-first-run.md) and [fourth run](../raw-sources/ms-windows-sandbox-fourth-run.md)). Windows' own report about that crash stays on the PC after uninstalling, and what it holds is `[NEEDS VERIFICATION]` | In development builds only, as now | A report says less about a crash | — |
| Where the files are (**M**, 2026-12-28) | **A copy in a package keeps everything in the package's own folder,** `%LOCALAPPDATA%\Packages\<family name>\LocalCache\Umbrapen`, so uninstalling deletes the pairings and their keys. **`LocalCache`, because [Windows doesn't back it up](../raw-sources/ms-package-data-folders.md)** (2026-12-29). A folder of our own in it, because redirected files seem to go to `Local` and `Roaming` beside it. Any other copy keeps them in `%LOCALAPPDATA%\Umbrapen`. Umbrapen asks Windows once, at the start (`GetCurrentPackageFamilyName`, `OwnFolder.cs`), because [Microsoft's pages](../raw-sources/ms-msix-app-data-and-processes.md) disagree on whether Windows redirects files. **Only the answer "no package" (15700) means the usual folder. Any other one, and Umbrapen doesn't start.** Nothing is moved from one to the other. [What was read and seen](../raw-sources/ms-package-family-name-local-findings.md). **Shown in Windows Sandbox on 2026-12-30** ([fourth run](../raw-sources/ms-windows-sandbox-fourth-run.md)), with the test package and a made-up iPad: Windows leaves the list where Umbrapen writes it, and uninstalling deletes it. An update from one version to the next kept a real iPad's pairing on 2026-12-30, with the attack test's package from a folder ([the short test](../own-network-check.md#the-attack-tests-package)). Not shown: the same with the Store's update, and that nothing is written beside it while the package is installed (that check's control failed) | Leaving it to Windows. `LocalState`: Windows backs it up to the cloud, so `events.log` would leave the PC, and a `devices.dat` that comes back could let a removed iPad in again. The usual folder when the answer isn't clear: keys that uninstalling leaves behind. WinRT's `ApplicationData`, which would say the folder itself: it needs another target framework | Changing from one kind of copy to the other means pairing again. The folder's path is put together by us | The trial shows another place, or Windows stops people from starting Umbrapen |
| Proof | **A guard on the very package that is uploaded:** forbidden marks; the only paths, options and files allowed, in every DLL; no path of the building PC; no start option, made-up picture or timing of mirroring; one way to capture and one place that turns it on, only together with the question and the sign; the listener's tests on the same DLLs | Searching for forbidden names alone, as now: it misses what nobody thought of | Longer checks | — |

## Before anyone else gets a release

1. The own-network check is in it, and conditions 1 to 6 of ADR 0012 are met. Parts A and B of the attack test have run again on
   the whole release, now with a flood from the same network and with `/mirror`. **Changed on 2026-12-30 by the maintainer, for the first release
   only:** part A did (2026-12-29). In place of part B one short test with the iPad passed on 2026-12-30. The maintainer's yes of condition 6 came on the same day, and the security review of the change that followed found nothing critical or important. A package with the real Store signature is still unseen. The rest of part B is
   dropped and the risk accepted, to be looked at again if testers report trouble or the listener changes ([ADR 0012](0012-when-and-where-the-agent-listens.md#the-firewall-rule-of-a-store-install), at its end).
2. Three security reviews find nothing critical or important: of the listener, of 0018, and of mirroring in a release.
3. The coverage-guided fuzzer has had its long run on the release's code (ADR 0011, condition 3). **Done on 2026-12-31,** nothing found
   ([the run](../../agent/tests/Fuzz/README.md)).
4. The Camera app has been tried once on a made-up code of a release, and what it offers is noted. **Done on 2027-01-01:** it offers to search the web for the
   whole code, which is the accepted risk in the row "The code".
5. The maintainer has paired and drawn with a release on their own PC, and has gone through 0016's steps by hand with the app and the real screen.
   **Changed on 2026-12-30 by the maintainer, for the first release only:** stopping from the iPad, removing it, quitting,
   and stopping while the Wi-Fi is gone aren't repeated on a release. Automatic tests cover the PC's side; in a development build, a stop from the iPad and a
   connection that didn't come back are on record. **The accepted risk:** a release, or the iPad's side, could behave differently; the maintainer alone has
   the first copy from the Store.
   **The rest was done by hand on 2027-01-01,** with a development build, which the maintainer accepted as enough: the pause after 10 minutes without a touch
   and the end after 10 more, a full-screen video, and the iPad's app switcher and unlocking while the screen shows
   ([what came out](../release-listener-plan.md#what-step-20-showed)).
6. A check for fixes of .NET, NSec with libsodium and QRCoder runs once a week, the maintainer has subscribed to `dotnet/announcements` (all
   of it, because its security notices can't be had alone), and the way to ship a fix has been tried once.
   **Changed on 2026-12-30 by the maintainer:** that trial needs a copy from the Store to update. So it is the first update of the Store's copy, while only the
   maintainer has it, and before any tester gets one.
7. The package names one exact version of .NET, and it is the one that the tests ran on.

**Before any paid release:** an outside expert reviews the handshake, pairing and envelope (ADR 0011).

## Consequences

- **"Only our app" means "only a device with a key".** The network can't tell programs apart. A stolen iPad has a key until it is
  removed.
- **Every copy of the program can now show a screen.** An iPad that is taken while the picture runs, or up to 20 minutes after its last touch, gives its
  holder that screen and the PC, until somebody there ends it or locks the PC (0016).
- **A Store copy and an ordinary copy can run at the same time,** because each has its own files and its own signal to show the window. Ctrl+Alt+P
  belongs to the one that started first, and the port to the one that opened it first (a release opens it only after a click); the other says that another
  program uses it. Both have a pen. Nothing refuses the second one: only the Store version is offered to others.
- Someone who disturbs the pictures' connection also holds up the pen, for a minute at most each time, because the pen waits until the picture is back.
  They can do it again after each return.
- The app speaks unencrypted WebSocket with Noise inside. Apple's rule against plain http doesn't cover the Network framework, and
  the review guidelines name no protocol ([source](../raw-sources/apple-ats-and-network-framework.md)). How a reviewer decides is
  `[NEEDS VERIFICATION]`.
- Anyone on the network can see that Umbrapen is used, and recognise an iPad by its `key_id`, as today.
- Threat 14's page is gone for everyone who uses a release. The Safari page stays what it was: a tool for development.
