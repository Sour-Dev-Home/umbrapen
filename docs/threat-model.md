# Threat model

Updated 2026-12-22. **The app can now be reached:** "Add iPad" opens TCP port 47810 on the one private network until
nothing needs it, and resuming after a pause opens it again for the iPad that was connected (ADR 0012, row 10), in development builds only, because it serves the Safari page. Every control below is **planned, not built**, until its row names a
passing test. Pen output exists since milestone 1, step 3, and a paired device can reach it through that port. The Noise handshake is built (`NoiseHandshakeTests`: a published vector,
altered bytes, wrong secrets), and so are the encrypted envelope, the limits of a session (`SessionLinkTests`, `ClientClockTests`, `HalfOpenHandshakesTests`), the session server and pairing. The pen follows a session's frames (`StrokeFollowerTests`, `PenInputTests`). The timer (`TimingTests`), the key storage (`DeviceStoreTests`) and the window (`WindowModelTests`) are built, and `agent/src/App` connects them. The listener for the Safari page is built (`agent/tests/Network.Tests`), and the app opens and closes it (`ConnectionTests`). The Safari page's side is built too (`web/tests/noise.test.ts`, `client.test.ts`), and so are the choice of a private network (`HomeNetworkTests`) and the firewall scripts (`scripts/firewall-*.ps1`; only `firewall-allow.ps1` has run with administrator rights, on one PC, and its rule was stored as intended), whose rule the app looks for (`FirewallTests`). Any change to the listener, pairing, encryption, injection, installer, firewall rules or signing updates
this file in the same pull request, or says why nothing changes.

Decisions: [ADR 0011](adr/0011-security-model-noise-pairing-and-limits.md),
[ADR 0007](adr/0007-crypto-agility-fixed-suites-psk-hedge.md). Message formats:
[`spec-v0.md`](protocol/spec-v0.md) §5.

## What we protect

1. **Control of the PC.** A pen can click, drag and open things, so injected input is remote control.
2. **What the user draws,** including handwriting and signatures.
3. **The device keys** that allow both.

## Who we defend against

| Attacker | In scope |
|---|---|
| Someone on the same network, listening or sending packets | Yes |
| Someone actively altering traffic on that network | Yes for the native app. **No for the Safari page** (ADR 0011) |
| Someone who photographs the QR code | Yes, after it is used or expires. **Before that, only in part:** they can scan first, and the user must notice that their own iPad isn't the one waiting (ADR 0011) |
| Someone who sees a valid QR code **and** alters traffic on the network | **No: accepted risk** (ADR 0011). They could relay a pairing, keep the device key, and draw without the iPad until it is removed |
| Someone holding a paired, unlocked iPad | Only by removing its key on the PC |
| Software already running as the user on the PC | No: it can inject input without us |

## Trust boundaries

Network to session layer; session layer to codec; codec to injection; settings file and key storage to the agent.

## Threats and controls

| # | Threat | Control | Test |
|---|---|---|---|
| 1 | An unpaired device sends pen input | Nothing reaches the codec before a completed handshake | Unauthenticated packets never reach a recording sink. **Passing in the session server:** `SessionServerTests` |
| 2 | Captured packets are replayed | Counter nonces and a 64-message replay window that moves only after decryption succeeds | At the session layer, before `seq` can hide a fault: a duplicate and a too-old counter are rejected, and a forged huge counter changes nothing. **Passing:** `SecureChannelTests`, `ReplayWindowTests` |
| 3 | A captured handshake is replayed | A session becomes active only after its first valid encrypted message, and until then never displaces the active one | A replayed first message leaves the current session drawing |
| 4 | The QR code is photographed | Single use, enforced atomically; 2-minute expiry; the Allow prompt; replaced by a device key | A used or expired secret fails; of two simultaneous handshakes with one code, only one pairs and the other is told the code was used when it tries again; no key is sent before Allow. **Passing:** `PairingTests`, `PairingCodeTests` |
| 5 | A malformed packet crashes the agent or corrupts memory | Bounds checks, a decoder that never throws, fuzzing | Fuzz corpus and invalid vectors. **Passing in the listener, for random bytes only (not a fuzzer):** `PageSocketTests` |
| 6 | A flood of new or replayed handshakes exhausts the agent or locks out a real device | The tag is checked before any state is kept; repeats share one half-open handshake; a 5 s limit and a cap per device, oldest out first | During a flood an active session stays within its latency budget, and a paired device can still connect. Cycling many captured handshakes can delay it (`spec-v0.md` §5); the test records by how much. **Built** (limits in `spec-v0.md` §6), **passing:** `KeyExchangeLimitTests` for the key exchange limits, and that 16 captured handshakes replayed faster than the device resends keep it out for as long as they last, while another device connects and it gets in at its first resend afterwards; `PageFloodTests` for a reconnecting flood: only one address's burst reaches the server, the active session still draws and a second device connects; `RemoteBudgetsTests`. **Not shown:** a latency budget (the flood test allows a frame 5 s), a flood from many addresses through the listener, or one on a real network |
| 7 | An attacker forces an older cipher suite | A minimum suite; the suite is bound into the handshake; the client never retries lower by itself | An altered suite byte fails; a suite below the minimum is refused; a forged `Refused` changes nothing |
| 8 | The connection dies mid-stroke and the pen stays down | The watchdog lifts it, and tries again when that fails (**built:** `StrokeFollowerTests`, and its timer: `TimingTests`). **Built:** when Windows refuses an input, the pen is raised where it last was, or its device is removed. `[NEEDS VERIFICATION: what Windows does with a contact when the agent is killed]` | Silence for the timeout produces a lift. **Passing:** `StrokeFollowerTests` for the silence, `SyntheticPointerSinkTests` for a refused input |
| 9 | Input reaches administrator windows | The agent never runs elevated `[NEEDS VERIFICATION: Windows blocks pen injection into elevated windows from a normal process]` | Manual check, once per release |
| 10 | The agent listens on a public network | Bound only to private networks and closed while off; a network that turns public closes it; only local-subnet senders accepted, including over IPv6; the firewall rule matches and goes on uninstall | A network change closes the listener; a packet from outside the subnet is dropped; no rule remains after uninstall. **Passing in the listener, on the loopback address:** a sender outside the subnet is dropped before its request is read, and the subnet's rules for IPv4 and IPv6, including that a prefix too short for one link is refused; and no wildcard address is listened on, with or without a scope id (`PageRequestTests`, `LocalSubnetTests`). **Passing for the choice of a private network:** `HomeNetworkTests`. **Passing with a pretended network:** the port opens only for "Add iPad", or for up to 2 minutes when the user resumes after a pause that sent a still paired iPad away, on one private network with the firewall rule in place; after a pause only on the address it had. It closes within about a second of a pause, a change of network or an expired code (`ConnectionTests`, `FirewallTests`). **Seen once on a real PC and iPad (2026-12-22):** closed before "Add iPad", then open on the Wi-Fi address only, and closed half a second after a pause. Opening again after a pause wasn't seen on them yet. **Not built:** the installer's removal of the rule |
| 11 | A lost iPad keeps access | Removing it on the PC deletes its key and ends its session | A removed device's next packet and handshake fail. **Passing for the open session and waiting handshakes:** `SessionServerTests`. **Passing for the key:** `DeviceStoreTests`. Restoring an older copy of the file, as a backup does, brings a removed device back |
| 12 | The user doesn't notice someone is connected | Tray state, a notice on connection, the pause hotkey (**built,** the three not tested automatically) | Pause stops injection at once. **Passing:** `PauseTests` |
| 13 | Keys or strokes leak into logs or diagnostics | No key material or coordinates logged; the diagnostics export lists its contents first | The export is scanned for known test keys. **Passing in the listener:** nothing reaches the console (`PageSocketTests`); it is given no logger. The export isn't built |
| 14 | The Safari page is altered in transit | None possible over http: development only, off by default, never released | Release builds don't contain the page |
| 15 | Packets are held back and delivered later, when the user has walked away | Sessions end after 3 s of silence, and after 10 s without an answer to a ping that came in time; pen frames and button events older than 250 ms are dropped, by a clock the agent checks every second. An attacker who also delays that check stretches it to about 500 ms | Nothing older than 500 ms is injected, with the heartbeat normal, delayed or dropped; late frames don't hold the pen down |
| 16 | A device draws before the user allows it | A pairing session accepts no pen messages | A `PenFrame` in a pairing session never reaches a recording sink. **Passing:** `PairingTests` |
| 17 | A session ends or is replaced with the pen still down | Every end of a session lifts the pen first and clears its state | Each way of ending a session, mid-stroke, produces a lift. **Passing:** `SessionServerTests` for each way, `PenInputTests` down to the pen, `PageCloseTests` for the listener closing |
| 18 | A device name misleads the user in the Allow prompt | Plain text, 64 bytes at most, control and direction characters removed | Names with such characters show without them. **Passing:** `DeviceNameTextTests` |
| 19 | A website open in a browser on the network reaches the listener, by DNS rebinding, a cross-site WebSocket or a frame | `Host` must be the listener's address; the WebSocket needs the page's own `Origin`; headers forbid framing and loading from elsewhere | Another host name or origin is refused and the headers are present. **Passing:** `PageRequestTests`. Safari on iPadOS 26 runs the page with these headers (2026-12-22); that it enforces them wasn't tested |
| 20 | A client holds the listener's connections, or sends without end | Caps on connections and WebSockets, in total and per address; on header size and time; on message size and rate and the frame rate; and on the outgoing queue. A silent WebSocket, and one that proves no key within 10 s, is closed | **Passing:** `PageRequestTests`, `PageSocketTests`, `PageFloodTests`, `FrameMeterTests`, `RemoteBudgetsTests`. A few addresses together can still take every WebSocket or connection (`spec-v0.md` §6) |
| 21 | A paired device makes the agent press other keys than undo and redo, presses them at a bad moment, or leaves a key down | The message names a gesture, never a key; the agent ignores it while paused, switched off, unauthenticated, late, too often, while the pen touches or while the user holds a modifier key; it remembers the keys it pressed and tries their release until Windows takes it (ADR 0013). Accepted: undo in the wrong program, and work lost to many undos followed by a stroke | **Planned, not built:** each case leaves a recording keyboard empty; a refused release is tried again, also after a pause and a session's end; reconnecting doesn't reset the limits; the key is sent by its virtual code. By hand: German and French layouts |
| 22 | Someone holding a paired iPad presses "Add iPad" and "Allow" with its pen, and so pairs a second device that outlives the first one's removal | The pen is lifted before the PC asks, and its input is dropped until the pairing is over; if it can't be lifted, the PC doesn't ask. "Add iPad", "Show a new code", "Allow" and "Remove" ignore clicks within 2 s of the last pen input, also a click that waited while adding a device kept the window busy. The pen can't press "Allow" directly. **Not covered:** the pen can use every other program on the PC, as a mouse can, so a program started with it could still allow a device later; and a click that waits because something else froze the window for over 2 s is judged when it is handled. After a theft, remove the iPad, look for iPads in the list that you don't know, and treat the PC as if a stranger had used it | A connected device's input during the question and the saving never reaches the pen, and a stroke doesn't go on afterwards; each of those buttons does nothing until 2 s have passed. **Passing:** `PairingTests`, `PenInputTests`, `StrokeFollowerTests`, `WindowModelTests`. The check before the "Remove" confirmation opens is not tested in the window itself |

## Where cryptography is used

| Use | Algorithm | Owner | Replaced by |
|---|---|---|---|
| Channel and pairing | Noise suite 1 (X25519, ChaCha20-Poly1305, SHA-256) | Us | A new suite; the floor is raised (ADR 0007) |
| Key storage on the PC | Windows' per-user protection, DPAPI (`DeviceStoreTests`; `raw-sources/windows-clock-timer-dpapi.md`) | Microsoft | Its updates |
| Key storage on the iPad | Keychain | Apple | Its updates |
| App signing and store delivery | Store certificates | Apple, Microsoft | Their migrations |
| Commit signatures and release attestation | GitHub | GitHub | Its migrations |
