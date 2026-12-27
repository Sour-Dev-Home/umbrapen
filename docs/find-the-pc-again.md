# How the iPad finds its PC again

The pairing holds the PC's address. When the home network gives the PC another one, the iPad can't find it there any more
([ADR 0010](adr/0010-transport-websocket-then-udp-then-usb.md), "Open").

**Decided by the maintainer on 2026-12-26. Steps 1 to 5 are built, so way 1; step 6 by hand is open,** and way 2 isn't built. The app's
tests for step 5 need a Mac: the check on Windows doesn't run them. It replaces the row "Another address of the PC" in
[ADR 0019](adr/0019-native-app-through-testflight.md).

1. **Scan again, stay paired.** The iPad takes the new address from a code and keeps its key. In the first release, built first.
2. **The code stays on the PC** until "Done" or until its 2 minutes end, also after the iPad is back.
3. **The iPad also searches by itself,** right after that, without multicast. In the first release too, if its own security
   review finds nothing serious.

The details below are proposed, and need the security reviews in the steps.

**One rule protects both ways: the iPad draws only when the PC has said, inside the encrypted connection, "this is my
address", and it is the address that the iPad is using.**

## Why no search by name

Asking the Wi-Fi for the PC's name, and Bonjour, both travel by [multicast][dhcp]. **Tried by hand on 2026-12-26, with one PC on
one home Wi-Fi where the pen works: no.** Safari on the iPad couldn't find the PC's name. One PC says nothing about Windows in
general, but a way that failed at the first try is no base. Also dropped: a sealed question to all devices, which needs
[Apple's permission][apple] and a second port, and a fixed address in the router, which is too hard for most people.

## How often does it happen?

**Seldom for a PC that stays put.** We have no figures of our own.

| What happens | Does the address change? |
|---|---|
| The PC restarts, or was off for days | Usually not. By default Windows ["never release[s] the IP address"][dhcp] (an old post; Windows 11 `[NEEDS VERIFICATION]`), and a router ["attempts to return the same network address"][dhcp] |
| The router restarts | It shouldn't, [by the standard][dhcp]. What home routers do is `[NEEDS VERIFICATION]` |
| **A new router, or one that was reset** | **Likely** |
| **The PC changes between cable and Wi-Fi,** or gets another adapter or dock | **Yes, as a rule:** [each adapter gets an address of its own][dhcp] |
| **A random Wi-Fi address that "changes daily"** | **Probably every day:** to the router it is [a new device each day][mac]. It was ["not enabled by default"][mac] in Windows 10; Windows 11 `[NEEDS VERIFICATION]` |

## The address rule

**What it is against.** The key already stops anyone from answering in the PC's place. But a device in between can pass
everything on to the real PC. It can't read or change anything, yet it sees when and how much is drawn, and the size and rhythm
of the PC's pictures, and it can hold things up. Without the rule nobody would notice, and it would last until a genuine code is
scanned or the device goes away.

**The rule:**

- The PC sends a new message with its address right before every `HelloAck`. **It states the one address that it listens on**
  ([ADR 0012](adr/0012-when-and-where-the-agent-listens.md)), also with two adapters or a VPN.
- **A `HelloAck` without that message before it, or with another address than the one in use: the app closes the connection.**
  Until the rule is met it sends no pen, tap, button or view, takes no pictures, doesn't say "Connected" and **doesn't replace a
  stored address.** A WebSocket keeps the order, so there is nothing to wait for. (UDP would need a rule of its own.)
- **For everything else a missing or different statement counts as "no answer":** the waits between tries go on growing, and the
  search may start. The app can't tell an old PC program from a device in between that dropped the message.
- If the PC stated another address, the app tries that one next, once. It comes from the PC itself.
- **At every address:** a stored one, a scanned one, a found one, and after a new pairing. So a device that got the PC's old
  address is caught too.
- **A new pairing is still stored with its scanned address,** before the iPad confirms the key, as
  [`spec-v0.md`](protocol/spec-v0.md) §5 says. The rule holds from its first pen session on. That the PC answered a key
  (`wasAnswered`) may also be stored before the rule is met.
- **Only home addresses, and only the PC's own port.** 10.x, 172.16 to 172.31 and 192.168.x, with port 47810, which is constant
  (`agent/src/App/ConnectionParts.cs:20`). Anything else is refused **before the app connects,** in a code, in the PC's message
  and in the storage. Before step 3 the code reader took any address that starts with 1 to 223, and any port,
  so one false code could have sent the `key_id`, and with it the
  home's public address, to a server on the internet. **A stored address that is refused keeps its key:** the app asks for a scan
  and doesn't look unpaired.

**Every connection of the app, in both ways:** at most 2 s until the WebSocket is accepted, then 5 s for the handshake, then 5 s
from the first `Hello` to a `HelloAck` that meets the rule (proposed). **It follows no redirect and uses no proxy:** either would
take the `key_id` to another place than the address that was checked.

**An older PC program** never states its address, so a new app doesn't draw with it. That is the simplest, and nobody outside has
an older one. The price: the PC is updated before the iPad. An older app ignores the message
([`spec-v0.md`](protocol/spec-v0.md) §3, rule 3) and works as today, without this protection.

**What is left for a device in between:**

- It gets the `key_id`, learns that an iPad was there, and has a connection without a stroke. It can delay the iPad.
- **While the app is open it can hold the PC's port open past the 10 minutes, without end.** For the PC an iPad was connected, and
  each such connection starts the last 2 minutes again (`agent/src/App/Connection.cs:181-191`); the app tries at least every 30 s
  or so. Meanwhile the PC says for moments that the iPad is connected, although the iPad refused.
- **Proposed: accept that for way 1,** because only a key opens a session, and closing the app ends it. **For later:** the app
  confirms the address in a sealed message, and the PC counts an iPad as connected only from then on. A device in between can drop
  that message but not make one. If the app only said why it closed, dropping that would hide it.
- Somebody who takes over the PC's real address can still sit in between, as today. **So can somebody in another network who
  gives a device there the PC's address and has a helper at home** that passes everything on to the PC.

## Way 1: scan again, stay paired

**The rule.** The iPad has a pairing and scans a code. It takes the address and port and tries its stored key there. The code's
secret isn't used or sent, no device name goes out, and the PC's list isn't written. So no "Allow", no second entry, and all
settings stay. Once the address rule is met, the iPad stores the address and wipes the secret.

**What is there already.** The PC answers a saved key while a code is valid
(`agent/src/Session/Sessions/SessionServer.cs:457-466`), **in development builds only: a release has no listener yet**
([ADR 0020](adr/0020-what-a-release-listens-for.md)). `PairedWhileCodeShowsTests.cs` covers it. On the iPad,
`scan()` of the core does it, and the app gives every code to that.

| Case | What happens |
|---|---|
| The code is from another PC, or the PC has removed the iPad | A connection opens, but the stored key gets no answer for 5 s (10 s with two stored keys). Then the iPad asks whether to pair, with the same code |
| No connection opens | "Can't find your PC". No question about pairing |
| The stored key is answered, but the address rule isn't met | "Your PC didn't confirm its address". No question about pairing, and the stored address stays |
| The iPad has forgotten the PC | A normal pairing at once, as today |
| Another iPad has the pen | "Another device has the pen", as today; the iPad goes on trying at the new address, also after the code's 2 minutes, while the PC says so at each try. After a try without that, it goes back to the stored address once the 2 minutes are over: a device in between may have passed on a single "busy" |
| The stored key gets no answer, and something there said "update required" | The question as in the first row, and the iPad may add that Umbrapen may need an update. Anybody can send that hint, so it decides nothing |
| The user wants a new key, after a suspected theft | Remove the PC in the app first, then scan, as [the spec says](protocol/spec-v0.md) |

**A stranger's code is the danger that is left.** Their device stays silent on purpose, so the iPad asks whether to pair. **If the
user says yes, the iPad is paired with that device:** it gets the strokes in clear, and the real pairing is deleted. Today's app
has the same danger. Only the words of the scanner and of the question stand against it, so both must be honest.

**The price of the code that stays.** It isn't used up when a paired iPad comes back. Whoever saw it can make the PC ask
"Allow iPad?" shortly after the user's own iPad came back, when a yes comes easily. The question keeps its "Only choose Allow if
your own iPad says it is waiting for approval."

**Two stored keys** (a new pairing whose end isn't known, [`spec-v0.md`](protocol/spec-v0.md) §5). A dead new key is dropped only
if both have the same address (`settledKeyId` in `DeviceKeys.swift`). If only one moved, the dead one would be tried first for
ever. **So both move together if they had the same address before;** otherwise each keeps its own. A try during a scan or a search
never counts as a silent try.

### Words

| When | Where | Words |
|---|---|---|
| The scanner | iPad | "Scan only the code in the Umbrapen window on your own PC." |
| The stored key is tried | iPad | As today: "Connecting. Looking for your PC.", then "Connected. You can draw." |
| The stored key got no answer | iPad | **"Your PC didn't answer. Pair again?"** "The PC that this iPad is paired with gave no answer. A new pairing replaces it. Go on only if you just scanned this code from the Umbrapen window on your own PC." Buttons "Pair" and "Cancel". Below, as today: "Could someone have copied this iPad's key? Then remove the PC first, so that the old key is gone at once." with "Remove the PC first, then pair" |
| The PC's address isn't stated, or another one is | iPad | "Your PC didn't confirm its address. Update Umbrapen there, or choose Add iPad and scan the code." Buttons "Try again" and "Scan the code" |
| The code has an address or port that is refused | iPad | "This code doesn't lead to a PC in a home network. Scan only the code in the Umbrapen window on your own PC." An earlier pairing stays |
| The stored address or port is refused | iPad | "Scan the code of your PC again. On your PC, open Umbrapen and choose Add iPad. This iPad stays paired." Button "Scan the code" |
| The code shows | PC | "Scan this with your iPad", as today, and "An iPad that is already paired stays paired." |
| A paired iPad connects while the code shows, also one that nobody scanned with | PC | "Your iPad is connected." "To add another iPad, scan this code. Don't let anyone else scan it." "Cancel" becomes "Done" |
| The 2 minutes end with that iPad connected | PC | The window goes to its first page. The same, without a word about the code, when a lock or a sleep of the PC ends it early |

## Way 2: the iPad searches by itself

**In short:** when the stored address is silent, the iPad knocks at the addresses of its own network, on the PC's port, **without
saying anything.** Only where a door opens does it speak. The PC's port is open only after "Connect iPad", so only then can it be
found.

**One round:**

1. The stored address.
2. The other addresses of the iPad's network, at most 254, the nearest to the old one first: 32 at a time, 1 s for each, about
   8 s (worked out, not measured). Each is a bare connection that sends nothing and is closed at once.
3. Where one opened: a new connection with the WebSocket request. **The `key_id` goes out only if that is accepted.** At most 3
   devices a round, one after the other, each with the time limits above; one that failed goes to the back of the queue.
4. The address rule decides.

**It runs without a tap only if all of this is true:**

- The app is on the screen, a PC is stored, and two tries at the stored address got no answer, or none that met the address rule.
- The iPad is on Wi-Fi or cable. Never on mobile data.
- **The iPad shows no VPN** (below).
- The network has home addresses and is a /24 or smaller. In a larger one there is no search, only the scan.
- **The PC's stored address belongs to this network.** So a café with another range sees nothing.
- **At most 3 rounds after each arrival** (at once, after 30 s, after 2 minutes) **and 12 a day.** An arrival is when the app comes
  to the screen, or when the iPad gets onto Wi-Fi or cable while it is there.

**After a tap on "Search for my PC"** 4 rounds run, 20 s apart. That is the way in another home network, such as after a new
router, where only the fifth condition fails; there the button has "Only in your own network." below it. All conditions but the
fifth and the last hold after a tap too. Rounds after a tap don't count in the 12 a day; a tap during a search starts nothing new.

**The search stops** when the PC is found, the app leaves the screen, the network changes, the scanner opens or the PC is removed.
**Found** means that the address rule is met, or that a device with the stored key's session says, sealed, that another iPad has
the pen ("busy"). A "busy" doesn't replace the stored address; the app goes on trying where it came from. The app has one PC
stored; with several, one would follow the other.

**Why that is safe enough.** The iPad can't tell a café with the home's range from the home. There, each device gets up to 3
silent knocks on one port at each arrival. Today the app already sends its `key_id` to whoever has the PC's old address there. New
is that another device can get it too, if it listens on our port and speaks WebSocket. **In a shared network, such as a school's,
those are also other people's PCs with Umbrapen:** their iPads send their `key_id` to our PC while its port is open, and ours to
theirs. A PC doesn't answer an id that it doesn't know. It learns that this iPad uses Umbrapen. It can't connect as
the iPad, and by the address rule it gets no stroke.

**What our PC sees of a knock** (`agent/src/Network`):

- It takes one of the 32 places, and one of the 12 of the iPad's address, until the iPad closes it or our time limits do (5 and
  10 s in `ListenerLimits.cs`; which one counts before the first byte is `[NEEDS VERIFICATION]`).
- It takes no WebSocket place and nothing from the budgets for unproven packets and key exchanges, which count packets inside a
  WebSocket. So it doesn't count against the iPad's own tries.
- It opens no session, so the 10 minutes of waiting go on.

**What can go wrong:**

- A device that opens our port at many addresses can delay the search or make it fail. **The way out is the scan.**
- It looks like a search for open doors. Whether routers or security programs warn or slow it down is `[NEEDS VERIFICATION]`.
- Apple: it needs only the [local network access][apple] that the app has, and the [guidelines don't mention it][apple]. The notes
  for the review say what the app does and when. How a reviewer sees it is `[NEEDS VERIFICATION]`.
- A Wi-Fi that keeps its devices apart stops the search, but also the pen.

### Words

| When | Where | Words |
|---|---|---|
| A round runs | iPad | "Connecting. Looking for your PC on this network." |
| Not found | iPad | **"Can't find your PC".** "On your PC, open Umbrapen and choose Connect iPad, then search again. Or choose Add iPad there and scan the code. This iPad stays paired." Buttons "Search for my PC" and "Scan the code" |
| No search possible: no Wi-Fi or cable, or a large network | iPad | The same without "then search again", and "Try again" in place of the search button |
| No search because of a VPN | iPad | **"Can't find your PC".** "A VPN may be on. Turn it off on this iPad and try again, or choose Add iPad on your PC and scan the code. This iPad stays paired." Buttons "Try again" and "Scan the code" |
| The network changed | PC | "The network changed, so your iPad was disconnected. Choose Connect iPad. If it doesn't come back, choose Add iPad and scan the code. It stays paired." The same after "stopped waiting for your iPad" |

**Until way 2 is built,** the texts leave out the search and name "Add iPad" and the scan alone. No text ever shows an address.

## With a VPN

**In short:** with most VPNs the pen, the stored address and the scan go on working, because both devices are still on the home
Wi-Fi. **With a VPN on the iPad there is no search.** Nothing in this table has been tried.

"All traffic" is a VPN that takes everything, such as one for privacy. "Private" only joins networks, such as a company's or
Tailscale; its addresses can be of the home type or [100.64 to 100.127][tailscale].

| VPN | Stored address and scan | Search | What the user sees, and what helps |
|---|---|---|---|
| **PC,** all traffic | Work: [its routes alone don't close the port](own-network-check.md) (N3). A VPN program that blocks the home network itself stops them | Works, or stops for the same reason | Nothing, or "Can't find your PC". Helps: allow the local network in the VPN program, or turn it off |
| **PC,** private, other addresses than at home | Work. A VPN adapter that says it is Ethernet, has a router and is marked private counts as a second network, so the port stays closed (N1) | The same | Nothing, or on the PC the text for several networks, which names a VPN |
| **PC,** private, the same addresses as at home or a route into them | The port stays closed (N3) | Finds nothing | On the PC: "Another connection on this PC, such as a VPN, a virtual machine or Wi-Fi beside a cable, gets in the way of your home network. Switch it off and try again." |
| **iPad,** all traffic | Work as a rule: [the routes to the local network come first][vpn]. A strict VPN can take them too | **No** | Nothing while the address is right; otherwise the VPN text above |
| **iPad,** private | Work. The [local network comes first][vpn] here too, also when the VPN has the same addresses, unless it is strict | **No** | The same |
| **Both** | What holds for the PC and for the iPad, together. The pen never goes through the VPN: the PC listens only on its home address and turns away senders from outside | **No** | On the PC, if the iPad comes through the VPN: "… connect it to the same Wi-Fi as this PC and turn off the iPad's VPN." |

**Which address the PC states with a VPN:** always that of its home adapter, the one it listens on (N1). Never the VPN's: a
100.64 address is refused (N4), and an unclear case keeps the port closed (N3).

**How the app keeps its knocks out of a VPN.** In a company's network they would look like an attack. Three layers:

1. **The range comes from the Wi-Fi or cable adapter,** never from another one.
2. **Each connection is tied to that adapter.** iPadOS has a setting for it ([`requiredInterface`][vpn]), and Apple writes that such
   a choice ["supersedes the system routing table"][vpn]. **That isn't enough:** a VPN with `enforceRoutes` or per-app rules
   [overrides it][vpn], and one that takes all networks can include the local one (on iPadOS [it is left out by default][vpn]).
3. **So with a VPN there is no search, neither by itself nor after a tap.** The app looks before each round and stops when one
   appears. The price: whoever always has a VPN on uses the scan.

**How the app sees a VPN is open:** Apple's pages that we read name no way. Candidates are an interface of the type
["other"][vpn], or a tunnel adapter with an IPv4 address `[NEEDS VERIFICATION: on a real iPad with both kinds of VPN]`. **If the app
can't tell for sure, it doesn't search.** If no reliable sign is found at all, way 2 isn't released, and way 1 stays.

**Proposed for step 8, not for way 1:** tie the connections to the stored and the scanned address to Wi-Fi or cable too. Then the
`key_id` doesn't go to a stranger in a company's network that uses the same addresses. First a real iPad has to show that the pen
still works while the iPad is itself the hotspot that the PC uses.

## The steps

Tests first; each new test is seen to fail once. Way 1 is steps 1 to 6, way 2 is 7 to 10. **Built: 1 to 5,** the last in the app and in the
PC's window. **Open: the part of step 6 by hand.**

| Step | What | The test it needs |
|---|---|---|
| 1. The message | `spec-v0.md` §3 and §5: 0x17, for example, with 4 bytes of IPv4 and **no port.** The codec takes any 4 bytes, so that tests on loopback work in all three languages; step 3 checks the address | Vectors in all three languages: a home address and 127.0.0.1 are read, one cut short is refused |
| 2. The PC | States its address before each `HelloAck`, to the native app only | The order. The address is the listener's, **also with a second adapter or a VPN.** While a code is valid, a paired iPad connects and draws: no question, code not spent, same list; a second iPad then pairs with that code |
| 3. The core: the address rule | At every address, in the core's session. The home ranges and the port are checked there and where a code and the storage are read. Tests get other addresses and ports by a parameter that only this package can reach, so neither the app nor a user can. The time limits | **A device in between that passes on another address, and one that drops the message:** no input, no "Connected", no stored address replaced, the waits go on growing. The stated address is tried next, once. The same at a stored address and in the first pen session after a pairing, whose key and address stay stored. Every address outside the home ranges, 100.64 among them, and every other port is refused **before** a connection, from a code, from the PC and from the storage; there the key stays and the status isn't "not paired". Each of the three time limits ends a try |
| 4. The core: the scan | As in way 1 | Key and `key_id` stay. The secret and the name are never sent. A wrong PC, silence, `Refused` and no connection leave the storage as it was. Silence asks, no connection doesn't. A yes pairs with the same code; an expired one says so. Two stored keys with one address move together, and the dead one is still dropped later; with two addresses only one moves. Tries here never count as silent. Storing fails: the pen works, the old address stays |
| 5. The app, the PC's window, the words | The question comes after the try. "Done". The end of the 2 minutes with the iPad connected. No redirects, no proxy | **A server that answers with a redirect: the app doesn't follow it. With a proxy set on the iPad, the connection still goes straight to the PC,** or fails. Cancel keeps the pairing. The lines on the iPad stay. The pictures use the new address. No text has an address |
| 6. Security review, then by hand | The false code, silent device included, gets a row in `threat-model.md`; ADR 0019 is changed. The maintainer changes the PC from cable to Wi-Fi and scans | Nothing critical or important. The iPad draws without "Allow", one entry in the list. After removing the iPad on the PC, the scan asks. **Again with a VPN on the PC, on the iPad and on both,** if the maintainer has one: the table above is corrected |
| 7. The core: whom to try, and when | Rounds, order and limits, with a made-up network and clock | Each condition alone stops the automatic rounds. **Mobile data, a VPN, a doubt about a VPN and a larger range get no knock, also after a tap; a VPN that starts during a round ends it.** The range is never the VPN's. 12 a day also after a restart of the app. At most 3 devices a round get a handshake. Each reason to stop, stops |
| 8. The app: the knock | Reads its adapter's address and range `[NEEDS VERIFICATION: that iPadOS gives both]`, looks for a VPN, connects tied to the adapter, and closes. The stored and the scanned address are tied to it too | **A device that listens gets not one byte from a knock,** and no `key_id` before it accepts the WebSocket. One that accepts nothing, or never answers, costs no more than the time limits; redirects and proxies as in step 5. On a real iPad: a VPN of each kind is recognised, 32 at a time work, how long a round takes, and **the pen works while the iPad is itself the PC's hotspot** |
| 9. The PC under knocks | Together with a possible limit on new connections per address ([`release-listener-plan.md`](release-listener-plan.md)). It must leave room for what one iPad needs: a knock and a connection a round, and its usual tries | 254 knocks from one address, one after another and at once. **At once, all above 12 are refused: that is the limit per address at work, not a fault,** and a real search knocks at each PC only once a round. What counts is what follows: the places are free again, no wait has ended, no budget is used up, and the same iPad connects. Again on the release's listener, with the [check at the accept](own-network-check.md) |
| 10. A security review of its own, then by hand | `PRIVACY.md` says that the app "connects only to the PC whose code you scanned": that becomes untrue and must name the search. A row in `threat-model.md`. The maintainer tries it at home, looks whether the router complains, and turns a VPN on the iPad on: **no search, and the VPN text** | Nothing critical or important, **or way 2 waits for a later release.** The iPad comes back after "Connect iPad" without a scan |

**Step 5 must keep to this** (from the security review of steps 3 and 4):

- A scanned code goes only to `scan()`, never to `pair(with:)`, which would replace the pairing without the question.
- `isFromHome` is asked first, so a refused code doesn't end a running session.
- `pairWithScannedCode()` runs only from a tap on "Pair".
- `suspend()` drops the question and the code. So the app closes the dialog when it leaves the front, and asks for a new scan.
- No address is shown, and the code's text is never kept.
- No redirects and no proxy. Apple's page on the WebSocket options [says nothing about redirects][proxies], so only the app's tests show that
  none is followed. The app sets `preferNoProxies`, with which connections ["should ignore proxies"][proxies]; that they do has to be
  tried on an iPad with a proxy set.
- The question never says that this is surely the person's own PC.
- `tick()` goes on while the question is open: only it drops the secret when the 2 minutes are over.

A line in the iPad's log, "Connected at a new address", without the address, tells how often this happens, and whether by scan or
by search.

## What isn't known

- How the app can tell for sure that a VPN is on. It decides whether way 2 can be released.
- How VPN programs treat the home network in practice, on the PC and on the iPad.
- How routers, security programs and Apple's reviewers see the search, and how long a round takes on a real iPad.
- Whether 1 s is enough for a PC on weak Wi-Fi.
- How often addresses change for our users.

[apple]: raw-sources/apple-bonjour-local-names-and-multicast.md
[dhcp]: raw-sources/ietf-dhcp-and-multicast-dns.md
[mac]: raw-sources/ms-random-hardware-addresses.md
[proxies]: raw-sources/apple-network-proxies-and-websocket-options.md
[tailscale]: raw-sources/tailscale-address-range.md
[vpn]: raw-sources/apple-vpn-routes-and-interfaces.md
