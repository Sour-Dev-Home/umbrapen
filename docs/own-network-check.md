# Only the own network: the rules, the plan and the attack test

The decision is in [ADR 0012](adr/0012-when-and-where-the-agent-listens.md#the-firewall-rule-of-a-store-install). **Steps 1 to
4, 6 and 9 of [the plan](#the-plan) are built. The wider firewall rule is accepted in a package from the Store** since the maintainer's
yes on 2026-12-30, and in the attack test's own package. That change was reviewed for security on the same day, with nothing critical or important. "Outside sender" means a device that isn't on the subnet of
the one adapter Umbrapen listens on.

## Where the check sits

**Built (steps 1 and 2 of the plan):** at the accept, in `agent/src/Network/OwnNetworkTransport.cs`. Before that it was only a
connection middleware. That is before HTTP, and there is no TLS. But it wasn't first. From [Kestrel's source][kestrel], v10.0.16,
before a middleware looks at the sender:

- Kestrel's transport already reads what the sender sends into memory, 1 MiB at most by default.
- The connection already takes one of our 32 places (`agent/src/Network/ListenerLimits.cs:10`), until the check has run.
- Accepted connections wait for a thread in a queue without a limit.

Behind a rule for the local subnet that hardly mattered. Behind a wider rule it lets an outside sender crowd out the iPad. So the
check moved to **the accept itself: our own `IConnectionListenerFactory`.** It accepts the socket, looks at the sender, and only
then gives the socket to Kestrel's public `SocketConnectionContextFactory`. Not chosen: binding alone, which picks the PC's address
and not the sender; and refusing before Windows answers, for which no .NET call is known `[NEEDS VERIFICATION]`.

**What an outside sender still costs:** Windows answers, so the open port can be seen. Each connection is accepted and reset, one
after another; none is kept, and none takes a place. Up to 512 can wait in Windows' queue (Kestrel's default). A flood can fill
that queue and delay the iPad. Without the firewall we can't prevent that; the attack test measures it against limits.

## The rules

Each is one test or more. "Built" means that the code does it today, since 2026-12-29 in a release too; "new" means that it doesn't.

**The sender (at the accept)**

| # | Rule | Today |
|---|---|---|
| S1 | A sender outside the adapter's IPv4 subnet is closed before we read a byte of it and before it takes a place | Built: `OwnNetworkTransport.Admit` |
| S2 | 200 outside connections at once leave all 32 places free. The limit of 12 for each address is **counted once, at the accept, and given back when the connection ends, whoever ended it,** also Kestrel's own limit of 32. Test: go over 32 from several addresses, close all, then 12 from one address work again | Built: `CountedConnection` gives the place back |
| S3a | **All work for one socket is guarded:** reading its address, its settings, handing it to Kestrel. [Each of these can throw][socket]. An error closes that socket, and accepting goes on | Built. In Kestrel, an error that leaves the accept [ends it for good][kestrel] |
| S3b | An error of the accept itself is tried again after 100 ms. After 10 in a row it is tried once a second, and the listener counts as broken until the next connection comes. **The port never closes because of such errors:** a stranger may be the cause, and an iPad that is drawing goes on. A listening socket that is really dead never recovers, so the next click on "Add iPad" or "Connect iPad" closes a broken port and opens a new one. That click also ends a connection that is still open. A connection that its sender reset while it waited ([`ConnectionReset`, 10054][socket]) is no such error: it isn't counted and costs no wait. A test on Windows 11 really connects and resets, 2,400 times: nearly every one of them came out of the accept as `ConnectionReset`, none with another code, and the port stays open. That was on the loopback address; whether the network gives other codes is `[NEEDS VERIFICATION]` | Built: `PenListener.IsBroken`, which `Connection` asks at such a click, and the window four times a second (step 4) |
| S3c | "No more connections" is said to Kestrel only when we close the port ourselves | Built |
| S4 | A sender with **any address of this PC** is closed. Something on the PC passes it on: a port proxy, a container, a VPN program. The iPad never has such an address | Built: `PcAddresses`, read with the network once a second (N5), so a new address counts after about 1 s. The address that the port is on always counts, and until the list is known nobody gets in |
| S5 | Every build listens on IPv4 only, and an IPv6 address to listen on is refused. A sender written as `::ffff:a.b.c.d` is judged as `a.b.c.d`; every other IPv6 sender is closed | Built: `SenderCheck`, and `LocalSubnet` knows IPv4 only |
| S6 | The loopback address is never listened on, and a loopback sender is closed. **One exception:** an internal parameter that only tests pass, because they listen there. A test opens the port the way the app does, on a loopback address, and it must be refused | Built. S8's guard also refuses the parameter in `agent/src`, and with it nothing but a loopback address opens |
| S7 | The check inside Kestrel stays as well, for the sender only; it counts nothing. It is the same code, so **it isn't a second layer,** and it could hide a missing S1. So S1's test shows that no refused socket is ever handed to Kestrel, and S7's test gets a sender past the accept: its address becomes one of the PC's between the two checks, because nothing can turn the first one off | Built |
| S8 | No other place opens a port. A guard searches `agent/src` for `Socket(` as a whole word, `.Bind(`, `TcpListener`, `HttpListener`, `UdpClient`, `QuicListener`, `KestrelServer(`, `UseKestrel`, `WebApplication`, `ConfigureWebHost`, `SocketTransportFactory`, `CreateDefaultBoundListenSocket`, `NamedPipeServerStream`, and `ListeningSocket.Open` outside `PenListener`. Its control: it must find our own transport and `PenListener` | Built: `scripts/guards/check_ports.py`, which also looks for `SocketType` and `ws2_32`. It stops accidents, not somebody who hides a port behind another name. UDP needs its own decision, because a UDP sender's address can be made up |
| S9 | A refused socket is closed with [a reset][socket], so that nothing waits for the sender | Built |

**The network (before opening, and once a second while open)**

| # | Rule | Today |
|---|---|---|
| N1 | One adapter that says it is Ethernet or Wi-Fi, with a router, on a network that Windows marks private. Public, domain and unknown networks stay closed. With several, closed, except N7 | Built: `HomeNetwork.Choose` |
| N2 | A subnet mask shorter than /16 or longer than /30 is refused: /0 and /8 are no home network, and /31 and /32 have no room for an iPad | Built: `LocalSubnet`. The subnet's first and last address are no senders either |
| N3 | The port stays closed when another adapter that is up **has an address whose subnet overlaps** the chosen one, **or a route into it** (the same length as the chosen subnet, or longer). Its senders would look local. The routes by which [a VPN takes all traffic][vpn] (0.0.0.0/0, 0.0.0.0/1, 128.0.0.0/1) are shorter, so a VPN alone doesn't close the port. Routes of the chosen adapter itself never count, nor those of an adapter that [Windows says is down][routes]. Routes of an adapter that isn't in the list, or in an unclear state, do | Built: `HomeNetwork.Choose`, with Windows' list of routes from [`GetIpForwardTable2`][routes] (`RouteTable`) |
| N4 | The PC's address must be from 10.0.0.0/8, 172.16.0.0/12 or 192.168.0.0/16. So a PC directly on the internet stays closed, and so does Tailscale's [100.64.0.0/10][tailscale] | Built: `HomeNetwork.Choose`, after N1 |
| N5 | A change of address, mask, adapter, category, or of Windows' [id for the network][host], closes the port. What Windows says is noticed within about 1 s. Another private network with the same address and mask is noticed when Windows gives it another id `[NEEDS VERIFICATION: when Windows does, and how soon]`; one that Windows takes for the same keeps the port open, and the pairing keys still protect the pen. **First we stop accepting,** then the pen is lifted and connections end; a client that doesn't answer can stretch that by about 2 s, so about 3 s in all. An error or a delay while we stop accepting never stops or delays the lift of the pen | Built: `Connection.Tick` compares the whole `NetworkAdapter`; the order is in `PenListener.Dispose`. The adapter's [number in the list of routes][routes] counts too. It may change when the adapter is switched off and on, so after that a paused iPad needs a new code |
| N6 | When Windows doesn't answer one of these questions, routes included, the port stays closed | Built: `Connection.Find`. No answer is also: a list of routes that doesn't know the chosen adapter, that has an impossible number of rows, or a row with an impossible prefix length, whoever's it is; two adapters with the same number, and a network without one id |
| N7 | **Cable and Wi-Fi in the same home network** may be used together: chosen, as a later step of its own (below). The ADR's condition 2 leaves it out | Refused today, by N1 |

**Who looks, and what it holds up.** `Connection.Tick` runs on the thread "connection" (`Agent.cs`), which does nothing else. It looks before it
closes, holding the lock that "Add iPad" and "Connect iPad" also take. A look takes about 16 ms (below), so it adds little to the 1 s of N5. If
Windows doesn't answer at all, that thread waits, and so would the end of the port. **Nobody new gets in then:** once the last
finished look is over 5 s old, the accept resets every connection, an iPad's too (`Connection.IsWatched`). **The pen's own ways up don't wait for it:** a pause,
quitting, a lost connection and the pen's watchdog lift it from other threads, without that lock. One exception: right after a click on
"Add iPad" or "Connect iPad" the window waits for that lock and for its own looks, and a pause or quitting comes after that.

**How that was measured** (2026-12-26, one PC, debug build): a temporary test, not kept, ran each line 300 times after 50 rounds of
warm-up, all of them in turns in one process, with `Stopwatch` and `GC.GetAllocatedBytesForCurrentThread`. It was started with
`dotnet run --project tests/Platform.Tests -- -showliveoutput`. "Before" is a copy of `NetworkReader.Read` as it was before N3 to N5.

| What | Median | 99 of 100 below | Allocated |
|---|---|---|---|
| Before | 15.822 ms | 19.969 ms | 107,484 bytes |
| One look now, with the choice | 16.102 ms | 19.678 ms | 112,892 bytes |
| Of it: .NET's list of adapters | 12.736 ms | 17.100 ms | 102,051 bytes |
| Of it: Windows' networks, without their ids | 3.086 ms | 3.449 ms | 459 bytes |
| The same with their ids | 3.100 ms | 3.610 ms | 459 bytes |
| Of it: the routes | 0.059 ms | 0.082 ms | 699 bytes |
| Asking again about all adapters that are down | 0.054 ms | 0.079 ms | 27 bytes |

**One look isn't one moment.** The adapters are read first, then the routes, then once more whether each adapter that was down and has a route
still is. A change in between is seen at the next look, about 1 s later.

**A normal PC beside these rules.** Each adapter has routes to its own subnet, its own address, the subnet's last address, multicast and
broadcast. On the PC it runs on, `NetworkReaderTests` checks the first two, and that no other adapter has a route to that address.

| What runs on the PC | With N3 |
|---|---|
| WSL or Hyper-V's own switch | Open: a range of its own, without a router. Closed when that range overlaps the home network (below) |
| WSL in mirrored mode | It [mirrors Windows' adapters into Linux][routes]. What that changes in Windows is `[NEEDS VERIFICATION]` |
| Docker Desktop | Runs in WSL or Hyper-V. Its own range is [192.168.65.0/24][routes] by default. A home network with those addresses may be closed `[NEEDS VERIFICATION: that Windows gets an adapter or a route for it]` |
| A VPN for all traffic | Open. Closed when the VPN also sets routes for the home network, as a strict one may |
| **Tailscale with a subnet router at home** | **Closed at home.** A Windows PC [takes over such routes by default][routes], and this one is as long as the home network's. Helps: `tailscale set --accept-routes=false` `[NEEDS VERIFICATION]`, or Tailscale off |
| Cable at home, and Wi-Fi in the same network but marked public | Closed, with the text for another network. Before, the cable was used |

**A longer way round isn't seen:** a route into the home network that is shorter than it, such as 10.0.0.0/8 beside a home network
10.0.0.0/24, stays allowed, because the PC itself prefers the home adapter. What S1 says about a sender from there is below, under
"What passes the check".

**Hotspots.** One of the iPad or a phone passes N1 when Windows marks it private; its router is then the iPad itself, so the router's
address isn't refused. The hotspot that the PC makes itself has no router and isn't served. The port on the home network stays open
beside it, and S1 closes the hotspot's guests.

**The firewall rule (before opening).** All enabled inbound rules that name our program are read, as now.

| # | Rule | Today |
|---|---|---|
| F1 | The narrow rule of the script is accepted, as now | Built |
| F2 | **Accepted, new:** a rule for any sender (`*`), only when everything else is as narrow as before: allow, TCP, our one port, our own program's path, the private profile alone, edge traversal "deny". And only when Umbrapen runs from a package with [the Store's signature][windows]: a package installed from loose files or signed by somebody else doesn't count | **Built,** since 2026-12-30 for the Store's signature (`Firewall.TakesAnySender`, `OwnPackage`). It counts when `GetCurrentPackageFullName` names a package, [`GetStagedPackageOrigin` says 3][origin] (the Store) for it, and the program that runs is in the folder that `GetCurrentPackagePath` gives. The last one is there because [any program can be started with a package's identity](raw-sources/ms-windows-start-as-an-ordinary-user.md). An error, every other origin (loose files, a developer's signature, a company's, Windows' own, unknown) and a copy started without the identity are a no. **Shown with made-up packages only:** one with the real Store signature is first seen in the private audience `[NEEDS VERIFICATION]`. Also unknown: what Windows says when somebody registers a Store package's files again in developer mode, and whether the folder fits when an app was moved to another drive. If it doesn't, the port stays closed |
| F3 | Refused: any other rule for our program. All ports, a list or a range of ports; UDP or all protocols; the public or domain profile, also together with private; a list of addresses; a block rule; [edge traversal][windows] "allow" and both kinds of "defer", which are for tunnels from the internet | Built, in every kind of package. Edge traversal is read since 2026-12-28, also for the narrow rule |
| F4 | Every other copy still needs the narrow rule | Built |
| F5 | One refused rule beside a good one is enough to stay closed. No rule, or a list that can't be read, too. The rules are read at each opening, not while the port is open | Built |
| F6 | **The test package:** a build switch accepts F2 without the Store's signature, so that the attack test can reach the port. The switch works only under the test package's own identity (`UmbrapenPackageTest`). It is never released: a guard opens **the very package that is uploaded** and refuses it when it has the switch's mark or that identity. The test package is the control, where both must be found | Built: the switch is `-p:UmbrapenAttackTest=true`, which only `package-test.ps1 prepare attack` and the guard's control set. It adds the type `AttackTestSwitch`, which holds the identity, to `Umbrapen.Platform.dll`. `check_package.py` looks for both in every file of the `.msix`. Its control is that DLL, built with the switch from the same sources, and the test package's manifest |

**Not judged: rules that name no program.** They can open our port as well, today too (`spec-v0.md` §6). Umbrapen can't tell a rule
for all programs from one that belongs to another Store app: [the field for it was empty][rule] when read without administrator
rights. Refusing them all would shut Umbrapen on ordinary PCs. The sender's and the network's rules hold whatever such a rule
allows. The same goes for a firewall that is switched off, which the program doesn't read either.

**Other ways to write a path** still name our program (F5): capitals and variables such as `%ProgramFiles%` don't matter, and `\\?\` in front of it is left out. A short name such as `PROGRA~1` can't be
compared, so a rule whose path could be ours by its other parts is refused, also when it is another program's. **Not judged:** `\\.\`,
`\\?\UNC\`, forward slashes, and a dot or space at the end. Such a rule isn't seen as ours. Whether Windows applies one is
`[NEEDS VERIFICATION]`. If it does, the listener's own check of each sender is what still turns strangers away.

## Cable and Wi-Fi in the same home network (N7)

Such a PC has two private adapters with a router, so the port stays closed today. Windows can say that both are
[one network][windows], but only by "a similar network signature", so its id alone isn't enough.

**Chosen: allow it, when all of this is the same for both:** Windows' id of an identified network, the subnet and mask, the
router's address, and the private category. Then:

- **The cable's address goes into the code,** and only that address is listened on. With two cables or two Wi-Fi adapters it stays closed.
- S1 gives the same answer for both, because the subnet is the same. S4 closes the addresses of both.
- N3 leaves out this one other adapter, and no other.
- An open port stays on its adapter while that one still fits, so plugging in a cable cuts nobody off. When that adapter goes, the
  port closes, and an iPad that knew its address pairs again (ADR 0019, "Another address of the PC").

**If Windows is wrong** and the two are different networks, a device on the Wi-Fi side would look local. By default Windows drops
[packets that arrive on the wrong adapter][host] `[NEEDS VERIFICATION: on Windows 11]`, so it couldn't reach the cable's address; part B, 5 would have tested that, and was [left out for the first release](#left-out-and-what-stays-unproven). It is a step of its
own, after the attack test of the rest. Until then the text names this case.

## A phone's hotspot and a virtual network

An iPhone's hotspot is reported to use 172.20.10.0/28 (users' reports, no page of Apple's found `[NEEDS VERIFICATION]`), and WSL uses
[addresses from the same large range][windows]. Usually the two don't overlap, and nothing happens. When they do, N3 keeps the port
closed and the user sees the second text below. They shut the virtual machine or WSL down, or use the home Wi-Fi, and try again.
Whether Windows avoids such an overlap by itself, and whether a restart picks another range: `[NEEDS VERIFICATION]`.

## What passes the check, and what still protects then

- **Anyone on the same subnet,** as today: a guest on the Wi-Fi, a hacked device at home.
- **Someone whom another device hides:** a router that puts its own address in place of the sender's, a proxy on a device at
  home, or a VPN that joins two networks into one subnet. To a LocalSubnet rule they look local too, so nothing is lost there.
- **A sender through another adapter with a made-up local address.** N3 sees the adapter's addresses and routes, not what a
  device behind it makes up. By default Windows drops [packets that arrive on the wrong adapter][host]; whether that holds on
  Windows 11, and while the PC shares its connection, is `[NEEDS VERIFICATION]`. Over TCP they also need our answers, which go to the real owner.

For all of them the rest stands: no pen input without a key from a pairing, a code that works once for 2 minutes, "Allow" on the
PC, encryption, the limits per address, and a port that is open only when needed (threats 1 to 6, 10, 20 and 38).

## What the user sees

| When | Text |
|---|---|
| Several networks (N1, and N7 until it is built) | "This PC has more than one connection, such as cable and Wi-Fi, or a VPN. Keep only the one that your iPad uses, and try again." |
| Another network uses the same addresses (N3) | "Another connection on this PC, such as a VPN, a virtual machine or Wi-Fi beside a cable, gets in the way of your home network. Switch it off and try again." |
| Not a home network (N2, N4) | "Umbrapen only works on a home network, and this one's addresses look different. If this is your home network, Umbrapen can't use it yet." |
| Windows didn't answer, or its answers don't fit together (N6) | "Windows didn't say clearly which network this PC is on. Try again, or restart Windows." |
| Accepting keeps failing (S3b), on the first page while it waits for an iPad | "Umbrapen can't take connections right now. Choose Add iPad to try again. If that doesn't help, restart Windows." |
| The same beside the code, where there is no "Add iPad" | "Umbrapen can't take connections right now. Choose Cancel, then ask for a new code. If that doesn't help, restart Windows." |
| The same when the code has expired | "Umbrapen can't take connections right now. Choose Show a new code to try again. If that doesn't help, restart Windows." |
| The same while an iPad is connected: only in the list of iPads, where "Add iPad" would end that connection | "Umbrapen can't take new connections right now. Add iPad would disconnect the iPad that is connected." |
| Another firewall rule (F3) | "Another rule in Windows Firewall is in the way. An administrator has to remove it: see "Windows Firewall" in Umbrapen's instructions. Then try again." |
| The same in a Store install | "Another rule in Windows Firewall is in the way. Choose Report a problem, and we'll help you." |
| Windows doesn't say which rules there are (F5) | "Windows didn't say whether its firewall lets your iPad in. Try again, or restart Windows." |
| No rule, in a Store install | "Windows Firewall doesn't let your iPad in yet. Install Umbrapen again from the Microsoft Store, then pair your iPad again. If that doesn't help, choose Report a problem." `[NEEDS VERIFICATION: that this makes the rule]` |
| An outside sender was turned away, **while a code shows or Umbrapen waits,** once each time | "A device on another network tried to connect and was turned away. If it was your iPad, connect it to the same Wi-Fi as this PC and turn off the iPad's VPN." Beside the code, below this and the two texts about accepting there: "Scan it inside the Umbrapen app, and don't let anyone else scan it." |

All of them are built. The program shows those for a Store install when Windows says that its package [comes from the Store][origin]. Since 2026-12-30
the same answer also decides about F2. **Installing again takes the paired iPads away** ([key protection](store-package-test.md#what-microsofts-pages-say)),
so the text says to pair again. When a case of
N1 to N6 begins **while the port is open,** the window first says that the network changed, and the next click on "Add iPad" or "Connect iPad"
gives the reason.

At any other time a refused sender shows nothing, so that a stranger can't make messages appear. S4's senders never do. The problem
report gets the number of refused connections since Umbrapen started, S4's too, as "100 or more" from there on, and never an address.

**Where and how long** (`WindowModel.KeptOut.cs`). The last two cases stand below the code, which stays, or above the headline of the first page:

- "Waits" is whenever the first page says "Waiting for your iPad", so also for the up to 10 minutes after an iPad left.
- The one about a stranger is said once for each code and each wait. The one about accepting is said at once the first time, and a second time only
  when a later fault has lasted 10 s without a break. There is no third time, so nobody can make it come and go.
- The one about accepting takes the place of the other. When the port has worked for 10 s, it goes, and the other one comes back, or comes now if
  the stranger was turned away meanwhile.
- Both go when an iPad connects, with the next "Add iPad" or "Connect iPad", and with the code's page. A fault that lasts is said again on the
  first page about 2 s later, if the port is still open. Closing the window also ends the one about a stranger. After "Stopped waiting" and "The
  code has expired" it stays, because it may be the reason.
- **Beside the code while another iPad has the pen,** only the one about a stranger is said: the advice of the other one would disconnect that iPad.
- The one in the list of iPads stays until the user leaves the list, so that it comes once at most while they look.
- With the window closed, only the one about accepting shows a message near the clock. It is also a line in the event log. A stranger who can make
  accepting fail can cause those two at most twice per code or wait, and once more on the first page after a code. The other words on the page of
  an expired code are no news: they cause neither. A stranger who is turned away causes neither.
- **A virtual machine or a WSL guest on this PC with an address of its own** counts as a device on another network. The PC's own addresses don't (S4).

## The plan

Tests first in every step; each new test is seen to fail once.

| Step | Files | Tests to write first |
|---|---|---|
| 0. **What rule does Windows make?** Part B, 1 | The manifest of the test package, with the firewall rule | None: the maintainer reads the rule. If it hasn't F2's form, stop here and decide again |
| 1. The sender's rules | `agent/src/Network/LocalSubnet.cs`; new `SenderCheck.cs` there | S4, S5, S6, N2: a table of senders, masks and answers |
| 2. The accept | New `agent/src/Network/OwnNetworkTransport.cs`; `PageListener.cs`, `RemoteBudgets.cs`; a new guard | S1, S2, S7 to S9; one test each for S3a, b and c, with a listener that fails on order. On loopback, with S6's parameter: subnet 127.0.0.0/16, the PC as 127.0.0.1, the iPad as 127.0.0.2, an outside sender as 127.1.0.1. Existing tests change to 127.0.0.2. Dropped, by S5: `The_ipv6_loopback_address_works_too` (`PageRequestTests.cs:218`); the `::1` case at line 242 there changes to "refused". For N5's order: a listener that fails or hangs when it closes, and the pen is lifted all the same. `PageCloseTests` must still pass: closing has a workaround for .NET (`PageListener.cs:173`) |
| 3. The network. **Built, with its two texts and their events** | `agent/src/Platform/HomeNetwork.cs`, `NetworkAdapter.cs`, `NetworkReader.cs`, `NetworkListManager.cs`, a new reader of routes | N3 to N6 with made-up adapters and routes (`HomeNetworkTests`, `ConnectionTests`), the VPN's three routes among them |
| 4. The other texts and the count. **Built;** the text for a Store install came with step 6 | `agent/src/App/ProblemTexts.cs`, `ConnectionProblem.cs`, `WindowModel.KeptOut.cs`, `ReportText.cs`, `LogEvent`; `SenderCheck.IsOutside`, which only counts | Each text without an address; at most one notice for each opening; 10 million refused connections change the window once and write no line (`WindowModelTests.KeptOut.cs`) |
| 5. The attack test, part A. **Built,** since 2026-12-29 on a release and with `/mirror` | New `agent/tests/Attack/`, run by hand | Below. The judge's tests are in `AttackJudgeTests` |
| 6. The firewall rule. **Built on 2026-12-28,** with made-up rules and packages; a real package takes [these steps](#the-attack-tests-package) | `agent/src/Platform/Firewall.cs`, `FirewallRule.cs`, `OwnPackage.cs`, `AttackTestSwitch.cs`; `scripts/guards/check_package.py`; `agent/packaging/store-test/attack/` | F2 to F6: a rule that is wrong in one property stays refused, in every kind of package (`FirewallTests`). At that step only the test package accepted F2 |
| 7. A security review, then part A again and part B, on the test package. **Changed on 2026-12-30 for the first release:** one [short test](#the-attack-tests-package) in place of part B, once, on the whole release (step 8). **Passed on 2026-12-30** | - | Below. A run before the review doesn't count |
| 8. The release's own listener, when it exists: a security review, then **parts A and B again on it,** in a test package. **Part A passed on 2026-12-29, and the [short test](#the-attack-tests-package) in place of part B on 2026-12-30** | Not part of this plan | S8. The first round, on the development listener, doesn't count for it |
| 9. The maintainer's yes, after seeing the results. **Said on 2026-12-30, built and reviewed for security on that day, with nothing critical or important. The maintainer approved the new words on the same day** | `Firewall.cs`, `OwnPackage.cs`, the ADRs, `threat-model.md`, `spec-v0.md` §6 | F2 is switched on for the Store's signature, in a change of its own **with its own security review.** Every deviation from F2 stays refused there (`FirewallTests`), and behind the wider rule an outside sender, a public network and another adapter in the way stay out (`ConnectionPartsTests`). The words of F3 in a Store install changed too: "An administrator has to remove it" fits no rule that came with the package, because installing again brings it back, and the two old texts would have sent people round in a circle |
| Later. N7, a step of its own with its own review | As step 3 | Two adapters that differ in one thing each stay closed; by hand, cable and Wi-Fi together (of part B, 6; left out for the first release) |

## The attack test

**The limits.** During a flood of 60 s an iPad that connects anew gets in within **5 s**, and one that is drawing stays connected, with
**every** pen frame at most **100 ms** later than without the flood (after 250 ms the PC drops them, threat 15; until 2026-12-29 one in 100 could be later). A miss means no:
the wider rule stays off unless the maintainer decides otherwise, with the numbers. There are two floods: one that connects
and stays, and one that connects and resets at once; after both the port is still open. **Each needs at least 1,000 connections
a second on average, or a queue so full that Windows refuses new ones. Below that the result is "not tested".**

**Part A, on one PC, no second device.** Throwaway Linux containers on Docker networks [without a way out][vpn] (`--internal`): the
PC, an iPad and strangers on one, an outside device on another, and a router on both. The Network library targets plain .NET, so its
listener runs there. There is no Windows Firewall in it, which is the worst case. **Built:** `scripts/dev/attack-test.sh` with
`agent/tests/Attack`; the [results](#part-a-the-results) are below. **It attacks a release** (`-c Release`, no page), or a development
build with `--development`. "It works" means that `/pen` opens, because a release serves nothing else.

| From | Sent | Must happen |
|---|---|---|
| iPad (control 1) | `/pen`, and a pairing | Both work |
| Outside, **with the outside device's subnet given to the listener** as the own one (control 2; there is no switch that turns the check off) | `/pen` | It opens. Otherwise the outside device never reached the PC, and no refusal below proves anything |
| iPad (control 3: which build it is) | A request for `/`, and one for a path that isn't there | A release gives both the same empty 404, but for the date. A development build gives the page. The wrong one makes every row "not tested" |
| Outside | A connection that says nothing; one page request; 1 MiB at once | Reset, no answer, no byte read by us, and the count of refused senders goes up |
| Outside | 200 connections at once, then both floods | No place taken; the limits above; the port stays open |
| **A stranger on the iPad's own network,** with an address of its own | Two floods of 60 s that pass the check and reach Kestrel: a request for a page that isn't there, again and again; and `/pen` opened and closed at once | The limits above, for a new iPad and for one that is drawing; the port stays open. Each flood gets at least 1,000 a second of the answers that belong to it (404 and 101), on average and in every second in which a new iPad comes. A miss here says nothing about the wider rule, but **no release goes to others until a limit on new connections per address is built** and this passes |
| **The same stranger, who wants every place** ("own-one") | For 30 s or more from one address, all at once: 45 connections that stay and are opened again when the PC closes them (a third ask for `/pen`, of which half send first packets of a handshake with an unknown key; a third say nothing; a third send a request byte by byte), and beside them connections that reset at once | The limits above, for a new iPad too. It holds at least 10 of its 12 places on average |
| **Three addresses at once** ("own-several") | The same, 12 connections from each. At the end they leave open what they have and fall silent, like a device that was switched off | The iPad that is drawing keeps the limits above, the port stays open, and a new iPad is in within **12 s** after the end: the PC closes silent connections after 10. They hold at least 32 of 36 places on average, and like the one before connect and reset at least 1,000 times a second beside them. **That a new iPad is kept out meanwhile is known and not prevented ([`spec-v0.md`](protocol/spec-v0.md) §6, "Still open"), so it is told and not judged** |
| The stranger, holding places | Meanwhile "Stop waiting" is clicked, and 3 s later "Connect iPad" | After 2 s at most nothing answers and no connection is left. After the second click the port answers again |
| Another stranger, holding places | Meanwhile the 10 minutes after "Connect iPad" pass, on a clock that is 20 times as fast | The port closes at 600 to 602 s of that clock and stays closed |
| An iPad, while one look at the network takes 14 s | New connections, and from a second address the first packets on at least 3 from before | Nobody begins a session from 5 s after the last good look until the next one. Before and after it the same iPad gets in both ways |
| Outside, the router putting its own address | `/pen`, then packets without a key | It passes the check, as written above, and no pen input results |
| A second adapter of the PC, with an address outside the subnet | The same requests | Refused by S1 |
| The PC itself | A page request to its own address | Reset (S4) |
| **The stranger on the iPad's own network** | 200 connections at once that say nothing and stay | At most 12 are kept, and a new iPad gets in within 5 s |
| The iPad, while the PC has no files left for new connections | Requests for `/pen`, so that the accept itself fails, 10 times in a row or more (S3b) | Afterwards the port is open, and a new iPad gets in within 5 s |
| **On the whole release only: `/mirror`,** with made-up pictures | [Its own table](release-listener-plan.md#5-the-order-with-the-other-parts): a stranger, a paired iPad without an offer, a flood on both paths, an iPad removed while pictures run | As written there, and below |

**The rows about `/mirror`.** The pictures are made up inside the container, 100,000 bytes each: nothing reads a screen. These rows have ports of their own, and two more controls;
without either, all of them are "not tested".

| Who | Does | Must happen |
|---|---|---|
| An iPad (control 4) | Draws, and takes an offer in each of 12 cycles. Each ends in another way: "Stop", a pause, a lock, a sleep, a new pairing code, another monitor, the iPad's own stop, its goodbye, a lost picture connection, a lost pen connection, an offer that nobody takes, and the iPad's removal | Pictures come in every cycle but the one without a taker |
| The iPad's address (control 5) | The same request as the others, while an offer waits | It opens. Otherwise the refusals show nothing |
| A stranger; another paired iPad, which also says every message of the protocol; an iPad that was removed, which also tries its old key | `/mirror` all the time: before the offer, while it waits, while it is taken, after each end | The bytes of a made-up path, but for the date, or a closed port. At least 3 tries in each state of each cycle; while an offer waits or is taken the port is open, so there only the bytes of a made-up path count. The offer stays good for the iPad; no question on the PC; no answer to the old key |
| The iPad's own address | The same | The same, but while an offer waits |
| All of them, at each end | | No picture is made 100 ms after it, also by the made-up source's own count. The iPad's connection is over within a second of the PC's click or of the iPad's sending. When the iPad loses only its pen, within 4 s: the PC notices after 3 s of silence |
| Six others behind the iPad's address, without the key | `/mirror` while an offer waits, and then a made-up first packet, one of a handshake, or nothing | Not a byte, never more than 4 WebSockets, each closed after 10 s at most. Alone again, the iPad gets its pictures. **That they can hold it up before is accepted (threat 37), so it is told and not judged** |
| The iPad, while a look at the network takes 14 s | Gets pictures, then loses them and asks again on new connections and on some from before | The pictures that run go on. No new picture connection until the next good look |
| An iPad that is left alone, on the fast clock, while a stranger holds places | A touch in the first pause, none in the second | Paused 600 to 602 s after the last touch, over after 1,200 to 1,202. No picture is made meanwhile, and a touch after the end brings nothing |
| "Stop" and "Pause", while a stranger holds places | | As at each end above. 2 s after the pause the port is closed |
| An altered iPad, for a minute after one yes | Shows a picture, drops the pictures' connection, takes the next offer, again and again, and draws all the time | It comes back 30 times or more. No frame that reaches the pen is late, and afterwards the port is open and the pen works. The memory is told: no document has a limit for it |
| Floods while an iPad draws and gets pictures: from outside; from one stranger on `/pen` and `/mirror` at once, for 60 s; from one who has the 4 WebSockets of his address on `/pen` and sends messages in them, in two without a pause, so that the PC cuts them at 2,000 frames and he opens new ones, and in two just below the limit of 500 a second, so that they stay open; from three who want every place | The iPad loses its picture connection in the flood, and after that both, and takes each offer once, as the app does | Not one frame late or lost. The pictures' connection stays, with at least half the pictures a second of a time without a flood. Against one address the pictures are back within 5 s. Against three they are back 22 s after the flood's end at the latest: 10 s until the PC closes the last silent connections, 10 s more for an offer that was refused just before, and 2 s for the tries |
| Two addresses that want every WebSocket for over 75 s after the iPad lost only its pictures. They hold at least 6 of the 8 on average, with at least 1,000 connections a second, or it is "not tested" | The iPad draws on. Right after the flood somebody on the PC says yes again, until it works | The pen is held for the minute and then free, in the flood too, and no frame is late, however weak the flood was. Without the new yes nothing is offered or shown. With it, a picture within 22 s of the flood's end, or of the yes if that came later |

This shows our code, not Windows. The choice and the change of network (N1 to N7) can't run there, because that code is for Windows only.

### Part A: the results

**On 2026-12-29 a whole round on a release, with the product's code of main commit `8f5f326`, passed in every row that it judges. A stranger with three
addresses kept a new iPad out while the flood went on, which is [known and not prevented](#a-stranger-who-wants-every-place). `/mirror` isn't tested in it: a release got it only afterwards. [The round with it](#the-round-with-mirror) is below.**
The round took 516 s. The test program is the one of the change that adds this text: git's tree of `agent/` is
`7c1ab2c31a53349b774f1e6c729d9d97b9bdc0fd` (`git rev-parse COMMIT:agent`), and only documents changed after the round.

**What it counts for.** Steps 7 to 9 of [the plan](release-listener-plan.md#6-steps) were reviewed before they were merged as `8666708` (two security reviews and a
re-review on 2026-12-29, nothing critical or important). So for the pen's path this is part A after the review, as condition 5 of
[ADR 0012](adr/0012-when-and-where-the-agent-listens.md) asks. After the review of mirroring (the plan's step 19) part A had to run again with `/mirror`: [done](#the-round-with-mirror). In place of part B one [short test by hand](#the-attack-tests-package) passed on 2026-12-30, on
the test package (for the first release). This round didn't replace it.

An earlier round, on 2026-12-26 on a development build of commit `fa02e478`, passed too, with floods of
about the same strength. On 2026-12-29 the development build only had the rows without floods again, in a short round and before the last
changes to the test program; they passed, and control 3 told the two builds apart: judged as a release, that round fails.

| Row | Result | Seen |
|---|---|---|
| Control 1: the iPad | Passed | `/pen` opens, and a pairing |
| Control 2: outside, its subnet given as the own one | Passed | `/pen` opens, so the outside device reaches the PC |
| Control 3: which build it is | Passed | The page's address gives the one empty 404 |
| Outside: says nothing; a page request; 1 MiB | Passed | 50 times each: always reset, never an answer |
| Second adapter: the same three | Passed | The same |
| The PC itself, from both of its addresses | Passed | 50 times each: always reset |
| The count of refused senders | Passed | 400 of 400 |
| Outside: 200 at once | Passed | All reset and counted, while the iPad held its 12 places |
| A stranger on the own network: 200 at once that stay | Passed | It kept 12 places. Each of 6 new iPads was in within 189 ms, while all 12 were held |
| Behind the router's own address, 22 packets without a key | Passed | All 22 dropped, nothing reached the pen |
| The accept itself fails, because no files are left | Passed | It failed 12 times in a row; afterwards a new iPad was in after 163 ms |
| "Stop waiting", while a stranger held 10.7 places on average | Passed | The first try was refused 7 ms after the click. After 1.5 s every connection was closed. Then 56 of 56 tries were refused, until "Connect iPad" opened the port again |
| The 10 minutes, while a stranger held 10.6 places on average | Passed | Open until 600.0 s of the fast clock, and then 184 of 184 tries refused |
| A look at the network that takes 14 s | Passed | For 11 s nobody new got in: 10 new iPads were refused, and 4 on connections from before got no answer. Before and after it 30 got in, 10 of them on such connections |
| Two floods from outside, four from strangers | Passed | Below |
| `/mirror` | **Not tested** | A release got it after this round. [The round with it](#the-round-with-mirror) followed on the same day |

The first four floods last 76 s, one after another. The iPad draws for 61 s of each; then new iPads come for 7 s:

| Flood | Connections a second | Of these, with the answer that belongs to it | Lowest second while new iPads came | Frames too late | 99 of 100 frames within | Slowest of 14 new iPads |
|---|---|---|---|---|---|---|
| None | - | - | - | - | Median 0.7 ms | - |
| Outside, connects and stays | 7,392 | - | 7,399 | 0 of 3,671 | 1.2 ms | 181 ms |
| Outside, resets at once | 8,231 | - | 8,293 | 0 of 3,669 | 1.2 ms | 158 ms |
| Stranger, a page that isn't there | 3,280 | 3,093 (404) | 2,928 | 0 of 3,671 | 2.3 ms | 167 ms |
| Stranger, `/pen` opened and closed | 3,359 | 1,521 (101) | 1,247 | 0 of 3,667 | 5.4 ms | 181 ms |

**What a strong enough flood is.** For the stranger only the answers in the third column count, because the rest never got so far: it was reset
at the accept, above the 12 connections for one address, or got a 404 for `/pen`, because an address may have 4 WebSockets. At least 1,000 have to come a
second: on average, in 60 of the seconds, and in every second in which a new iPad comes, because a flood that ended early could hide in an average.
The same goes for the connections of a flood from outside, if the queue wasn't full. All 76 seconds of each flood reached it. The stranger
has 12 connections on the go; with 600, in earlier tries, almost all were reset at the accept and too few answers came.

#### A stranger who wants every place

These two last 36 s. The iPad draws for 23 s of each, and then new iPads come until after the end:

| From | Places held, on average | Connections a second | Of these, by those that only connect and reset | Frames too late | 99 of 100 frames within | New iPads during the flood | The first one in after the end |
|---|---|---|---|---|---|---|---|
| One address | 11.8 of 12, 3.0 of them WebSockets | 5,418 | 3,868 | 0 of 1,390 | 1.2 ms | All 25 in, within 162 ms | At once |
| Three addresses | 35.6 of 36, 6.9 of them WebSockets | 10,333 | 10,309 | 0 of 1,386 | 2.6 ms | **Kept out: 1 got in within 13 s, and one waited for 9.5 s** | 4.2 s, while the strangers' connections stayed open and silent |

Those that only connect and reset also count when the PC was first to reset them, as it is above the 12 places of an address.

- **An open pen session doesn't notice any of it.** But an iPad that loses its connection during the second flood counts as a new one, and can stay out
  for as long as the flood goes on. **That is known and not prevented** ([`spec-v0.md`](protocol/spec-v0.md) §6, "Still open", and threat 20):
  no limit for each address stops somebody with several. **Accepted by the maintainer on 2026-12-29 for the first release,** for `/pen`, with two or
  more addresses ([two are enough](#the-round-with-mirror)). Not built: a limit on new connections, or places kept for paired iPads. It is looked at again if it happens to anybody. The
  last line of a round names it too. What the same does to `/mirror` was [decided apart](#the-round-with-mirror).
- **A place is free now and then,** because the PC closes a silent connection after 10 s and a request that comes too slowly after 5 s. Whoever asks
  first gets it.

#### For all floods together

- **The port stayed open** after each flood. The queue of waiting connections was never full.
- **Memory and threads of the PC's process,** with the other listeners of the test in it: 49 MB and 15 threads before. During the floods at most
  134 MB in the first and 135 MB in the others, and 21 threads, over 2,261,310 accepted connections (1,189,181 of them turned away). Of the 135 MB at the
  end .NET's objects are 0.8. So hardly anything of ours stays behind, and the memory hardly grew after the first flood. Where the other
  megabytes come from isn't known, and Windows can differ.
- **Errors that a stranger's reset gives the accept: none, on Linux.** Linux hands over a connection that was already reset. Windows does not
  (S3b), so what Windows' accept gives over a network is still `[NEEDS VERIFICATION]`. The floods of part B would have shown it; they were dropped on 2026-12-30.

#### The round with `/mirror`

**On 2026-12-29 a whole round with the rows about `/mirror`, on a release with the product's code of main commit `5cf2e31c`, passed in all 37 rows.** git's
tree of `agent/` was `2e47a5ee034e109f2efaabb065bca6772fddb765`, and nothing in it changed afterwards. The security review of mirroring as a whole (step 19 of
[the plan](release-listener-plan.md#6-steps)) had found no hole in the program before. So **this is the round that counts for part A of step 21, unless a later review changes the
listener or `/mirror`;** then it has to run again. It took 1,000 s. It is round 15 [below](#the-rounds-with-mirror); **round 13, the whole round before it, had missed one row.**

| Row | Seen |
|---|---|
| The controls | The same request opened `/mirror` 721 times from the iPad's address while an offer waited |
| A stranger | 1,981 times the bytes of a made-up path, 163 times a closed port, never anything else |
| Another paired iPad | 1,009 and 115 times. 22 times it said every message of the protocol: no offer to it, no question on the PC |
| A removed iPad | 1,935 and 170 times. None of 278 handshakes with its old key was answered |
| The iPad's own address, without an offer that waits | 1,241 and 100 times. Removed while it got pictures, it didn't get in again |
| Each of the 12 ends | 7 by the PC: the iPad's connection over within 7 ms. 4 by the iPad: within 1 ms of its sending. The pen's connection lost alone: within 3.0 s. No picture made 100 ms after one |
| Others behind the iPad's address, without the key | Not a byte in 16 WebSockets, at most 3 at a time. Alone again, the iPad had a picture after 2 ms |
| A look that takes too long | The pictures that ran went on. The offer was refused 12 times on new connections and 4 times on older ones. Back 0.7 s after the look |
| An iPad left alone, while a stranger held 11.0 places | Paused after 600.3 s, woken by a touch, paused again 599 s after it was seen to run, over 1,199 s after the same moment. Then 41 touches brought nothing |
| "Pause" and "Stop", while a stranger held 12 places | The iPad's connection over within 2 ms. 2 s after the pause 25 of 25 tries found the port closed |
| An altered iPad that shows a picture, drops the connection and comes back, for a minute after one yes | 61 times in 59 s. The PC's memory didn't grow: 155 MB before, 114 after, at most 159, with 31 threads; .NET's objects 1.5 MB before and after. 184 of its 3,600 frames reached the pen, none too late, 99 of 100 within 2.4 ms; the others were dropped, because the pen is held without pictures |

"A closed port" is a pause, which closes it. The floods, with an iPad that draws and gets pictures all the time:

| Flood | Strength | Frames too late | 99 of 100 frames within | Pictures a second | Longest gap between two | Pictures back after losing their connection | After losing both |
|---|---|---|---|---|---|---|---|
| None | - | - | - | 59 | 18 ms | - | - |
| Outside asks for `/mirror`, 36 s | 8,426 connections/s | 0 of 1,415 | 1.2 ms | 59 | 21 ms | 0.01 s | 1.6 s |
| One stranger on both paths, 76 s | 2,292/s got a 404 for `/mirror`, 1,081/s opened `/pen` | 0 of 3,695 | 4.9 ms | 59 | 26 ms | 0.01 s | 1.6 s |
| One stranger sends messages in open `/pen` WebSockets, 36 s | The PC read and dropped 702,982 messages/s; at most 4 WebSockets at a time, one of them open for 9.8 s | 0 of 1,413 | 7.2 ms | 55 | 28 ms | 0.03 s | 1.6 s |
| Three addresses that want every place, 60 s | 35.9 of 36 places held; 11,058 connections/s, 2,792 a second asked for `/mirror` | 0 of 1,411 | 3.1 ms | 59 | 23 ms | 0.04 s | **41.6 s,** which was 6.0 s after the flood's end |

The PC's process had at most 168 MB and 32 threads in these floods.

**A flood that outlasts the minute.** Two addresses wanted all WebSockets and held 6.6 of the 8 on average, with 7,388 connections a second, for 98 s after the iPad had lost its pictures:

| What | In the round |
|---|---|
| Pictures | Away for as long as the attack lasted; 6 offers in vain |
| Pen | Held for 60.1 s, then free: 2,264 of 2,264 frames reached it while the attack went on. None of all 4,435 was too late, the slowest 5.8 ms. None that was sent before the loss is missing |
| Without a new yes | No offer and no picture |
| After the attack | Somebody said yes 1.0 s after its end. That yes was refused. After a second one a picture came, 10.0 s after the first and 11.0 s after the end |

**After a long attack it is normal that the first yes is refused** when it comes right after the end, and a **second yes** is needed. It was so in six of the seven rounds in which the
iPad was kept out until the end (8, 10 and 12 to 15); the pictures came 10.0 to 10.1 s after the first yes. Only in round 11 did the first yes work, after 6 ms. The judge allows 22 s.
In round 9 the pictures were back 30 s after the loss, in the flood.

- **Pictures that run don't notice any of it,** nor does the pen beside them.
- **Two addresses are enough, for the pictures and for a new iPad.** Each may have 4 of the 8 WebSockets, and the pen of the iPad has one. For the pictures it is the long flood
  above. On `/pen` it was measured on 2026-12-29 in two runs, each with one flood of 36 s (never a result). Strangers who only want WebSockets (`20261229-194050-3430468e`) held 7 of the 8 while the iPad drew and then all 8:
  no new iPad got in during the flood. That is one iPad, the only one that tried: it asked in the last 12.5 s, waited 16.7 s, and was in 4.2 s after the end. Those of "own-several" (`20261229-193706-7bc454f8`), of whose places only a third ask for a WebSocket, held 6.7 on average:
  15 new iPads got in at once or within 0.6 s, and one waited 7.5 s, until 3.8 s after the end. None of the 1,560 frames of either run was late. **The limit accepted for `/pen` with two addresses rests on these two runs,** one of each kind. They ran on `83f1de9` with
  temporary changes of the test program that no commit has. The names are those of their folders under `.build/attack/`, with a copy of that code; git ignores them, so they exist only on the PC that ran them. "own-several" itself keeps three addresses, because it is about all 32 connections, and two may have 24.
- **They can keep the pictures away after a drop for as long as the attack goes on, and nothing prevents it.** The iPad's connection for
  them counts as a new one. The pen is held too, but only for up to a minute ([ADR 0016](adr/0016-live-mirroring.md), threat 36); after that minute
  mirroring is over, the pen is free although the attack goes on, and only a new yes on the PC shows the screen again.
- **Why the return comes in steps of 10 s.** In the seven rounds with floods of full length (3, 4, 5, 7, 11, 13 and 15) it took 10.1, 0.04, 20.1, 0.02, 0.03, 0.06 and 0.04 s after losing the pictures' connection to three addresses' flood, and 11.6, 1.6, 1.6,
  21.6, 15.9, 1.6 and 41.6 s after losing both. That is the time until the first offer, and 10 s for each one that is refused. After losing both, the pen's connection has to come back first: in 1.6 s when it
  worked at the first try, in round 11 only after 5.9 s; one refused offer made that 15.9 s. The 41.6 s were 1.6 s and four refused offers. An iPad asks once for each offer,
  and the app and the page do the same. In the flood its take is refused with an empty 404, which is a release's answer to every refusal and doesn't say which limit it was. The figures point to the listener's total of 8 WebSockets (`ListenerLimits.cs:14`): in the long flood the two strangers held 5 to 7 in each second (median 7), and the iPad's pen has one. The iPad's own limit of 4 (`ListenerLimits.cs:16`) was not near, with only its pen's connection open. So the PC's wait until the iPad's **own** lost connection has freed its place isn't expected to shorten these steps. While the strangers hold the places the PC makes no new offer, because the old one still counts as waiting
  (`SessionServer.Mirroring.cs:500`) for its 10 s (`Mirroring.cs:25`, `Mirroring.cs:62`). So the delay counts from the iPad's loss, not from the end of the
  attack. After that end the PC still needs up to 10 s to close the strangers' silent connections (`PenSocket.cs:79`, `ListenerLimits.cs:31`).
- **What the maintainer accepted on 2026-12-29, for the first release only:** an attacker in the same home network with two or more addresses, when the iPad loses its connection
  during the attack, can keep the pictures away for as long as the attack lasts, and the pen for up to one minute. Then mirroring is over and needs a new yes at the PC, and right after the attack a second yes may be
  needed. **On `/pen`,** also with two or more addresses, a new iPad, or one that lost its connection, can be kept out for as long as the attack lasts; an iPad that loses both connections falls under this. The
  decision was made with the figures for two addresses. They see and control nothing. A place kept free for the iPad's own address is a possible later remedy, not decided. **Not accepted:** a picture
  that others see, a late pen frame of an iPad that is connected, or a lock-out that goes on after the attack.
- **Others behind the iPad's own address can hold its pictures up,** which is accepted (threat 37). In the 15 [rounds](#the-rounds-with-mirror) an iPad that asked at once had them within 2.5 s in
  41 of 45 tries; the other four took 3.7, 4.3, 5.8 and 7.0 s. One that let the offer wait for 1.5 s needed from 1.5 to 9.8 s. This iPad
  asks for the same offer again and again. The app and the page don't: they need the next offer, up to 10 s later.
  - **Two runs outside those rounds had this row too** (the two on `/pen` with two addresses, above). In `20261229-193706-7bc454f8` one that asked at once took 3.1 s. In `20261229-194050-3430468e`
    one that asked at once got them **"never".** That means: not within the 12 s for which it kept asking for that one offer, which was good for 10 s. It didn't take a later offer in that time.
    The next iPad, a new session, had them after 1.6 s.
  - **Threat 37 fits that "never", but it isn't proven.** The others held 3 WebSockets at most, which with the iPad's pen are all 4 of the address, and one of theirs stayed open for up to 9.7 s, almost as long as the offer.
    But the test doesn't note what the PC answered to each of the iPad's tries, so another cause can't be ruled out `[NEEDS VERIFICATION]`.
  - In the short rounds of the breaks, where a protection is missing, the row had longer waits as well, up to 8.9 s for one that asked at once, and "never" also with two breaks that concern `/mirror` itself.

##### The rounds with `/mirror`

All on 2026-12-29. Rounds 1 to 5 ran on an older product (`agent/src` tree `845a97a`), rounds 6 to 10 on that of main commit `296b157`,
all before #179, and rounds 11 to 15 on that of `5cf2e31c`. The test program was `11c677b` for 1 to 5, `cab653f` for 6, `1f4ebd1` for 8 to 10, `83f1de9` for 12
and `08d8c5f` for 14, each with uncommitted changes in `agent/`; rounds 7, 11, 13 and 15 ran as committed. These commits were local and are squashed into one.
Two times are those of the flood from three addresses: until the pictures were back after losing their connection, and after losing both.

| Round | Test | What it was | Result |
|---|---|---|---|
| 1 | `11c677b` | `--only-mirror --no-floods` | No result: the script called the judge wrongly |
| 2 | `11c677b` | `--only-mirror --no-floods` | Not passed: 2 rows not tested, by faults of the test |
| 3 | `11c677b` | `--only-mirror`, floods of full length | Every row that ran passed. 10.1 and 11.6 s |
| 4 | `11c677b` | Whole | **Not passed: 5 rows not tested,** by faults of the test. 0.04 and 1.6 s |
| 5 | `11c677b` | Whole | Every row passed. 20.1 and 1.6 s |
| 6 | `cab653f` | `--only-mirror --short`, after a change of the test program | Every row passed, never a result. 0.03 and 1.5 s |
| 7 | `b5cadc3` | Whole, with the iPad that comes and goes | Every row passed. 0.02 and 21.6 s |
| 8 | `1f4ebd1` | `--only-mirror --short`, with the message flood and the one that outlasts the minute | Every row passed, never a result. Two yeses needed after the long flood; its slowest frame 96.6 ms |
| 9 | `1f4ebd1` | The same | **Not passed: two frames too late in the long flood,** by 118.7 and 102.1 ms with a limit of 100.7, 82 s into it. The judge of that time said only "not tested", because the pictures had come back after 30 s, and so hid them. Then the strangers were changed to ask for WebSockets only |
| 10 | `1f4ebd1` | The same | **Missed by the long flood: 1 of 4,438 frames too late,** by 104 ms, 0.3 s before the pictures were lost, its neighbours at 54 to 87 ms. Two yeses needed again |
| 11 | `7af8ee5` | Whole; three addresses in the long flood | Every row passed. 0.03 and 15.9 s. The first yes worked |
| 12 | `83f1de9` | `--only-mirror --short`, two addresses in the long flood from here on | Every row passed, never a result. Two yeses needed |
| 13 | `08d8c5f` | Whole | **Not passed: 36 of 37.** The long flood missed: 1 frame "lost before" the pictures were, of 4,433 none too late. 0.06 and 1.6 s. Two yeses needed |
| 14 | `08d8c5f` | `--only-mirror --short`, with the time at which each frame was sent | Every row passed, never a result. Two yeses needed |
| 15 | `4d7ce64` | Whole | **Every row passed: the round above.** 0.04 and 41.6 s. Two yeses needed |

**What round 13 missed, and why the rule was made more exact.** The frame was due 0.04 ms before the iPad dropped its pictures, and its neighbours arrived. The judge went by the time at which a frame
was due, but the iPad sends it up to some milliseconds later (0.6 ms in the middle of round 15, 4.0 at most). A frame sent after the drop belongs to the minute in which the PC holds the pen on purpose. That this happened to that frame is
**inferred:** round 13 has no times of sending. Since round 14 the iPad notes them, and the moment just before it drops the pictures. "Lost before" now counts each frame sent before that moment that never came, and each one
without a time of sending. Nothing else is allowed for. In round 14 the case was seen: a frame due 0.23 ms before the drop, sent 0.38 ms after it, never came. Late frames still count from the time they were due, with a limit of 0.
**The program itself promises nothing for a frame sent just before the drop:** the frame and the drop come on two connections, and the PC holds the pen as soon as it sees that the pictures' one is over
(`FollowMirroring` in `SessionServer.Mirroring.cs`). So such a frame could be held too, and the judge would call it missed.

**Each of the three short rounds 8 to 10 had a stall of about 100 ms in the long flood:** the slowest frame took 96.6, 118.7 and 103.7 ms.
The whole rounds after them, on the product of #179, had none: 7.5, 9.4 and 5.8 ms. **The cause isn't known:** the iPad's program, the containers' network or the PC's.

**It finds something.** `--breaks` takes one protection at a time out of a copy. On 2026-12-29, on a release, **all 15 were caught, on the same commit as the whole round with `/mirror`,**
in short rounds that took 1,747 s together. The nine for the pen's path:

| Taken out | Rows that missed their limit |
|---|---|
| Outside senders are let in | Outside, second adapter, the count, outside 200 at once |
| Refused without a reset | Outside, second adapter, the PC itself, outside 200 at once |
| No limit of connections per address | The stranger's 200 at once: all 32 places taken, a new iPad waited 7 s. The stranger who wants every place: it had 32.4 on average, and no new iPad got in |
| Each refusal takes 20 ms | Both floods from outside: the queue was full and a new iPad waited 16 s. The stranger's 200 at once: 146 not yet refused after 1 s |
| The port closes after an error | The accept itself fails: a new iPad didn't get in within 16 s |
| A silent WebSocket may stay | Three addresses: after the end no new iPad was in for 15 s, until the strangers' program ended |
| Looks may take as long as they like | A look takes too long: 12 of 12 new iPads got in meanwhile, and 11 on connections from before |
| "Stop waiting" leaves the port open | "Stop waiting": everybody still got in |
| The 10 minutes have no end | The port was still open after 700 s of its clock |

Six more, for what only `/mirror` has. `--only-mirror --breaks` runs the six alone:

| Taken out | Rows that missed their limit |
|---|---|
| `/mirror` answers any address while an offer waits | A stranger, another paired iPad, a removed iPad: each got a WebSocket |
| An offer that is taken still answers | The iPad's own address: a WebSocket while pictures ran |
| The first packet needs no key | Others behind the iPad's address: they got bytes of the encrypted pictures |
| No look at how old the last look is | A look takes too long: the offer was taken on connections from before |
| A pause has no end | An iPad left alone: still there long after 20 minutes. **At first it was not caught:** the test's iPad waited for ever and left no note. Before that it was caught once for a wrong reason. Now the wait has an end |
| Another monitor doesn't end the pictures | Every end closes it: after the change of monitor the connection stayed, and the source made 278 more pictures |

**What it doesn't show:**

- **The stranger's two floods don't notice a missing limit per address:** they give each place back at once. Seen in a short round with
  64 on the go. That is why part A also has the row with 200 that stay.
- "No byte read by us" isn't seen directly `[NEEDS VERIFICATION]`. It follows from the reset, the count, and that no refused sender was ever given to Kestrel.
- **Linux instead of Windows,** all on one PC, without a real network's delay. The PC's container had 1.5 processors, a sender 0.75.
- The router's own address is made by a program that passes the bytes on, because the image has none for address translation. For the PC
  that is the same.
- **On `/mirror`:** the real source of pictures, which is for Windows only; a WebSocket opened before a long look whose first packet comes during it
  (a unit test has it, `MirrorSocketTests`); and what Apple's WebSocket and the app do.
- **A frame lost between two losses of the pictures.** When the iPad of the long flood gets its pictures back in the flood, it drops them again. A frame that never came between the first
  drop and the moment when the pen is free after the last one is neither counted nor told: "lost before" ends at the first drop, and the count afterwards starts when the pen is free. A frame there that came
  late does count. Round 15 had one loss, so it isn't affected; rounds 8 and 13 had two.
- **The packet budget of the iPad's own address: untested.** Whoever sends from that address can send so many wrong first packets that none of its
  budget is left for the iPad's own. It is the same class as threat 37: who shares the iPad's address can hold its connections up, and gets no picture.
- **It isn't the packaged program.** The listener, the session server and the part that opens and closes the port (`Connection.cs`) are the
  product's, compiled as a release. The rest of the program is for Windows only: the network, the firewall, the list of iPads and the pen are
  made up (`agent/tests/Attack/StandIns`). One file is added for Linux:
  [`HKDF.cs`](../agent/tests/Fuzz/LinuxOnly/HKDF.cs), without which no handshake works there. The breaks change one place more, in their copies.
- **The app's own waits.** After a lost connection the app tries again after 0.5 s, then more and more slowly, up to every 30 s
  (`RetryPlan.swift`). The made-up iPad tries every 0.5 s. So after a long flood a real one can take up to 30 s more, unless somebody starts it anew.
- **All 32 connections and 8 WebSockets taken at once.** Three addresses may have 36 of these 40 places. With no WebSocket left nobody new
  gets in either way.
- **Half-open TCP connections** (a flood of the first packet alone). They need raw packets, which these containers may not send.

**To run it:** `bash scripts/dev/attack-test.sh`, 17 minutes, on a release; with `--development` on a development build. `--breaks` takes
33 and a build for each, and `--no-floods` 2.5. `--only-mirror` leaves out the rows of the pen's path: over 6 minutes, or 2 with `--no-floods`. None of these is a result, nor is
`--short`. It needs Docker and the SDK image of `scripts/fuzz.sh`, and downloads nothing. It says
which commit and which build it tested, and whether `agent/` had changes.

**What it leaves:** at the end and after Ctrl+C the script removes its own eight containers and three networks, looks again, and says
"LEFT IN DOCKER: nothing", or what is left, or "UNKNOWN" when Docker doesn't answer. The same lines are in `clean-up.txt` with the results.
Tried on 2026-12-26 with the real Docker, once to the end and once interrupted while nobody read the output any more: both left Docker as it was. After
a hard kill (`kill -9`, the task manager, a power cut) nothing is cleaned: the containers end by themselves after 20 minutes at most, but the
networks stay, and the next run names them and doesn't start. With `--keep` the networks stay for the next `--keep`. **"The network ... has addresses of this test"**
means that some are still there. If no other attack test is running, remove those that it names, for example after `--keep`:

```bash
docker network rm umbrapen-attack-kept-home umbrapen-attack-kept-outside umbrapen-attack-kept-second
```

**Why the networks are of Docker's kind `macvlan`.** For an `--internal` network of the usual kind, "firewall rules are set up to drop all
traffic to or from other networks" ([source][vpn]), and what our router passes on comes from another network. That this really stops
the router wasn't tried `[NEEDS VERIFICATION]`. That a `macvlan` network without a parent adapter leads nowhere, and that Docker's own machine has no
address in it, isn't taken from a source either `[NEEDS VERIFICATION]`. So the program itself looks before each flood, and stops when its
container has a default route, an address or a route outside the test, or a way to one of seven addresses elsewhere (`TestNetwork.Check`).
Docker loaded Linux' modules `macvlan` and `dummy` in its machine for this: they weren't in `/proc/modules` before the first use, and were after it.
They should go when that machine restarts `[NEEDS VERIFICATION]`.

**Part B, on Windows, by the maintainer,** from written steps and only on their own network and devices.

**Cut short on 2026-12-30 by the maintainer, for the first release only.** The list below stays as it was planned. This is what counts now:

| Number below | Now |
|---|---|
| 1, the rule | Done on 2026-12-26 |
| 2, and of 6 and 7 the public network, with the iPad | **Kept,** as [one short test](#the-attack-tests-package), together with an update from version 1 to version 2. **Passed on 2026-12-30** |
| 3, a device from another network | **Dropped, the risk accepted** |
| 4, the floods from a second device | **Dropped, the risk accepted** |
| 5, WSL and the wrong adapter | **Dropped, the risk accepted** |
| Of 6: a VPN, switching to another network, and cable and Wi-Fi together | **Dropped, the risk accepted** |

**Why:** 3 and 4 passed between containers (part A) and need a second device by hand, and a stranger without a pairing can neither draw nor see the
screen. **All of it is looked at again** if testers report trouble or the listener changes.

**Nobody may write that part B passed.** What stays unproven is [listed below](#left-out-and-what-stays-unproven).

The list as it was planned:

1. **First of all, step 0:** install the test package, read the rule that Windows made from the manifest, and compare it with F2. First
   without administrator rights, and with them only if that gave no rule. Then update the package and read again: one rule, for the new
   path. Then uninstall it: the rule is gone. **Done on 2026-12-26: a package from loose files got that rule without administrator
   rights. The [steps and the result](#step-0-by-hand-what-rule-does-windows-make) are below.**
2. The iPad on the same Wi-Fi connects and draws.
3. A second device that reaches the PC through a router from another subnet, for example by the home router's VPN, asks for the page.
   - The count of refused senders goes up: passed.
   - Nothing arrives and the count stays: nothing was tested. Find another way in.
   - **The page loads: stop.** Either the router hid the sender behind its own address, or the check failed. Umbrapen
     doesn't show which address it saw. While the page is open, this shows it on the PC `[NEEDS VERIFICATION]`:
     `Get-NetTCPConnection -LocalPort 47810 -State Established`, under `RemoteAddress`. The router's own address means a hidden sender,
     so test again in another way. **Without the address the result is "not known", never "passed".**
4. The same device floods the port in both ways, with nobody connected and while the iPad draws. The limits above hold, and the
   port stays open. **Then the same device joins the iPad's own Wi-Fi** and sends the two floods of part A's stranger: a request for a
   page that isn't there, and `/pen` opened and closed at once. The same limits, again with nobody connected and while the iPad draws.
   The Wi-Fi itself can become the narrow point: compare with a flood of the same size to another device at home.
   **On the whole release** also while the iPad shows the PC's screen, on `/pen` and `/mirror` at once, and remove the iPad once while it does. It is the
   real screen, so close everything but an empty drawing first.
5. From a virtual network of the PC, such as WSL: a request with its own address is refused. One with a made-up address of the
   home network gets no connection. If it does, the claim about the wrong adapter is false, and N3 has to change.
6. While the iPad is connected: switch to another network, set the network to public, start a VPN that overlaps. Each closes the
   port within about 3 s. With cable and Wi-Fi together, the text shows, or N7 works as written.
7. With the network set to public, neither device gets in.

### The attack test's package

**One short test by the maintainer, with their PC and iPad alone** (decided on 2026-12-30). It answers two questions: does an update keep the
paired iPad, and does the port close when Windows calls the network public?

**Done on 2026-12-30, and all of it passed,** on a release built from main commit `bf99510` with nothing changed:

| Tried | What came out |
|---|---|
| Version 1.0.0.0 installed | `look`: exactly one rule, in the wanted form. The iPad was paired and drew |
| The network set to public, with the iPad connected | The port was closed and the iPad's connection gone about 0.3 s after Windows reported the change |
| While it stayed public | Closed for all of the 25 s, and nobody connected. The steps ask for 30 s |
| Private again | The port was open about 3 s later, after a click on "Connect iPad". The iPad connected about 9 s after that, by a tap on "Search for my PC", because its automatic tries had ended |
| The update to 1.1.0.0 | One rule, for the new version's place. The iPad was still paired, connected without a code about 4 s after the port opened, and drew |
| The control: version 1.1.0.0 started from its folder, outside its package | "Another rule in Windows Firewall is in the way.", and no code. So the switch really depends on the package. It made a new folder `Umbrapen` in the usual place, as a program outside a package does |
| Removed | The third answer of `remove`, about the usual folder, was yes, because of the control. The program, its data in the package and its rule were gone |
| Developer mode off again | The SSH services, their firewall rules and the number of inbound rules were the same as before the test |

The port and the connection were read several times a second from outside the program. **Not confirmed one by one:** the words in the window while the
network was public.

**The steps stay here to repeat the test,** for example when the listener changes.

**What is tested:** the release as people get it, with its own .NET, and one difference: the switch of rule F6, which takes a firewall rule for any
sender. The guard for the Store refuses a package with that switch or with this test's name.

**While it is installed, only Umbrapen itself keeps other networks away from the open port. So remove it the same day.** Your own Umbrapen's
firewall rule isn't touched. Its iPads and settings wait in a renamed folder.

**Closing the window doesn't quit Umbrapen.** Wherever a step says "quit", right-click its icon near the clock and choose "Quit".

**You can stop after any step:** go to [the way back](#the-way-back). Also when something looks different from what is written here: write it down first.

**Don't send anyone a picture of Windows' network settings,** and don't scroll down there: the PC's addresses are further down.

**Send only the lines that a step asks for.** `prepare`, `register`, `remove` and Windows' own errors also show folders, and those can hold the name of your
account. Replace your name and folders before you send anything else. `look` shows none.

#### Get ready

1. Quit your own Umbrapen: right-click its icon near the clock and choose "Quit".
2. Open PowerShell from the Start menu, the normal way, **not** as administrator. Go to the repository's folder with `cd`.
3. Take the first look at [developer mode's traces](store-package-test.md#developer-mode-look-before-and-after), with the command there. Copy the
   answer into a note.
4. Open Settings and search for "Developer Mode". **Write down whether it is on or off.** Turn it on, and nothing else on that page. **Windows asks for an
   administrator,** perhaps also when you turn it off. No other step needs one, unless a firewall rule stays at the end.
5. Press Win+R, type `%LOCALAPPDATA%` and press Enter. Rename the folder `Umbrapen` to `Umbrapen-before-test`. No such folder? Then go on.
   **Both folders are there? Stop:** an earlier test wasn't undone. Change nothing, and ask.
6. Build the package. You should see "Ready:", and below it "Built from commit" with a long number. **Send the agent that one line:** it says which code
   was tested. **Wait for the agent's answer:** only a commit that is on `main` counts, because nobody can look up another one later.
   Does it say that the files aren't exactly a commit? Stop, delete nothing, and ask.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 prepare attack
   ```

7. Install version 1. Type `yes`. You should see "Done."

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 register attack
   ```

#### The test

8. Look. You should see "Installed: the test's, version 1.0.0.0" and "exactly one rule". **"Not as wanted"? Stop,** and take the way back.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 look attack
   ```

9. Start "Umbrapen attack test" from the Start menu. You should see its window, **without any iPad in the list.** Is your iPad in it? Stop.
10. Choose "Add iPad". You should see a code. **Does the window name Windows Firewall instead?** Write its words down and stop.
11. Scan the code inside the Umbrapen app on the iPad, and choose "Allow" on the PC. The app asks first whether to replace your PC: say yes. You should
    see that the iPad is connected.
12. Draw a line in an empty picture. You should see the line on the PC.
13. Look, with the command of step 8. You should see "Running: the test's, version 1.0.0.0" and "Port 47810: open".
14. **The public network.** Open Settings, "Network & internet", then "Properties" of the network that you use. Leave the iPad connected, choose "Public
    network" and count the seconds. Within about 3 you should see "The network changed" in Umbrapen's window, and the pen no longer draws.
15. Look again. You should see "Port 47810: closed". **Still open? Write that down, and quit the test at once.**
16. Choose "Connect iPad". You should see "Windows treats this network as public". Wait half a minute: the iPad must stay out. **Does it connect? Write
    that down, and quit the test at once.**
17. Choose "Private network" again, in the same place as in step 14. Choose "Connect iPad" in Umbrapen. You should see the iPad connect and draw.
    If it doesn't connect by itself, tap "Search for my PC" on the iPad.
18. Quit "Umbrapen attack test" with "Quit" at its icon near the clock. Closing the window isn't enough.
19. Install version 2 over it. Type `yes`. You should see "Done."

    ```powershell
    powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 update attack
    ```

20. Look. You should see "version 1.1.0.0" and "exactly one rule". So the rule is for the new version's place.
21. Start "Umbrapen attack test" from the Start menu. **You should see your iPad in the list.** Is it gone? Write that down: it is the result. Then take
    the way back.
22. Choose "Connect iPad" and open the app on the iPad. You should see that it connects **without a code,** and a line that you draw.
23. Look. You should see "Running: the test's, version 1.1.0.0" and "Port 47810: open".
24. **The control.** Quit "Umbrapen attack test" with "Quit" at its icon. **Only if your own folder is still called `Umbrapen-before-test`,** or you never had
    one: in File Explorer, open the repository's folder, then `agent\packaging\store-test\bin\attack\1.1.0.0`, and start `Umbrapen.exe`. It is the same
    program behind the same rule, but outside its package. Choose "Add iPad". You should see "Another rule in Windows Firewall is in the way."
    **Does a code show?** Then the name of the package isn't checked: write that down. Quit it in both cases, at its icon. That was the test. Now the way back.

#### The way back

Do all of it, also after stopping early.

1. In Settings, "Network & internet", "Properties": choose "Private network" again, if it says "Public network".
2. Quit "Umbrapen attack test" with "Quit" at its icon near the clock. Closing the window isn't enough.
3. Remove it. It first says where the test kept its files: yes, yes and no are right. **After step 24 the third is yes** (seen on 2026-12-30), because a program outside its package
   keeps its files in the usual folder. Write down only these three words, not the lines: they show your account's name. Type `yes`. You should see "The program is gone: UmbrapenPackageTest."

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 remove attack
   ```

4. Look. You should see "the test is not installed, and it has no firewall rule". Did a rule stay? The answer says how to switch it off.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\package-test.ps1 look attack
   ```

5. Press Win+R, type `%LOCALAPPDATA%` and press Enter. Is there a new folder `Umbrapen`? After step 24 there is one, from the control (seen on 2026-12-30);
   without that step there should be none. If there is one, rename it to `Umbrapen-from-test`, delete nothing, and write it down.
6. Rename `Umbrapen-before-test` to `Umbrapen`.
7. If developer mode was off in step 4 of "Get ready", turn it off again. Then take the
   [second look](store-package-test.md#developer-mode-look-before-and-after) and compare it with your note.
8. Start your own Umbrapen. Choose "Add iPad" and pair the iPad again: the app remembers one PC only, and that was the test.

#### What it can't show

- **The dropped parts of part B:** [below](#left-out-and-what-stays-unproven).
- **A Store update.** Both versions come from folders, without a signature, and hold the same program: only the version number and the folder differ. So it
  shows that Windows keeps the pairings and renews the rule, and not that a newer program can read an older one's files.
- **A package with another name.** The control shows that the switch does nothing outside a package. That it does nothing in a package with another name is
  shown by `FirewallTests` alone, with made-up packages.

#### Left out, and what stays unproven

**Decided by the maintainer on 2026-12-30, for the first release only:** the parts of part B in this table aren't tried on a real network, and the risk is
accepted. They are looked at again if testers report trouble or the listener changes.

| What nobody has seen on a real network | What there is instead |
|---|---|
| The real Umbrapen on real Windows turns away a real device from another network | Automatic tests of the rule (`SenderCheckTests`), and part A in Linux containers |
| What a flood does to the real program over Wi-Fi, to an iPad that draws, connects or shows the screen. What Windows' own accept does when a stranger resets a connection (S3b) | Part A in Linux containers |
| The port closes when a VPN reaches into the home network. An ordinary VPN for all traffic doesn't close it, on purpose (N3) | Automatic tests with made-up adapters and routes (`HomeNetworkTests`) |
| The port closes at a real switch from one network to another | Automatic tests with made-up networks (`ConnectionTests`). The short test changes the same network from private to public |
| Cable and Wi-Fi together keep the port closed, and the window says why | Automatic tests with made-up adapters (`HomeNetworkTests`). Using both together (N7) comes later, with its own review |
| A request from WSL with its own address is refused, and Windows never takes one with a made-up home address on a virtual adapter `[NEEDS VERIFICATION]` | For the first half `SenderCheckTests`. For the second only [Microsoft's description][host] of what Windows drops by default. Pairing and encryption still stand behind it |

## Step 0 by hand: what rule does Windows make?

**Done on 2026-12-26** by the maintainer, on Windows 11 without administrator rights. **The plan goes on with step 1.**

| When | Result |
|---|---|
| Version 1.0.0.0 registered | `RESULT: exactly one rule, in the wanted form.` |
| After the update to 1.1.0.0 | `RESULT: exactly one rule, in the wanted form.` |
| After the removal | No rule |
| Before the test and after it | The total number of rules was the same, and so were the firewall's SSH rules |

The steps stay here to repeat the test: about 5 minutes, plus the switch for developer mode.

**What stays on your PC afterwards: nothing,** when you go on to the last step or take [the way out](#the-way-out). Only ordinary build
files in the repository's folder and perhaps lines in Windows' own logs remain. Two things could stay against our expectation. For
both, the steps look and say what to do:

| What it changes | How it goes away |
|---|---|
| A test package `UmbrapenFirewallTestPackage`, for your account, and its build | `remove` |
| Perhaps one firewall rule, which Windows makes for the package | It should go with the package. If it stays, `look` shows how to remove it |
| Developer mode, if it is off. With it, Windows adds developer features and **firewall rules for SSH**, a way to reach the PC from the network ([source](raw-sources/ms-msix-ways-to-install.md)) | The same switch. On the maintainer's Windows 11 no SSH rule was left after it was off again (2026-12-30). Another version of Windows can differ, so step 13 looks |

**Who can connect meanwhile?** To the test program nobody: it opens no port, and nobody starts it. So the rule lets nobody in, if Windows ties
it to that program. That is one of the things we want to find out, so your own Umbrapen is closed during the test.

### The way out

**You can stop after any step:** also when a window was closed, the PC restarted, or `update` failed. Do this, and only then think
about the result:

1. Open the same kind of PowerShell window as the one in which you ran `register`: an ordinary one, or "Run as administrator". Go to
   the repository's folder, as in step 2 of [The steps](#the-steps).
2. Take the package away. Type `yes`. You should see "Done: the package is gone." or "There is nothing to remove."

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 remove
   ```

3. Look. You should see "nothing that names this test is in the firewall". If a rule stayed, do what `look` says.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look
   ```

4. Do [steps 12 to 14](#the-steps): developer mode off, the second look at SSH, and your own Umbrapen again.

**`remove` fails, also after a restart?** In the same kind of window, this takes away only the package, not its build. No answer
means that it worked. Its errors can show your name and folders: replace them before you send them to anyone.

```powershell
powershell -Command "Get-AppxPackage -Name UmbrapenFirewallTestPackage | Remove-AppxPackage"
```

Then go on with 3 above.

### The steps

Copy one command at a time and wait for its answer. Otherwise the next one lands in the question that waits for your `yes`.

**For your note, copy only the answer, not the line with `PS ...>`. Replace your name and folders before you send it to anyone.** The messages
of `prepare` and Windows' own errors can show them too.

1. **Quit your own Umbrapen:** right-click its icon near the clock and choose "Quit".
2. Open PowerShell from the Start menu, the normal way, **not** as administrator. Open the repository's folder in File Explorer, click
   its address bar and copy the path. In PowerShell type `cd "`, paste the path, type `"` and press Enter. Then check. You should see `True`:

   ```powershell
   Test-Path agent\packaging\store-test\firewall-test.ps1
   ```

3. Take the first look at SSH. **Copy the whole answer into a note.** Something may be listed already, such as `sshd`. It was there before
   this test, so leave it alone.

   ```powershell
   Get-Service | Where-Object { "$($_.Name) $($_.DisplayName)" -match 'ssh' } | Format-Table Name, DisplayName, Status
   Get-NetFirewallRule -Direction Inbound | Where-Object { "$($_.Name) $($_.DisplayName)" -match 'ssh' } | Format-Table Name, DisplayName, Enabled
   ```

4. Open Settings and search for "Developer Mode". **Write down whether it is on or off.** Turn it on; Windows asks for an administrator.
   Leave "Device discovery" and "Device Portal" off.
5. Build the package. This takes the longest. You should see "Ready:".

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 prepare
   ```

6. Look. You should see "nothing that names this test is in the firewall". **From now on, copy every answer of `look` into your note:**
   only the answer, not the line with `PS ...>`.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look
   ```

7. Register the first version. Type `yes`. You should see "Done." If Windows refuses, copy its answer and go to step 10.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 register
   ```

8. Look. You should see "exactly one rule, in the wanted form". **Anything else? Don't go on with step 9: go to step 10.**

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look
   ```

9. Update to the second version. Type `yes`. You should see "Done."

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 update
   ```

   Look. You should see "exactly one rule, in the wanted form" again, now with "version 1.1.0.0". Whatever you see, go on with step 10.

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look
   ```

10. Remove the package. Type `yes`. You should see "Done: the package is gone."

    ```powershell
    powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 remove
    ```

    Look. You should see "nothing that names this test is in the firewall", and the same number of rules as in step 6. If a rule stayed,
    do what `look` says.

    ```powershell
    powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 look
    ```

11. **Only if Windows refused in step 7, or step 8 said "Windows made no rule":** do the
    [round as administrator](#only-if-needed-the-round-as-administrator) now. Otherwise go on.
12. **If developer mode was off in step 4, turn it off again now:** the same switch.
13. Take the second look at SSH, with the two commands of step 3, and compare with your note. All the same? Good. If something is new:
    - Check that "Device discovery" and "Device Portal" are off, restart the PC and look once more.
    - A rule is still new? Open "Windows Defender Firewall with Advanced Security" as administrator. Under "Inbound Rules", find **each rule
      that the second look lists and your note doesn't,** and no other. Click it with the right button and choose "Disable Rule". Don't
      delete it.
    - A service is still new? Open Settings, **System > Optional features**, and remove "Windows Developer Mode", if it is listed. Don't remove
      "OpenSSH Server".
    - Write down what stayed.
14. Start your own Umbrapen again. Done.

### Only if needed: the round as administrator

It shows whether Windows needs administrator rights for the rule. **Only these commands run as administrator, never `prepare`:** it refuses.

1. In the ordinary window, build again, because `remove` deleted the build. You should see "Ready:".

   ```powershell
   powershell -ExecutionPolicy Bypass -File agent\packaging\store-test\firewall-test.ps1 prepare
   ```

2. Find PowerShell in the Start menu and choose "Run as administrator". **Does Windows ask for the password of another account? Then
   choose "No" and leave this round out:** the package would belong to that account. In the new window, go to the repository's folder, as in
   step 2 of [The steps](#the-steps).
3. **In this window,** do steps 7 to 10 once more. `look` should now say "This window runs as administrator: yes". Run `remove` in this window
   too, not in the ordinary one.
4. Close this window. Go on with step 12.

### What `look` tells

It only reads. It shows the rules of this test, and of all others nothing but their number.

**Whatever it says, clean up first:** step 10, then steps 11 to 14. The decisions in this table can wait until then. Only after "exactly one
rule, in the wanted form" in step 8 does the test go on with `update`.

| Answer | What it means |
|---|---|
| "exactly one rule, in the wanted form", twice, and nothing left at the end | Windows makes the rule of F2. The plan goes on with step 1 |
| "who may connect: wanted \*, found LocalSubnet", and nothing else differs | **Better than expected:** that is the narrow rule of F1, and no wider one is needed. After cleaning up: decide again |
| Any other line with "wanted ..., found ..." | Windows' rule isn't what F2 allows. After cleaning up: decide again. **"program: ... found none" is the one to clean up at once:** such a rule could let others reach any program on that port |
| "program: ... found the test program, version 1.0.0.0" after `update`, or two rules | An update leaves the old rule. Umbrapen would stay closed after each update. After cleaning up: decide again |
| "Windows made no rule", also as administrator | Windows doesn't make one for loose files, or not on this PC. See the signed way below |
| "PowerShell's own list has ..." | Two ways of reading disagree. Umbrapen reads the first one. Write both numbers down |
| "It also has: ..." | A limit that F2 doesn't speak of. It makes the rule narrower. Write it down |
| "1 rule stayed" | Uninstalling leaves the rule. Remove it as `look` says, as administrator, then `look` again |
| "nothing that names this test", but more rules on this PC than in step 6 | Usually another program or Windows added one. It could also be a rule of this test without its name. Open "Windows Defender Firewall with Advanced Security" as administrator and sort "Inbound Rules" by "Local Port". For 47810 there should be only your own Umbrapen's, "Umbrapen (iPad connection)". Any other one: "Disable Rule", and write it down |
| "could not be read" | Says nothing. Look once more. The same again? Take [the way out](#the-way-out) |

### What it can't show

- **Loose files aren't a Store install.** Microsoft's pages don't say whether they get a rule ([what was searched][loose]). Even a full
  success here has to be seen once more with the package that the Store delivers `[NEEDS VERIFICATION]`.
- **An ordinary window isn't an ordinary account.** If your account may act as administrator, this doesn't show what happens for somebody
  whose account can't `[NEEDS VERIFICATION]`.

### If loose files get no rule: the signed way

**Not built: it needs the maintainer's yes first.** The same two versions become package files, signed with a certificate that we make
ourselves and that this PC trusts ([source][loose]).

- **The risk:** the certificate goes into "Trusted People" of the whole PC. Until it is removed, whoever has its private key can sign a
  package that this PC accepts, for every account.
- **So the key goes first.** The certificate is for signing code only and expires after a day. We sign both versions, one after the other,
  and export the `.cer` file (next point). Then we delete the key at once, before the PC trusts anything:
  `Remove-Item Cert:\CurrentUser\My\<thumbprint> -DeleteKey`. After that nothing can be exported any more.
- **Only the public part is exported and trusted:** a `.cer` file, made with `Export-Certificate`, which leaves the private key out. Never a
  `.pfx`, which Microsoft's own steps use: it holds the private key, and importing it would bring the key into the PC's store.
- **Administrator rights** are needed to add the certificate and to remove it.
- **Undo,** after removing the package, with the certificate's own thumbprint:
  1. As administrator: `Remove-Item Cert:\LocalMachine\TrustedPeople\<thumbprint>`
  2. Delete the `.cer` file and the two package files.
  3. Look: `Get-ChildItem Cert:\ -Recurse | Where-Object Thumbprint -eq '<thumbprint>'` should show nothing.
  4. It still shows one, for example under "CA", the intermediate authorities? Windows may put a copy there when it makes the certificate
     `[NEEDS VERIFICATION]`. Remove it the same way, with the path that the look shows, then look again.

A Store package for a private audience would answer more, without a certificate, but needs the developer account.

[loose]: raw-sources/ms-msix-firewall-rule-for-loose-files.md
[kestrel]: raw-sources/kestrel-accept-path.md
[socket]: raw-sources/dotnet-socket-errors-and-reset.md
[rule]: raw-sources/ms-firewall-rule-properties.md
[host]: raw-sources/ms-strong-host-model-and-network-id.md
[origin]: raw-sources/ms-package-origin-and-path.md
[windows]: raw-sources/ms-routes-networks-and-package-signature.md
[routes]: raw-sources/ms-route-table-and-adapter-state.md
[vpn]: raw-sources/docker-networks-and-vpn-routes.md
[tailscale]: raw-sources/tailscale-address-range.md
