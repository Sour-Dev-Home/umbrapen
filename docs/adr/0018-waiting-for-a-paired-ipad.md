# 0018. Waiting 10 minutes for an iPad that is already paired

- Status: **Accepted** by the maintainer (2026-12-26). They decided the goal on 2026-12-22: Umbrapen may open its port for 10
  minutes at the start, or on "Connect iPad", without a new code, for paired iPads only; and it says "back soon" when it
  quits, so that the iPad's page keeps its key for up to 10 more minutes. On 2026-12-25 they said yes to the details, to count once their
  security review has passed (step 8b of [`release-listener-plan.md`](../release-listener-plan.md)), and decided that a release doesn't wait
  at the start, only after "Connect iPad" ([0020](0020-what-a-release-listens-for.md)). The review took place on 2026-12-26: it found the
  design safe, and two mistakes that the two rows marked "added 2026-12-26" for a double-click and a late iPad mend. **Those two rows are
  the implementation's.** Since step 9 (2026-12-29) a release does it so
- Deciders: the maintainer
- Extends: [0012](0012-when-and-where-the-agent-listens.md), whose other conditions all still apply, and
  [0011](0011-security-model-noise-pairing-and-limits.md)

**Decided by the maintainer on 2026-12-28:** after a lost connection or the iPad's goodbye, [0012](0012-when-and-where-the-agent-listens.md#longer-after-a-lost-connection-2026-12-28)
now waits 10 minutes instead of 2, because an app that was closed and opened again after 2 minutes found nobody. The price:
the port is open 8 minutes longer to the home network. A lock, another user, a sleep or an administrator prompt ends what is
beyond the first 2 minutes. Below, **"the iPad's time"** is that: 10 minutes after a lost connection, 2 once one of these has
happened.

**Note, 2026-12-26:** the maintainer dropped the visible countdown. The window says "Open Umbrapen on your iPad." while it
waits, and "Stopped waiting" once the 10 minutes are over without an iPad. The 10 minutes themselves are as before.

**Decided by the maintainer on 2026-12-26:** a click on "Connect iPad" may be kept for up to 70 seconds, and the 10 minutes
begin when the pen works again. A lock, a change of user, a sleep after the click, a pause, "Stop waiting", removing the
last iPad and a move to another network end it.

**Also decided by the maintainer on 2026-12-26,** yes to all eight details of the security review. In all of them only an iPad that is
already paired can use the connection.
- **The click is cancelled, and they click again:** the PC freezes for more than a second, someone connects by remote desktop, or Windows
  asks for an administrator's permission. A message of Windows that is new to us does the same; that follows from the rule "in doubt it
  closes" and is not the maintainer's own word.
- **The click still counts:** the PC was locked and unlocked within a fraction of a second and Windows never reported it; there was no
  network at the click, and the home network appears within 70 seconds; the PC briefly changes to another network and comes back before the
  port opens.
- **What they notice:** when Windows reports waking or unlocking late, the port closes for about a second and the 10 minutes start again.
  A port that was still open closes briefly when they click while the pen is off, except within the iPad's time after it lost its
  connection. When waiting ends by itself, the window says so and why.

## Context

The PC keeps the key of a paired iPad, but only "Add iPad" and resuming after a pause open the port. So after Umbrapen
or the PC started again, or once the iPad was away for over 2 minutes (10 since 2026-12-28), a paired iPad had nobody to talk to.

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| When | **At the start and on "Connect iPad",** for 10 minutes, and only with a paired iPad in the list. Pressing again when it is over starts a full 10 minutes. During the 10 minutes after a lost connection the window offers "Stop waiting" instead (2026-12-28) | The whole time Umbrapen runs | One click after 10 minutes | The native app |
| Who gets an answer | **Only a saved key ID gets an answer, and only its key gets a session.** The last pairing code is deleted before the port opens, also a used one, so nobody can pair and nobody hears that a code was used | Leaving a used code its answer "already used" until its 2 minutes are over | An iPad that was late with a code gets silence instead of a reason, if "Connect iPad" is pressed within those 2 minutes | — |
| Once an iPad connects | **The 10 minutes are over** and ADR 0012 applies: the port closes when the iPad has been gone for 10 minutes, 2 after a lock or a sleep (2 until 2026-12-28) | Keeping what is left of the 10 minutes | — | — |
| "Add iPad" | **Ends the 10 minutes.** The port then closes with the code, as always | Going on afterwards | After "Cancel", one more click on "Connect iPad" | — |
| A pause | **Ends it for good.** Resuming brings back only the iPad that was connected at a pause, for 2 minutes (ADR 0012) | Going on after resuming | One click | — |
| A lock, a sleep, another user, or an administrator prompt on the secure desktop | **Ends it for good,** by the rule that ends a pairing code (threat 30), also when it was over before anyone looked. More than 1 s without the server's tick counts as a sleep, as it does there. The first 2 minutes after a lost connection go on as before; what is left of the 10 ends too (2026-12-28) | Going on after unlocking: nobody may be at the PC any more | One click after unlocking or after an administrator prompt | It is annoying in use |
| An iPad that connects after a lock, another user or a sleep has ended the wait, and before the connection has looked (added 2026-12-26) | **Its connection is cut at that look,** within about a second, and the port closes. Without a goodbye: it may be the user's own iPad, a second too early, so it keeps its key and goes on trying as after a lost connection. **Not cut:** one that connected before that, also when it comes back with a new connection at once; one in the iPad's time after a lost connection, also when that iPad was removed since the last look; and one that only the late news below preceded. **The same without a wait,** when the port was open for an iPad that was connected before a sleep of over 2 minutes, or for a code that a lock, a sleep or "Cancel" had ended: gone for over 2 minutes means a click ([0012](0012-when-and-where-the-agent-listens.md)). The maintainer was told on 2026-12-26 that their iPad therefore always needs a click after such a sleep. One that came while the code's 2 minutes ran stays | Leaving it connected, as until 2026-12-26: a paired iPad that was stolen could have the pen after the unlock. Refusing it at the handshake: the server knows nothing of the wait | It can be connected until that look: normally for up to about a second and without the pen, but **longer and with the pen when Windows answers slowly,** because the look waits for it (a known gap, finding 4 of the review of 2026-12-26). A stall of the server for over a second counts as a sleep here too | — |
| "Connect iPad" while the pen is off, as just after a lock or a sleep | **The click counts.** The window waits at once and offers "Stop waiting". The port doesn't open for the click before that; one that was open from before closes, except in the iPad's time after a lost connection. **The 10 minutes begin when the pen is free** and the port opens. Everything in this table that ends a wait ends this one too | Forgetting it without a word, as until 2026-12-26 | — | — |
| How long such a click waits | **70 s,** whatever the server's ticks do. The pen is off for up to 60 s after a sleep that Windows gave up | No limit of its own: the port could open much later, when nobody expects it | One click | — |
| News of a sleep or a stall after the click | **If it was surely over at the click, the click stays** and the 10 minutes begin again when the pen is free: a gap in the ticks that ended within 1 s of the click, or the message that the PC woke up or was unlocked, within those 70 s and without such a gap. **Anything else ends it:** a lock, another user, a remote desktop, and a message that is new to us | Ending every one: a click right after waking or unlocking was lost | A click during a longer stall is lost, and the window says so. If the PC is locked and unlocked again between two ticks (normally 0.1 s, up to 1 s on a busy PC) and the message of the lock never arrives, the click stays | — |
| What the window says when a wait ends by itself | **"Stopped waiting"** and why: no iPad came, "The PC was locked, asleep or busy, or Windows asked for permission", or "The PC wasn't ready for over a minute". Nothing once an iPad has come since the click, however short its visit. **But when an iPad was cut because it came after a lock or a sleep** (the row above), the window says so with the same words, also when nobody had clicked. Nothing after "Stop waiting" | Going back without a word | — | — |
| A start while the PC is locked | **Opens nothing,** also not after unlocking | Waiting for the unlock | One click | Umbrapen starts with Windows by itself |
| Removing iPads | **The last one ends it.** With others left it goes on for those | — | — | — |
| The network or the firewall says no | **As for "Add iPad":** nothing opens and the window says why, also at the start. A change of network ends the wait, also between the click and the open port. It counts from when Umbrapen gets to the click, normally at once and up to a few seconds later. Without a usable network at the click, the one that is there when the port opens counts | Saying nothing at the start | A notice at each start on a public network. A start remembers no network until its port was open | — |
| An error that nobody expected | **Ends the wait and closes the port,** so that no later look opens it after all | Trying again: the port could open hours later | One click | — |
| "Stop waiting", or a lock before the port is open | **Also forgets an iPad from an earlier pause,** so that the next pause and resume don't open the port for it. For a lock: not from a pause within the last second, whose next resume then opens it for up to 2 minutes, as after any pause (ADR 0012). "Stop waiting" also cancels a resume that no look has seen; only a pause that is still on keeps its own answer (2026-12-28) | — | — | — |
| "Stop waiting" | **Closes the port at once,** but leaves an iPad alone that has connected in that moment | Closing then too: the goodbye would make the page forget its key | — | — |
| "Stop waiting" without a click before it (decided by the maintainer on 2026-12-28) | **Offered whenever the port is open for an iPad that isn't there:** after a lost connection or a goodbye, after a pause, and for one that was just paired. The same button in the same place, filled, and no "Connect iPad" beside it. It closes the port at once, without a goodbye, and forgets every iPad that was waited for; the pairing stays. One that has just connected stays. Not offered while a code shows or an iPad is connected | Only "Pause" or quitting, as until then | To begin a full 10 minutes, or to open a new port for one that takes no connections, two clicks: "Stop waiting", then "Connect iPad" | — |
| A button that has only just appeared (added 2026-12-26) | **"Connect iPad", "Show the code", "Stop waiting" and "Go on" ignore a click in the first half second** after they took another button's place, however it is made: mouse, keyboard or screen reader. "Pause" always counts | Taking the second click of a double-click on "Stop waiting" or "Go on" for "Connect iPad" or "Show the code": the port opened again | A real click within that half second is lost, without a word | — |
| The pen | "Connect iPad" ignores clicks within 2 s of pen input, as "Add iPad" does (threat 28). "Stop waiting" doesn't: it only takes access away | — | — | — |

The connection looks once a second, so the end of the 10 minutes, a pause, a lock and a removal close the port within
about a second. A paused server answers nothing in that second, a removed key gets no answer, and a locked PC takes no
pen input. On waking, a paired iPad can get an answer, and a session, until that first look, which cuts it if the click or
the last connected iPad is too long ago. When the look comes before the server's first tick, the next one does it.

## "Back soon"

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| What is said | **A new `Bye` reason, 6** (`spec-v0.md` §3), sealed like every other. An older page takes it for "finished" and forgets its key; a newer page with an older Umbrapen hears "finished", as before | A message of its own: an older page would ignore it, and the same goodbye would follow | — | — |
| When | **Only when the program quits,** to the iPad with the open pen session: Quit, Windows shutting down or signing out, and a stop after an unexpected error. Everything else says what it said: a pause, a removal, a refused or unfinished pairing, a session that is replaced, "Add iPad" and every other closing of the port | Every closing of the port: an iPad would wait although nothing brings the port back | — | — |
| How long the page keeps its key | **10 minutes from the goodbye's arrival,** by the page's clock and by the date, whichever moved further, looked at before anything else on waking. Then it wipes the key as always | One clock: it may stand still in a sleep `[NEEDS VERIFICATION: in Safari]` | A date that is set forward ends it early | The native app |
| What starts the time again | **Only a session that worked** (`HelloAck`). A second "back soon", "busy" or "paused" before that doesn't lengthen it | Every authentic answer of the PC | If another iPad has the pen for the whole 10 minutes, this one needs a new code | — |
| How often it tries | **10 s after each try,** and at once when the page is visible again. A try lasts 5 s, so it finds a PC that is back within about 15 s | The growing waits after a lost connection: they end after 8 tries | — | — |
| Where the key is | **In the page's memory only,** as before (ADR 0011). A reload deletes it | Browser storage | It doesn't survive a reload | The native app |

**A page that sleeps can't wipe anything until it wakes.** The key then stays in the sleeping page's memory for longer than
10 minutes, but it is wiped before it is used. **One exception:** when the page's clock stood still in the sleep and
someone also set the iPad's date back meanwhile, the page can't tell that the time is over. That needs the iPad in hand,
and removing it on the PC still ends its access. What someone on the network could gain is in threat 39: a little time.

## Does the iPad come back?

What the page does is in `web/src/session/client.ts` and tested against a fake agent (`client.test.ts`,
`backSoon.test.ts`). It keeps its key **in memory only**. What iPadOS does with a page in the background is
`[NEEDS VERIFICATION]`. "Yes" needs the same address and a port that is open: after a start that is 10 minutes, and later
"Connect iPad" opens it. Umbrapen doesn't start with Windows by itself.

| What happened | Does it connect without a code? |
|---|---|
| The iPad slept, or Safari was in the background, while Umbrapen was closed and started again | **Yes, if Safari kept the page** `[NEEDS VERIFICATION: for how long it does]`. The session was over before Umbrapen closed (3 s of silence), so no goodbye was said. The page tries when it is visible again |
| The iPad was away for over 10 minutes (2 after a lock or a sleep) and Umbrapen kept running | The same: "Connect iPad", then wake the iPad |
| The PC cut it because it connected just after a lock or a sleep had ended the wait | **Only after "Connect iPad" is clicked again,** and for the page within about 2 minutes: then it gives up and forgets its key. The app never gives up |
| Umbrapen crashed or was killed, or the PC lost power, with the page open | **Only within about 2 minutes:** 8 tries with waits of 91.5 s in all and up to 5 s each. Then the page gives up and forgets its key. Waking the page during that time costs no try |
| **Umbrapen was closed normally while the iPad was connected** | **Yes, within 10 minutes** of closing it, also when the iPad slept in the meantime ("Back soon"). Later: no. Tried by the maintainer on 2026-12-22 (iPad Air 3): after Quit and a new start the iPad came back without a code within about 17 s, and the pen drew |
| **The PC was shut down or restarted, or the user signed out, while the iPad was connected** | **Yes, within 10 minutes, if the goodbye gets out** `[NEEDS VERIFICATION: that Windows leaves Umbrapen the time and the network for it]`. If not, it is as after a crash: about 2 minutes |
| Umbrapen was closed while it was paused, or while another iPad had the pen, with the page open and trying | **Yes, without a limit:** the page was told "paused" or "busy" before, and keeps its key while it stays loaded. This was so before |
| An iPad whose page was loaded before this change | **No.** It takes "back soon" for "finished". A new code loads the new page |
| The page was loaded again, or Safari dropped it | **No.** The key is gone |
| The PC has another address | **No.** The page only tries the address it came from |
| The iPad was removed on the PC | **No.** Its key gets no answer |

What is left needs **the native app,** with the key in the Keychain and a way to find the PC's new address (ADR 0011).
Storing the key in Safari would survive a reload too, but stays rejected: a page that was altered on the way could read
it, and threat 14 has no control over plain http.

## Consequences

- **"Add iPad" is no longer the only thing that opens the port without a pause:** starting Umbrapen does too. For 10
  minutes anyone on the local subnet can reach the listener: they get the page's files, which hold no secret, and the
  limits of threats 6 and 20 apply. Only a saved key ID gets an answer, and only its key gets a session.
- **A lost or stolen iPad that is still paired can connect in that time** without anyone at the PC doing anything but
  starting Umbrapen. Removing it is still what ends its access (threat 11), and the tray icon shows the connection (threat
  12).
- Someone who claims the PC's address or floods the port can keep the iPad out, as before (`spec-v0.md` §6).
- **A release opens nothing at the start** ([0020](0020-what-a-release-listens-for.md)), and nobody is told then to run the
  firewall script. "Connect iPad" and "Add iPad" open the port as in a development build, without the Safari page. Until
  2026-12-29 a release had no listener at all.
