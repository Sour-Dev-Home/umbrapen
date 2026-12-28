# How the iPad finds its PC again

The pairing holds the PC's address. When the home network gives the PC another one, the iPad can't find it there any more
([ADR 0010](adr/0010-transport-websocket-then-udp-then-usb.md), "Open").

**Decided by the maintainer on 2026-12-26. Steps 1 to 5 are built, so way 1; step 6 by hand is open.** Of way 2 the core's part is built;
the app's was compiled in the signed test build 10, and no search has run on an iPad yet ("The steps"). The app's tests for steps 5 and 8 need a Mac: the check on
Windows doesn't run them. This page replaces the row "Another address of the PC" in
[ADR 0019](adr/0019-native-app-through-testflight.md).

1. **Scan again, stay paired.** The iPad takes the new address from a code and keeps its key. In the first release, built first.
2. **The code stays on the PC** until "Done" or until its 2 minutes end, also after the iPad is back.
3. **The iPad also searches, without multicast, and only after a tap** (decided on 2026-12-27; before, it was to start by itself).
   In the first release too. Searching by itself is a later possibility, with a design and a security review of its own.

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
  user can search. The app can't tell an old PC program from a device in between that dropped the message.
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
  each such connection starts the last 10 minutes again (`Connection.IsNeeded` in `agent/src/App/Connection.cs`; 2 minutes until
  2026-12-28, [ADR 0012](adr/0012-when-and-where-the-agent-listens.md#longer-after-a-lost-connection-2026-12-28)); the app tries at
  least every 30 s or so. Meanwhile the PC says for moments that the iPad is connected, although the iPad refused.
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
| The stored key got no answer | iPad | **"Pair with this PC?"** "This iPad's present pairing got no answer there. A new one replaces it. Go on only if you just scanned this code from the Umbrapen window on your own PC." (New words, not in a released app yet.) Buttons "Pair" and "Cancel". Below, as today: "Could someone have copied this iPad's key? Then remove the PC first, so that the old key is gone at once." with "Remove the PC first, then pair" |
| The PC's address isn't stated, or another one is | iPad | "Your PC didn't confirm its address. Update Umbrapen there, or choose Add iPad and scan the code." Buttons "Try again" and "Scan the code" |
| The code has an address or port that is refused | iPad | "This code doesn't lead to a PC in a home network. Scan only the code in the Umbrapen window on your own PC." An earlier pairing stays |
| The stored address or port is refused | iPad | "Scan the code of your PC again. On your PC, open Umbrapen and choose Add iPad. This iPad stays paired." Button "Scan the code" |
| The code shows | PC | "Scan this with your iPad", as today, and "An iPad that is already paired stays paired." |
| A paired iPad connects while the code shows, also one that nobody scanned with | PC | "Your iPad is connected." "To add another iPad, scan this code. Don't let anyone else scan it." "Cancel" becomes "Done" |
| The 2 minutes end with that iPad connected | PC | The window goes to its first page. The same, without a word about the code, when a lock or a sleep of the PC ends it early |

## Way 2: the iPad searches after a tap

**In short:** after a tap on "Search for my PC" the iPad knocks at the addresses of its own network, on the PC's port, **without
saying anything.** Only where a door opens does it speak. The PC's port is open only after "Connect iPad", so only then can it be
found. **Without a tap nothing is searched.**

**One tap is one search, of 30 s at most** (decided on 2026-12-27; the plan before had four rounds, 20 s apart). Whoever wants another one taps
again. So there are no pauses between rounds, nothing goes on unseen, and fewer devices can get the `key_id`.

1. The other addresses of the iPad's network, at most 253, the nearest to the old one first, and so the old one itself if it is among
   them: 32 at a time, 1 s for each, about 8 s (worked out, not measured). Each gets exactly one bare connection that sends nothing
   and is closed at once. Left out are the iPad's own address, the router's if it is known, and the first and last address, which no device has.
2. Where one opened, at once and while the knocking goes on: one new connection with the WebSocket request. **The `key_id` goes out only
   if that is accepted.** At most 3 devices in a search, one after the other, each with the time limits above. A device that closes
   is not tried again. Those that failed come last in the next search, the oldest failure first, so that each gets its turn again.
3. The address rule decides. **If the PC states another address, that one is tried at once, one time in a search,** and only if the search
   could have knocked there. It has a place of its own beside the 3 devices.

**One stored key for each device,** the same in the whole search. With two stored, the next search takes the other one, however many
usual tries come between. Silence in a search counts against no key.

**It begins only if all of this is true:**

- The user tapped, a PC is stored, and the app is trying to reach it. Not during a pairing, a scan or another search.
- **The app found the iPad's network to be clear** (below). A VPN that it sees, or any doubt: no knock.
- The network has home addresses, and its mask is one from /24 to /30. **In a larger network there is no search,** nor with a mask that
  isn't one.
- **At most 3 searches in 10 minutes.** Counted in memory alone: closing the app begins the count anew, but each search needs a tap.

Before each knock the address goes through the same check as every other connection (`AllowedAddresses`).

**The usual tries rest meanwhile.** A search takes their place, and "the app is in front" or "the network is back" (`wake`) begins none.
When it is over without the PC, they go on with the waits that they had.

**It ends,** and with it every connection, when

- the PC is found, all addresses have had their turn, 3 devices failed, or the 30 s are over;
- **anything about the network changes,** also to another network with the same addresses, or to a VPN: the app tells the core;
- iPadOS refuses the local network, or still asks: the first such answer ends it, and it doesn't count among the 3, unless a device
  was spoken to before;
- the app leaves the screen, the scanner opens, or the PC is removed.

**Found** means that the address rule is met, or that a device says a goodbye that is sealed with the stored key's session, such as "busy".
**Every such goodbye ends the knocking, but holds the iPad there only for as long as each try ends with one:** a device in between can
have passed on a single one. It doesn't replace the stored address. After a try without a goodbye the app is back at the stored address,
and that device comes last in the next search. While it is held there, a tap on "Search for my PC" does nothing, and the core says so.

**Searching by itself is left for later.** It would need conditions for when it begins, a count that a restart doesn't clear, and a
security review.

**What it reveals:**

| To whom | What | How much |
|---|---|---|
| Each device in the network | A knock on our port, without a byte in it | One for each search: 3 in 10 minutes |
| The devices that open that port and accept a WebSocket | The `key_id`, so that this iPad uses Umbrapen, and which pairing | **At most 4 for each tap** (3, and one stated address), so 12 in 10 minutes. Beside them, as today, whoever has the stored address |
| A device that passes on a goodbye | The `key_id` again | At each try for as long as each ends with a goodbye, and once more after the last |
| Everybody who can listen in the same Wi-Fi | **That this iPad searches:** a connection to every address in a row, on Umbrapen's port. The iPad has to ask the whole network who has each address `[NEEDS VERIFICATION: how iPadOS does it]` | At each search |

**The numbers hold for one run of the app:** the count is in memory alone, so a restart, or a new `ClientSession`, begins it anew.

**Why that is accepted.** The iPad can't tell a café from the home, but the person who taps can, and the button says "Only in your own
network." **In a shared network, such as a school's, the devices are also other people's PCs with Umbrapen:** their iPads send their
`key_id` to our PC while its port is open, and ours to theirs. A PC doesn't answer an id that it doesn't know. It can't connect as
the iPad, and by the address rule it gets no stroke.

**A device in between** can do here what it can do at every address ([above](#the-address-rule)): get the `key_id`, hold things up, and
have a session without a stroke. New is that it needn't wait at the PC's old address. Accepted, as row 48 of the
[threat model](threat-model.md).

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
| The PC can't be found, before a search | iPad | **"Can't find your PC".** "On your PC, open Umbrapen and choose Connect iPad, then search for it here. Or choose Add iPad there and scan the code. This iPad stays paired." Buttons "Search for my PC", with "Only in your own network." below it, and "Scan the code" |
| A search runs | iPad | "Connecting. Looking for your PC on this network." |
| Not found | iPad | The same as before a search, but "then search again" |
| No search: no Wi-Fi and no cable | iPad | **"Can't search here".** "Connect this iPad to the same Wi-Fi as your PC and try again. Or choose Add iPad on your PC and scan the code. This iPad stays paired." Buttons "Try again" and "Scan the code" |
| No search: the network can't be recognised, such as with an adapter that the rule doesn't ignore ("With a VPN") | iPad | **"Can't search here".** "Umbrapen can't search this network yet. On your PC, choose Add iPad and scan the code. This iPad stays paired." Buttons "Scan the code" and "Try again" |
| No search: the network is too large or doesn't fit | iPad | **"Can't search here".** "This network is too large to search, or an unusual one. On your PC, choose Add iPad and scan the code. This iPad stays paired." Buttons "Scan the code" and "Try again" |
| No search: 3 in 10 minutes | iPad | **"Enough searching for now".** "You can search again in a few minutes. Or choose Add iPad on your PC and scan the code. This iPad stays paired." Buttons "Scan the code" and "Try again" |
| iPadOS refuses the local network, or still asks | iPad | As today: "Allow the local network" with the way to Settings |
| No search because of a VPN | iPad | **"Can't find your PC".** "A VPN may be on. Turn it off on this iPad and try again, or choose Add iPad on your PC and scan the code. This iPad stays paired." Buttons "Try again" and "Scan the code" |
| The network changed | PC | "The network changed, so your iPad was disconnected. Choose Connect iPad. If it doesn't come back, choose Add iPad and scan the code. It stays paired." The same after "stopped waiting for your iPad" |

**Until way 2 is built,** the texts leave out the search and name "Add iPad" and the scan alone. No text ever shows an address.

## With a VPN

**In short:** with most VPNs the pen, the stored address and the scan go on working, because both devices are still on the home
Wi-Fi. **With a VPN that the app sees on the iPad there is no search** (one that shows no address may not be seen, below).
Nothing in this table has been tried.

"All traffic" is a VPN that takes everything, such as one for privacy. "Private" only joins networks, such as a company's or
Tailscale; its addresses can be of the home type or [100.64 to 100.127][tailscale].

| VPN | Stored address and scan | Search, for each kind that can be tried | What the user sees, and what helps |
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
3. **So with a VPN that the app sees there is no search.** The app looks right before each one, and every change of the network or of an adapter ends it. The price:
   whoever always has a VPN on uses the scan.

**The app doesn't look for a VPN, it looks for a network that it knows.** Apple's pages that we read name no way to see a VPN, so the
question is turned round. The app tells the core one of three things, and **only "clear" searches:**

| Answer | When |
|---|---|
| Clear | **Exactly one Wi-Fi or cable adapter has a usable IPv4 address and mask,** every other active interface is loopback or mobile or is ignored by the rule below, and the system's path doesn't use the type `.other` |
| VPN | An active interface has an IPv4 address and a tunnel's name, such as `utun3`, whatever kind iPadOS gives it `[NEEDS VERIFICATION: that a VPN's has such a name]` |
| Unknown | Everything else: an interface that the rule doesn't ignore, a path that uses the type `.other`, two adapters, an address or a mask that is missing, there twice or can't be read |

- **The names come from a real iPad.** Without a VPN, eight adapters are up that have no IPv4 and that the system's path
  doesn't list: `utun0` to `utun3`, `awdl0`, `llw0`, `anpi0` and `en2` (build 10). So an adapter that is up and isn't the
  one home adapter, loopback or mobile is ignored **only if all four hold:**
  (a) its whole name is `awdl0`, `llw0`, or `utun`, `anpi` or `en` followed by 1 to 3 digits;
  (b) it has no IPv4 address;
  (c) every IPv6 address that it has is link-local (fe80::/10), and all of them could be read;
  (d) the system's current path doesn't list it.
  A tunnel's name is judged by this rule whatever kind iPadOS gives it. `[NEEDS VERIFICATION: which IPv6 addresses these eight have.]`
- **If the system's current path uses the type `.other`, the answer is unknown, whatever adapters are up.**
- **During a search every adapter is compared in full, except the IPv6 addresses of the home adapter that the search is
  tied to.** Its name, kind, state, IPv4 address and mask, and the system's path, still count.
- **What is left, accepted by the maintainer on 2026-12-28:** "A VPN that shows no address on the iPad, such as some set up
  by a workplace, or one just starting, may not stop the search." This includes a VPN for single apps, which may show
  nothing at all `[NEEDS VERIFICATION]`. At worst that network's owner sees up to 253 empty connection attempts on port
  47810 for each search, so at three searches in 10 minutes up to 759, and that the iPad uses Umbrapen, and at most 4
  devices for each tap get the `key_id`; never a stroke, a key or a picture.

**The usual tries stay untied for now,** at the stored and at the scanned address. Tied to Wi-Fi or cable, the `key_id` wouldn't go to a
stranger in a company's network that uses the same addresses. But first a real iPad has to show that the pen still works while the
iPad is itself the hotspot that the PC uses, and nobody has tried that. Only the search's own connections are tied.

## The steps

Tests first; each new test is seen to fail once. Way 1 is steps 1 to 6, way 2 is 7 to 10. **Built: 1 to 5,** the last in the app and in the
PC's window. **Open: the part of step 6 by hand.** Of way 2, step 7 is built. **Step 8 is written and was compiled in the signed test
build 10.** A tap on a real iPad was refused ("Can't search here"), because of eight adapters that the app didn't know. **No search has
run on an iPad yet,** so knocks, times and VPN kinds are still untried there. The new rule ("With a VPN") isn't in a build yet.

| Step | What | The test it needs |
|---|---|---|
| 1. The message | `spec-v0.md` §3 and §5: 0x17, for example, with 4 bytes of IPv4 and **no port.** The codec takes any 4 bytes, so that tests on loopback work in all three languages; step 3 checks the address | Vectors in all three languages: a home address and 127.0.0.1 are read, one cut short is refused |
| 2. The PC | States its address before each `HelloAck`, to the native app only | The order. The address is the listener's, **also with a second adapter or a VPN.** While a code is valid, a paired iPad connects and draws: no question, code not spent, same list; a second iPad then pairs with that code |
| 3. The core: the address rule | At every address, in the core's session. The home ranges and the port are checked there and where a code and the storage are read. Tests get other addresses and ports by a parameter that only this package can reach, so neither the app nor a user can. The time limits | **A device in between that passes on another address, and one that drops the message:** no input, no "Connected", no stored address replaced, the waits go on growing. The stated address is tried next, once. The same at a stored address and in the first pen session after a pairing, whose key and address stay stored. Every address outside the home ranges, 100.64 among them, and every other port is refused **before** a connection, from a code, from the PC and from the storage; there the key stays and the status isn't "not paired". Each of the three time limits ends a try |
| 4. The core: the scan | As in way 1 | Key and `key_id` stay. The secret and the name are never sent. A wrong PC, silence, `Refused` and no connection leave the storage as it was. Silence asks, no connection doesn't. A yes pairs with the same code; an expired one says so. Two stored keys with one address move together, and the dead one is still dropped later; with two addresses only one moves. Tries here never count as silent. Storing fails: the pen works, the old address stays |
| 5. The app, the PC's window, the words | The question comes after the try. "Done". The end of the 2 minutes with the iPad connected. No redirects, no proxy | **A server that answers with a redirect: the app doesn't follow it. With a proxy set on the iPad, the connection still goes straight to the PC,** or fails. Cancel keeps the pairing. The lines on the iPad stay. The pictures use the new address. No text has an address |
| 6. Security review, then by hand | The false code, silent device included, gets a row in `threat-model.md`; ADR 0019 is changed. The maintainer changes the PC from cable to Wi-Fi and scans | Nothing critical or important. The iPad draws without "Allow", one entry in the list. After removing the iPad on the PC, the scan asks. **Again with a VPN on the PC, on the iPad and on both,** if the maintainer has one: the table above is corrected |
| 7. The core: whom to try, when, and when to stop | `ClientSession.search`, with a made-up network and clock. No released app calls it | Each condition alone stops it: a VPN, a doubt, a larger or broken network, the fourth tap. Each reason to stop, stops, with every knock closed. **254 open doors, and it still ends in time.** At most 3 devices and one stated address get a connection, one each. The usual tries rest. A single goodbye doesn't hold the iPad |
| 8. The app: the knock and the words | Reads its adapter's address, mask and router `[NEEDS VERIFICATION: that iPadOS gives them]`, says clear, VPN or unknown, connects tied to the adapter, and closes. Tells the core of every change of the network. A knock that iPadOS would try again by itself is closed. The stored and the scanned address stay untied for now ("With a VPN"). **Before any test build that can search:** the words above, the permission text of iPadOS and `PRIVACY.md`, which both must name the search | **A device that listens gets not one byte from a knock,** and no `key_id` before it accepts the WebSocket. One that accepts nothing, or never answers, costs no more than the time limits. **The tests for redirects and proxies of step 5, for the knock and for the connection after it.** On a real iPad: which interfaces it has without a VPN, a VPN of each kind that can be tried gets no search (the accepted exception: "With a VPN"), a refused local network and one that iPadOS still asks about, 32 at a time work, how long a search takes, and **the pen works while the iPad is itself the PC's hotspot** |
| 9. The PC under knocks | Together with a possible limit on new connections per address ([`release-listener-plan.md`](release-listener-plan.md)). It must leave room for what one iPad needs: a knock and a connection for each search, and its usual tries | 254 knocks from one address, one after another and at once. **At once, all above 12 are refused: that is the limit per address at work, not a fault,** and a real search knocks at each PC only once. What counts is what follows: the places are free again, no wait has ended, no budget is used up, and the same iPad connects. Again on the release's listener, with the [check at the accept](own-network-check.md) |
| 10. A security review of its own, then by hand | Row 48 of `threat-model.md` is checked against what was built. The maintainer tries it at home, looks whether the router complains, and turns a VPN on the iPad on: **no search, and the VPN text** | Nothing critical or important, **or way 2 waits for a later release.** The iPad comes back after "Connect iPad" without a scan |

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

**Step 8 must keep to this** (from the security review of step 7):

1. `search()` is called only from the button's action. **`onEnd` can run before it returns true,** so the app notes that it searches
   before the call, and takes that back when it returns false.
2. `.clear` is built in one place, from a list made on a real iPad, and read fresh before each search. All else is `.unknown`. **For
   that list the app shows the adapters of the iPad under Measurements:** name, kind, up or down, whether it has IPv4, and
   "IPv6 no", "link-local" or "yes" ("unreadable" if one can't be read), no address.
3. The path monitor runs before the network is read, and its path is compared again after the start. Any change stops the search, also one
   with the same addresses.
4. The network and the knocker come from the same reading. The WebSocket after an open door and the one to a stated address are tied
   to that adapter too.
5. The session is never called from inside `knock` or `cancel`, except by `onAnswer`. All of it runs on one actor. The core bears a
   stop from there all the same.
6. `.localNetworkRefused` is only for iPadOS's own positive sign.
7. A knock sends no byte and never tries again. One that waits is closed. `cancel()` and `deinit` close it.
8. No redirects and no proxy, for the knock and for the connection.
9. One `ClientSession` for the app's life, or the count of searches begins anew.
10. The words, the permission text and `PRIVACY.md` come before any build that can search.
11. The VPN for single apps is accepted in writing (2026-12-28, "With a VPN").

**Before testers get a build that can search:**

1. **The list of adapters from a real iPad,** from "Copy measurements": at home without a VPN after a restart, after AirDrop
   and with Private Relay; with a privacy VPN, also with its strict setting; with Tailscale; and without Wi-Fi. With a VPN on,
   a `utun` or `ipsec` line reads "up, IPv4 yes", and the first line "a VPN may be on". **Then the same with the new build,
   tapping "Search for my PC" each time:** a VPN that comes on during a search ends it, and five searches without a VPN all
   run to their end. **A VPN that gets a search: no build for testers.**
2. **A security review of every name or condition that is added to the rule or loosened.**
3. Each kind of VPN that can be tried gets no search, also one that shows no address. The acceptance is only for kinds that
   can't be tried without a managed iPad, and for one just starting. A VPN with IPv6 alone, if one can be had, gets "Can't
   search here".
4. A VPN for single apps: accepted in writing by the maintainer on 2026-12-28, so it needs no try.
5. The local network is tried refused, and while iPadOS still asks.
6. Steps 9 and 10.

A line in the iPad's log, "Connected at a new address", without the address, tells how often this happens. It doesn't tell a scan from
a search yet.

## What isn't known

- How the app can tell for sure that a VPN is on. It can't for one that shows no address, which was accepted on 2026-12-28.
- How often `awdl0` going up or down ends a search that had no reason to end.
- How VPN programs treat the home network in practice, on the PC and on the iPad.
- How routers, security programs and Apple's reviewers see the search, and how long it takes on a real iPad.
- Whether 1 s is enough for a PC on weak Wi-Fi.
- How often addresses change for our users.

[apple]: raw-sources/apple-bonjour-local-names-and-multicast.md
[dhcp]: raw-sources/ietf-dhcp-and-multicast-dns.md
[mac]: raw-sources/ms-random-hardware-addresses.md
[proxies]: raw-sources/apple-network-proxies-and-websocket-options.md
[tailscale]: raw-sources/tailscale-address-range.md
[vpn]: raw-sources/apple-vpn-routes-and-interfaces.md
