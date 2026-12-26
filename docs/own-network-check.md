# Only the own network: the rules, the plan and the attack test

The decision is in [ADR 0012](adr/0012-when-and-where-the-agent-listens.md#the-firewall-rule-of-a-store-install). **Prepared
only: nothing here is in force** until the ADR's conditions are met. "Outside sender" means a device that isn't on the subnet of
the one adapter Umbrapen listens on.

## Where the check sits

Today the check is a connection middleware (`agent/src/Network/PageListener.cs:105`). That is before HTTP, and there is no TLS.
But it isn't first. From [Kestrel's source][kestrel], v10.0.16, before our code looks at the sender:

- Kestrel's transport already reads what the sender sends into memory, 1 MiB at most by default.
- The connection already takes one of our 32 places (`agent/src/Network/ListenerLimits.cs:10`), until the check has run.
- Accepted connections wait for a thread in a queue without a limit.

Behind a rule for the local subnet that hardly mattered. Behind a wider rule it lets an outside sender crowd out the iPad. So the
check moves to **the accept itself: our own `IConnectionListenerFactory`.** It accepts the socket, looks at the sender, and only
then gives the socket to Kestrel's public `SocketConnectionContextFactory`. Not chosen: binding alone, which picks the PC's address
and not the sender; and refusing before Windows answers, for which no .NET call is known `[NEEDS VERIFICATION]`.

**What an outside sender still costs:** Windows answers, so the open port can be seen. Each connection is accepted and reset, one
after another; none is kept, and none takes a place. Up to 512 can wait in Windows' queue (Kestrel's default). A flood can fill
that queue and delay the iPad. Without the firewall we can't prevent that; the attack test measures it against limits.

## The rules

Each is one test or more. "Built" means that the code does it today, in development builds; "new" means that it doesn't.

**The sender (at the accept)**

| # | Rule | Today |
|---|---|---|
| S1 | A sender outside the adapter's IPv4 subnet is closed before we read a byte of it and before it takes a place | Built later in the path; the position is new |
| S2 | 200 outside connections at once leave all 32 places free. The limit of 12 for each address is **counted once, at the accept, and given back when the connection ends, whoever ended it,** also Kestrel's own limit of 32. Test: go over 32 from several addresses, close all, then 12 from one address work again | New. Today the middleware counts and gives back (`PageListener.cs:230-243`) |
| S3a | **All work for one socket is guarded:** reading its address, its settings, handing it to Kestrel. [Each of these can throw][socket]. An error closes that socket, and accepting goes on | New. In Kestrel, an error that leaves the accept [ends it for good][kestrel] |
| S3b | An error of the accept itself is tried again after 100 ms. After 10 in a row the port closes and the user is told. A connection that its sender reset while it waited ([`ConnectionReset`, 10054][socket]) is no such error: it isn't counted and costs no wait, or a stranger could close the port. Whether Windows reports it with other codes too is `[NEEDS VERIFICATION]`: a test on Windows really connects and resets, many times, and the port stays open | New |
| S3c | "No more connections" is said to Kestrel only when we close the port ourselves | New |
| S4 | A sender with **any address of this PC** is closed. Something on the PC passes it on: a port proxy, a container, a VPN program. The iPad never has such an address | New: `LocalSubnet.Contains` says yes to them |
| S5 | Every build listens on IPv4 only, and an IPv6 address to listen on is refused. A sender written as `::ffff:a.b.c.d` is judged as `a.b.c.d`; every other IPv6 sender is closed | `NetworkReader.cs:28` gives IPv4 only. The refusal is new |
| S6 | The loopback address is never listened on, and a loopback sender is closed. **One exception:** an internal parameter that only tests pass, because they listen there. A test opens the port the way the app does, on a loopback address, and it must be refused | The app never chooses it. The refusal is new |
| S7 | The check inside Kestrel stays as well, for the sender only; it counts nothing. It is the same code, so **it isn't a second layer,** and it could hide a missing S1. So S1's test shows that no refused socket is ever handed to Kestrel, and S7's test runs without the check at the accept | Built, with the count |
| S8 | No other place opens a port. A guard searches `agent/src` for `Socket(` as a whole word, `.Bind(`, `TcpListener`, `HttpListener`, `UdpClient`, `QuicListener`, `KestrelServer(`, `UseKestrel`, `WebApplication` and `SocketTransportFactory`. Its control: it must find our own transport and `PageListener` | New. UDP needs its own decision, because a UDP sender's address can be made up |
| S9 | A refused socket is closed with [a reset][socket], so that nothing waits for the sender | New |

**The network (before opening, and once a second while open)**

| # | Rule | Today |
|---|---|---|
| N1 | One adapter that says it is Ethernet or Wi-Fi, with a router, on a network that Windows marks private. Public, domain and unknown networks stay closed. With several, closed, except N7 | Built: `HomeNetwork.Choose` |
| N2 | A subnet mask shorter than /16 or longer than /30 is refused: /0 and /8 are no home network, and /31 and /32 have no room for an iPad | Shorter is built (`LocalSubnet.cs:14`). Longer is new |
| N3 | The port stays closed when another adapter that is up **has an address whose subnet overlaps** the chosen one, **or a route into it** (the same length as the chosen subnet, or longer). Its senders would look local. The routes by which [a VPN takes all traffic][vpn] (0.0.0.0/0, 0.0.0.0/1, 128.0.0.0/1) are shorter, so a VPN alone doesn't close the port | Two private networks with a router are refused today. The rest is new; Windows' list of routes is [`GetIpForwardTable2`][windows] |
| N4 | The PC's address must be from 10.0.0.0/8, 172.16.0.0/12 or 192.168.0.0/16. So a PC directly on the internet stays closed, and so does Tailscale's [100.64.0.0/10][tailscale] | New |
| N5 | A change of address, mask, adapter, category, or of Windows' [id for the network][host], closes the port. It is noticed within about 1 s. **First we stop accepting,** then the pen is lifted and connections end; a client that doesn't answer can stretch that by about 2 s, so about 3 s in all. An error or a delay while we stop accepting never stops or delays the lift of the pen | Built for address, mask and category, but accepting stops last (`PageListener.cs:151-180`). The adapter, the network's id and the order are new |
| N6 | When Windows doesn't answer one of these questions, routes included, the port stays closed | Built: `Connection.Find`; routes are new |
| N7 | **Cable and Wi-Fi in the same home network** may be used together: chosen, as a later step of its own (below). The ADR's condition 2 leaves it out | Refused today, by N1 |

**Hotspots.** One of the iPad or a phone passes N1 when Windows marks it private; its router is then the iPad itself, so the router's
address isn't refused. The hotspot that the PC makes itself has no router and isn't served. The port on the home network stays open
beside it, and S1 closes the hotspot's guests.

**The firewall rule (before opening).** All enabled inbound rules that name our program are read, as now.

| # | Rule | Today |
|---|---|---|
| F1 | The narrow rule of the script is accepted, as now | Built |
| F2 | **Accepted, new:** a rule for any sender (`*`), only when everything else is as narrow as before: allow, TCP, our one port, our own program's path, the private profile alone, edge traversal "deny". And only when Umbrapen runs from a package with [the Store's signature][windows]: a package installed from loose files or signed by somebody else doesn't count | New |
| F3 | Refused: any other rule for our program. All ports, a list or a range of ports; UDP or all protocols; the public or domain profile, also together with private; a list of addresses; a block rule; [edge traversal][windows] "allow" and both kinds of "defer", which are for tunnels from the internet | Built, except edge traversal, which isn't read |
| F4 | Every other copy still needs the narrow rule | Built, as the only case |
| F5 | One refused rule beside a good one is enough to stay closed. No rule, or a list that can't be read, too. The rules are read at each opening, not while the port is open | Built |
| F6 | **The test package:** a build switch accepts F2 without the Store's signature, so that the attack test can reach the port. The switch works only under the test package's own identity (`UmbrapenPackageTest`). It is never released: a guard opens **the very package that is uploaded** and refuses it when it has the switch's mark or that identity. The test package is the control, where both must be found | New |

**Not judged: rules that name no program.** They can open our port as well, today too (`spec-v0.md` §6). Umbrapen can't tell a rule
for all programs from one that belongs to another Store app: [the field for it was empty][rule] when read without administrator
rights. Refusing them all would shut Umbrapen on ordinary PCs. The sender's and the network's rules hold whatever such a rule
allows. The same goes for a firewall that is switched off, which the program doesn't read either.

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
[packets that arrive on the wrong adapter][host] `[NEEDS VERIFICATION: on Windows 11]`, so it couldn't reach the cable's address; part B tests that. It is a step of its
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
| Another network uses the same addresses (N3) | "Another connection on this PC, such as a VPN or a virtual machine, gets in the way of your home network. Switch it off and try again." |
| Not a home network (N2, N4) | "Umbrapen only works on a home network, and this one looks different. Connect the PC to your home Wi-Fi and try again." |
| Accepting keeps failing (S3b) | "Umbrapen can't take connections right now. Choose Add iPad to try again. If that doesn't help, restart Windows." |
| Another firewall rule (F3) | Today's text |
| No rule, in a Store install | "Windows Firewall doesn't let your iPad in yet. Install Umbrapen again from the Microsoft Store and try again." `[NEEDS VERIFICATION: that this makes the rule]` |
| An outside sender was turned away, **while a code shows or Umbrapen waits,** once each time | "A device on another network tried to connect and was turned away. If it was your iPad, connect it to the same Wi-Fi as this PC and turn off its VPN." |

At any other time a refused sender shows nothing, so that a stranger can't make messages appear. S4's senders never do. The problem
report gets the number of refused senders, up to a limit, and never an address.

## The plan

Tests first in every step; each new test is seen to fail once.

| Step | Files | Tests to write first |
|---|---|---|
| 0. **What rule does Windows make?** Part B, 1 | The manifest of the test package, with the firewall rule | None: the maintainer reads the rule. If it hasn't F2's form, stop here and decide again |
| 1. The sender's rules | `agent/src/Network/LocalSubnet.cs`; new `SenderCheck.cs` there | S4, S5, S6, N2: a table of senders, masks and answers |
| 2. The accept | New `agent/src/Network/OwnNetworkTransport.cs`; `PageListener.cs`, `RemoteBudgets.cs`; a new guard | S1, S2, S7 to S9; one test each for S3a, b and c, with a listener that fails on order. On loopback, with S6's parameter: subnet 127.0.0.0/16, the PC as 127.0.0.1, the iPad as 127.0.0.2, an outside sender as 127.1.0.1. Existing tests change to 127.0.0.2. Dropped, by S5: `The_ipv6_loopback_address_works_too` (`PageRequestTests.cs:218`); the `::1` case at line 242 there changes to "refused". For N5's order: a listener that fails or hangs when it closes, and the pen is lifted all the same. `PageCloseTests` must still pass: closing has a workaround for .NET (`PageListener.cs:173`) |
| 3. The network | `agent/src/Platform/HomeNetwork.cs`, `NetworkAdapter.cs`, `NetworkReader.cs`, `NetworkListManager.cs`, a new reader of routes | N3 to N6 with made-up adapters and routes (`HomeNetworkTests`, `ConnectionTests`), the VPN's three routes among them |
| 4. The texts and the count | `agent/src/App/ProblemTexts.cs`, `ConnectionProblem.cs`, `LogEvent` | Each text without an address; at most one notice for each opening |
| 5. The attack test, part A | New `agent/tests/Attack/`, run by hand | Below |
| 6. The firewall rule | `agent/src/Platform/Firewall.cs`, `FirewallRule.cs`, a guard for the package that is uploaded | F2 to F6: every case of `TooWide` stays refused, in every kind of package. **Only the test package accepts F2 now** |
| 7. A security review, then part A again and part B, on the test package | - | Below. A run before the review doesn't count |
| 8. The release's own listener, when it exists: a security review, then **parts A and B again on it,** in a test package | Not part of this plan | S8. The first round, on the development listener, doesn't count for it |
| 9. The maintainer's yes, after seeing the results | The ADRs, `threat-model.md`, `spec-v0.md` §6 | F2 is switched on for the Store's signature, in a change of its own **with its own security review** |
| Later. N7, a step of its own with its own review | As step 3 | Two adapters that differ in one thing each stay closed; part B, 6 |

## The attack test

**The limits.** During a flood of 60 s an iPad that connects anew gets in within **5 s**, and one that is drawing stays connected, with
99 of 100 pen frames at most **100 ms** later than without the flood (after 250 ms the PC drops them, threat 15). A miss means no:
the wider rule stays off unless the maintainer decides otherwise, with the numbers. There are two floods: one that connects
and stays, and one that connects and resets at once; after both the port is still open. **Each needs at least 1,000 connections
a second on average, or a queue so full that Windows refuses new ones. Below that the result is "not tested".**

**Part A, on one PC, no second device.** Throwaway Linux containers on two Docker networks [without a way out][vpn] (`--internal`): the
PC and an iPad on one, an outside device on the other, and a router on both. The router and the routes need `--cap-add NET_ADMIN`
`[NEEDS VERIFICATION: that this is enough, and that Docker's own rules let the router pass packets on]`. The Network library
targets plain .NET, so its listener should run there. There is no Windows Firewall in it, which is the worst case.

| From | Sent | Must happen |
|---|---|---|
| iPad (control 1) | A page request, and a pairing | Both work |
| Outside, **with the outside device's subnet given to the listener** as the own one (control 2; there is no switch that turns the check off) | A page request | It gets the page. Otherwise the outside device never reached the PC, and no refusal below proves anything |
| Outside | A connection that says nothing; one page request; 1 MiB at once | Reset, no answer, no byte read by us, and the count of refused senders goes up |
| Outside | 200 connections at once, then both floods | No place taken; the limits above; the port stays open |
| **A stranger on the iPad's own network,** with an address of its own | Two floods of 60 s that pass the check and reach Kestrel: a request for a page that isn't there, again and again; and `/pen` opened and closed at once | The limits above, for a new iPad and for one that is drawing; the port stays open. Each flood reaches the 1,000 a second above, or all places it may have are taken the whole time. A miss here says nothing about the wider rule, but **no release goes to others until a limit on new connections per address is built** and this passes |
| Outside, the router putting its own address | A page request, then packets without a key | It passes the check, as written above, and no pen input results |
| A second adapter of the PC, with an address outside the subnet | The same requests | Refused by S1 |
| The PC itself | A page request to its own address | Reset (S4) |
| **On the whole release only: `/mirror`,** with made-up pictures | [Its own table](release-listener-plan.md#5-the-order-with-the-other-parts): a stranger, a paired iPad without an offer, a flood on both paths, an iPad removed while pictures run | As written there |

This shows our code, not Windows. The choice and the change of network (N1 to N7) can't run there, because that code is for Windows only.

**Part B, on Windows, by the maintainer,** from written steps and only on their own network and devices.

1. **First of all, step 0:** install the test package, read the rule that Windows made from the manifest, and compare it with F2. Once
   with and once without administrator rights. Whether a package from loose files gets a rule at all is
   `[NEEDS VERIFICATION]`; if not, it needs a signed one. Then update the package and read again: one rule, for the new path.
   Then uninstall it: the rule is gone.
2. The iPad on the same Wi-Fi connects and draws.
3. A second device that reaches the PC through a router from another subnet, for example by the home router's VPN, asks for the page.
   - The count of refused senders goes up: passed.
   - Nothing arrives and the count stays: nothing was tested. Find another way in.
   - **The page loads: stop.** Either the router hid the sender behind its own address, or the check failed. Umbrapen's test
     build shows which address it saw, on the screen only. The router's own address means a hidden sender, so test again in another way.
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

[kestrel]: raw-sources/kestrel-accept-path.md
[socket]: raw-sources/dotnet-socket-errors-and-reset.md
[rule]: raw-sources/ms-firewall-rule-properties.md
[host]: raw-sources/ms-strong-host-model-and-network-id.md
[windows]: raw-sources/ms-routes-networks-and-package-signature.md
[vpn]: raw-sources/docker-networks-and-vpn-routes.md
[tailscale]: raw-sources/tailscale-address-range.md
