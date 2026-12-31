# 0012. When and where the agent listens

- Status: **Accepted** (2026-12-22, by the maintainer)
- Deciders: the maintainer
- Builds on: [0010](0010-transport-websocket-then-udp-then-usb.md) and
  [0011](0011-security-model-noise-pairing-and-limits.md), whose conditions still apply
- Facts: [`docs/raw-sources/windows-network-category-and-firewall.md`](../raw-sources/windows-network-category-and-firewall.md)

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| When it listens | **Only when needed:** from "Add iPad" until the code expires, the user cancels or pauses, or the iPad has been gone for 10 minutes, 2 after a lock or a sleep (2 until 2026-12-28, [below](#longer-after-a-lost-connection-2026-12-28)). An earlier iPad's time goes on through "Add iPad": cancelled in its minute 5, the port stays open for it until minute 10 | The whole time it runs | The iPad can't start a connection by itself. The Safari page forgets its key when it reloads, so it needs a new code anyway | The native app, which remembers its key |
| After a pause (added 2026-12-22, by the maintainer) | **Resuming opens the port again, for up to 2 minutes,** when an iPad was connected at the pause. It comes back with the key it has, without a new code or Allow | A new code after every pause, as first built | "Add iPad" is no longer the only thing that opens the port: the pause shortcut, the tray menu and the window's button do too | — |
| At the start and on "Connect iPad" (added 2026-12-22) | See [0018](0018-waiting-for-a-paired-ipad.md): **10 minutes, for iPads that are already paired.** Every other condition here still applies | — | — | — |
| On a public network | **It doesn't listen.** The window says so, with a button that opens Windows' network settings | Changing the setting for the user: it affects the whole PC | One step more | — |
| Windows Firewall | **A script that the user reads and runs once as administrator.** It allows only the agent's program, one TCP port, private networks and the local subnet. A second script removes the rule | Windows' own pop-up | A manual step until there is an installer | The installer does both |

## Longer after a lost connection (2026-12-28)

**Decided by the maintainer on 2026-12-28:** after a lost connection the PC waits **10 minutes** instead of 2 for the paired
iPad, as long as "Connect iPad" waits (ADR 0018). The same after the iPad says goodbye, which the app does when it leaves
without showing the picture. **Why:** the maintainer closed the app, opened it again after the 2 minutes, and nothing
connected.

**The first 2 minutes are as before; a lock ends the rest.** A lock, another user, a sleep, a stall of over a second or the
secure desktop of an administrator prompt ends the time beyond 2 minutes for good, by the signal that ends the wait of
[ADR 0018](0018-waiting-for-a-paired-ipad.md). So on a locked PC the port is open for at most 2 minutes after the iPad left,
and after unlocking nothing opens without a click. An iPad that connects after such an end and before the next look is cut, as
in ADR 0018's row of 2026-12-26. An iPad that leaves while the PC is locked has 2 minutes.

**Still 2 minutes:** after a pause (the row above), for an iPad that was just paired and hasn't connected yet, and a pairing
code's life. Mirroring keeps its own times (ADR 0016): an iPad away for over a minute is asked about on the PC again.

**The price:**

- While nobody locks the PC and it stays awake, the port stays open 8 minutes longer to the home network after an iPad has
  left. In that time a paired iPad, also a lost or stolen one, finds it open.
- An administrator prompt is short and common, and ends the longer time too. Then it is one click on "Connect iPad".
- **A device in between** ([`find-the-pc-again.md`](../find-the-pc-again.md), "What is left for a device in between") gets no new
  way in. While the app is open it could already hold the port open without end. Now one passed-on connection every 10 minutes
  is enough, and the port stays open 10 minutes after the last one.
- The window says "Waiting for your iPad" in that time. **Decided by the maintainer on 2026-12-28:** it offers "Stop
  waiting" there, as after "Connect iPad" ([0018](0018-waiting-for-a-paired-ipad.md)), also in the 2 minutes after a pause.
  It closes the port at once and forgets every iPad that was waited for, so only a click opens it again.

## Consequences

- **The rule must exist before the first listen.** When the user cancels Windows' pop-up, or isn't an administrator,
  Windows creates block rules, and those win over an allow rule. The agent therefore checks for its rule first, and
  doesn't listen without it. Reading the rules needs no administrator rights (`FirewallTests`, 2026-12-22).
- **With several private networks it doesn't listen,** and the window asks the user to disconnect the others. A choice
  in the window can come later.
- **The agent binds to one address,** that of the adapter on the private network, and never to all of them. A VPN can
  hold the PC's default route, so the default route alone doesn't tell which adapter the iPad can reach.
- **After a pause** the port opens only on the address and subnet it had, after the same network and firewall checks,
  and only for an iPad that is still paired. Another private network that gives the PC the same address and mask is
  noticed when Windows gives it another id `[NEEDS VERIFICATION: when Windows does, and how soon]` (N5 in
  [`own-network-check.md`](../own-network-check.md)); otherwise it isn't. Another paired device can connect in that time too. An iPad that wasn't
  back yet when the user paused again may still come back after the second pause.
- Windows' category says nothing about which ports the firewall leaves open, so both are checked.
- Tests listen on the loopback address only.

## The firewall rule of a Store install

- Status: **Chosen on 2026-12-25 by the maintainer, who said yes to it on 2026-12-30** after seeing the results (condition 6 below). The
  program takes the wider rule in a package from the Store since the change of that day. **Its own security review on the same day found
  nothing critical or important.** A package with the real Store signature is still unseen, and none may be uploaded yet. Every other part of this ADR holds as it is.

**The problem.** A package's manifest can ask for a firewall rule, but such a rule has no field for who may connect
([`ms-msix-firewall-and-startup.md`](../raw-sources/ms-msix-firewall-and-startup.md)). So a Store install would lack the limit
to the local subnet that this ADR and ADR 0011 ask of the rule, unless Windows itself fills in LocalSubnet, which no page
says `[NEEDS VERIFICATION]`. Not known either: whether Windows makes the rule when a user without administrator rights
installs the package `[NEEDS VERIFICATION]`.

**What the program does itself, in every build.** Since 2026-12-29 a release has the same listener as a development build, without the
page ([ADR 0020](0020-what-a-release-listens-for.md)). The listener closes every connection whose sender isn't on the local subnet
(`Admit` in `agent/src/Network/OwnNetworkTransport.cs`, with `agent/src/Network/LocalSubnet.cs`), before it handles anything it sent. The
subnet is that of the one adapter it listens on (`Start` in `agent/src/App/ConnectionParts.cs`). Umbrapen also refuses to listen behind a
rule that is wider than the local subnet (`Firewall.Check`). Until 2026-12-30 that held for the manifest's rule in a Store install too; now
that one form is accepted there.

| Option | What it costs |
|---|---|
| **Accept the wider rule,** in the private profile and for the one port, because the program checks the sender too. **Condition:** the release's own listener makes the same check, with a test (so since 2026-12-29) | One of two layers. An IPv4 sender that is routed to the PC, from another subnet or through a VPN, gets as far as Windows' network code and Kestrel's accept before the program closes the connection. ADR 0011's condition and `Firewall.IsNarrow` change |
| **Ask for administrator rights,** to make the narrow rule | An administrator prompt, and a small program with those rights to secure. Not only once: the Store's folder has the version in its name, so a rule for the program's path stops fitting at each update. The Store doesn't take "apps that require elevation for any part of their functionality" ([`ms-msix-app-data-and-processes.md`](../raw-sources/ms-msix-app-data-and-processes.md)) |
| **Another way to install:** our own installer, which makes the narrow rule | What ADR 0004 rejected: a paid certificate, warnings at first, and updates of our own to secure |

### Chosen: the first option

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Who keeps senders from outside away in a Store install | **Umbrapen itself.** It closes every connection from outside the own network, without an administrator prompt | Administrator rights; our own installer (both above) | **One of two layers.** Elsewhere Windows Firewall and the program each turn an outside sender away. In a Store install only the program does, and a mistake in its check lets that sender reach the pairing and the encryption. Windows also answers outside senders while the port is open, so they can see it and flood it | Windows lets a package's rule name the local subnet |
| Where the check sits | **At the accept, before Kestrel gets the connection** | Where it is now: Kestrel has already read from the sender and given it one of our 32 places ([source](../raw-sources/kestrel-accept-path.md)) | A small transport of our own to maintain | Kestrel offers a check there |
| Which wider rule is accepted | **One form only:** any sender, but our own program, TCP, our one port, the private profile, no edge traversal, and only when Umbrapen runs from a package with the Store's signature and is itself one of that package's files. For the attack test, a test package that is never released accepts it too | Every other rule for our program | — | The rule that Windows makes from the manifest looks different. For packages from loose files it had this form on 2026-12-26 and 2026-12-30 ([seen](../own-network-check.md#step-0-by-hand-what-rule-does-windows-make)); that of a real Store install is unseen `[NEEDS VERIFICATION]` |
| Other adapters | **The port stays closed when another adapter's subnet overlaps the own one, or has a route into it,** also a VPN's or a virtual one. Cable and Wi-Fi in the same home network may be used together, but as a later step of its own; until then that stays closed too | Counting only private networks with a router, as now | Some PCs with a VPN or virtual machines must switch those off first | People report it |

The rules one by one, the plan and the attack test are in [`own-network-check.md`](../own-network-check.md).

**Decided on 2026-12-25 by the maintainer:** cable and Wi-Fi together, as a later step;
closed when a VPN or virtual network overlaps; home-type addresses only (10.x, 172.16 to 172.31, 192.168.x); the port may be seen
from outside, and a flood may slow the iPad within the attack test's limits; a test package that accepts the wider rule, on the
maintainer's own PC and network, never released. None of this was the yes of condition 6, which came on 2026-12-30.

**Conditions, all of them and in this order, before a release accepts the wider rule** (4 and 5 changed on 2026-12-30, below the list):

1. The rule that Windows really makes from the manifest has been read, and it has the accepted form.
2. The check at the accept and its rules are built, and each rule has a test that fails without it. Cable and Wi-Fi together (rule
   N7) is left out: it comes later, with its own review.
3. The `security-reviewer` agent finds nothing critical or important in all of it.
4. After that review, the attack test passes within its limits: part A in containers, and part B by the maintainer with a second real
   device. It uses the test package with the development listener. A guard on the uploaded package refuses the test package's switch
   and identity.
5. The release's own listener uses the same check (built on 2026-12-29), has its own security review, and passes parts A and B again.
   **For the pen's path** the review is done, and part A passed after it, both on 2026-12-29. **Still to do:** part B, and part A with `/mirror`, which a release got only after that round, after the
   review of mirroring ([the plan](../release-listener-plan.md), steps 19 and 21).
6. The maintainer has seen the results and says yes. The change that switches the wider rule on has its own security review, and
   changes this section, ADR 0011 and the threat model too.

**Conditions 4 and 5 changed on 2026-12-30 by the maintainer, for the first release only:**

- **Part A** has passed on the release with `/mirror` too, on 2026-12-29 ([the round](../own-network-check.md#the-round-with-mirror)).
- **In place of part B: [one short test](../own-network-check.md#the-attack-tests-package)** by the maintainer with the iPad, on the whole release in the test
  package: draw, set the network to public (the port closes and the iPad stays out), and an update that keeps the pairing. **Passed on 2026-12-30,** on main commit `bf99510`
  ([what came out](../own-network-check.md#the-attack-tests-package)).
- **So conditions 4 and 5 are met for the first release:** part A and this one short test passed on the release, and the reviews and the guard stand as written.
- **Condition 6: the maintainer saw the results and said yes on 2026-12-30.** The change that switches the rule on for the Store's signature followed on the
  same day, and its own security review found nothing critical or important. **So condition 6 is met.** The switch for uploading,
  `READY_FOR_STORE`, stays off until the maintainer's yes to that, in a commit of its own.
- **How the program knows the Store's signature** (`OwnPackage`): Windows names the package that the program runs from, says that its origin is the Store
  ([source](../raw-sources/ms-package-origin-and-path.md)), and the program's file is in that package's folder. An error, another origin or an unclear
  answer is a no. The folder counts because any program can be started with a package's identity.
- **No test shows a package with the real Store signature:** the tests use made-up packages, and the attack test's package has no signature. That is first
  seen in the private audience `[NEEDS VERIFICATION]`. If Windows answers differently there, Umbrapen stays closed and says that another rule is in the way.
- **The rest of part B is dropped, and the risk is accepted:** the attempt from another network, the floods from a second device, a VPN, switching to another
  network, cable and Wi-Fi together, and the request from WSL or on the wrong adapter. The first two passed between containers and need a second device by
  hand, and a stranger without a pairing can neither draw nor see the screen. The others have automatic tests with made-up networks, but for the wrong adapter.
- **What stays unproven on a real network,** so part B hasn't passed: that a real device from another network is turned away; what a flood does over Wi-Fi;
  that the port closes when a VPN reaches into the home network, and at a real switch between two networks; cable and Wi-Fi together (N7 comes later, with its
  own review); and that Windows never takes a made-up home address on a virtual adapter `[NEEDS VERIFICATION]`.
  [What there is instead](../own-network-check.md#left-out-and-what-stays-unproven).
- **Looked at again** if testers report trouble or the listener changes.
