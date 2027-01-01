# What a released Umbrapen listens for

**The plan (2026-12-25). Since 2026-12-29 a release listens for the pen (step 9) and shows the screen after a yes (step 16), and nobody but the maintainer may have one yet.** Steps 7 to 9 were
reviewed on that day, and then part A of the attack test passed on the pen's path (step 13), before a release had `/mirror`. The review of mirroring as a whole (step 19) and `/mirror` in the
attack test followed on the same day. One short attack test by hand, in place of part B, passed on 2026-12-30. The rest of the checks by hand is still to come. The table in part 6 says which steps are built. The decision is in
[ADR 0020](adr/0020-what-a-release-listens-for.md), accepted by the maintainer on that day. "The release" means the PC program that other people install. "The
development build" is the one used until now.

## In plain words

The development build does two jobs through one opening ("port"): it serves the test page for Safari, and it takes the pen's connection.
The page was only ever a tool, because somebody on the network could change it on its way. So the release has no page.

**The release has the opening for two jobs: the pen's connection from our app, and the picture of the PC's screen on its way to it. Both are
built.** The second one is there only for the moment after somebody at the PC said yes. The page is left out when the program is built, not just
switched off. Whoever asks for anything else gets "not found" and is cut off. It opens only after a click on "Connect iPad" or "Add iPad".

**Can really only our app connect? Nearly: only an iPad that holds a key can do anything.** Any program can knock, and could
pretend to be our app, because the network can't tell programs apart. So the lock isn't "is this our app?" but the key, which an iPad
gets only from the code on your screen, plus your "Allow".

**What a stranger on your Wi-Fi can still do:** see that Umbrapen is there while it is open, see that an iPad is connected and when it
sends, and get in the way, so that your iPad connects late or not at all. Without a key they can't draw, read your strokes or see your
screen. **An iPad that was stolen still has its key:** whoever holds it has the pen, and with it nearly the whole PC, until you remove that iPad.

**Showing the PC's screen on the iPad is in the first release** (you decided so on 2026-12-25). The pen's part is finished and checked first. Then
the screen's part joins, with a security check of its own. Nobody else gets anything before both are done. It always starts at the PC, with
a question each time, and a sign shows for as long as it lasts. While it is on, whoever holds the iPad sees the screen and can use the PC.

**Before anyone else gets it:** you try a release on your own PC, the attack test runs again on it, now also with an attacker
inside the same Wi-Fi, and an automatic check looks inside the very package that is uploaded.
**This text must change then too:** `PRIVACY.md:24` says that only development builds show the PC's screen, and the website's check looks for such words (`site/lib/check.ts:16`).

**It also brings a duty.** The release carries Microsoft's .NET with it. When Microsoft fixes a serious hole there, you submit a new version within
7 days, because users get the fix in no other way (decided, part 7).

## 1. What the release listens for

### What stays and what goes

One TCP port, 47810 (`agent/src/App/ConnectionParts.cs:20`), on one address, open only when
[ADR 0012](adr/0012-when-and-where-the-agent-listens.md) and "When the port is open" below say so.

| In the development build | In the release |
|---|---|
| `/pen`, the pen's WebSocket (`agent/src/Network/PenRequests.cs`) | **Stays** |
| Pairing | **Stays, inside `/pen`.** It is a session like any other, whose key comes from the code (`spec-v0.md` §5). It has no path of its own |
| `/mirror`, only while an offer waits (`PenRequests.cs`) | **Stays, as the second and last path,** and joins after the pen's part is done (steps 14 to 21). See "The second path" below |
| The page, scripts and styles (`PageAnswers.cs`, `PageFiles.cs`) | **Gone,** also from the program's code |
| Rules for browsers about the page (`SetHeaders` in both) | Those about the page's own scripts go. "Load nothing", "no framing" and "don't store" stay on the refusal, at no cost |
| Delay figures from the client | Read and thrown away, as today: the release has nothing that counts them (`agent/src/App/Agent.cs:56-61`, `agent/src/Session/Sessions/SessionServer.cs:670`) |

**One answer for every request that is refused:** 404, empty, and the connection is closed. That covers a wrong path, method, `Host`
or `Origin`, a request with a body, one that isn't a WebSocket, and no free WebSocket. In a development build with its page these are 400, 403, 404 and 503. The
app loses nothing: the core only learns that a connection closed or never opened
(`swift/Sources/Umbrapen/Session/Client/FrameTransport.swift`, `TransportEvent`). (For a wrong `Origin` the standard
[recommends 403][origin]; it doesn't demand it.)

**Two cases get no 404.** A connection too many, over the 32 or over an address's 12, is closed before any request is read
(`Admit` in `agent/src/Network/OwnNetworkTransport.cs` for the 12; Kestrel itself for the 32). And Kestrel answers a broken or slow request with a
code of its own; a test lists those (`RefusalTests`), and so does `spec-v0.md` §6, "Listener".

**Seen while building (2026-12-29): Kestrel's 32 doesn't count an open WebSocket.** Once a connection is a WebSocket it counts only for the 8. So there can be up to 32
connections and 8 WebSockets beside them. An address's 12 count both.

### The second path, `/mirror`

- **When it exists.** Only while an offer waits: somebody at the PC said yes, the sign was drawn, and the PC sent two new keys inside the open pen
  session. An offer waits 10 s at most. After a lost connection the PC makes new ones for a minute, at most one a second
  ([`spec-v0.md`](protocol/spec-v0.md) §5, "Mirroring"). **No message from an iPad brings the path up.** Once the pictures' connection is taken, it is gone again.
- **What it answers otherwise:** the same empty 404 as a path that never existed, also to a wrong request while an offer waits (step 8).
- **Who it answers (built in step 16):** only the address that the open pen session comes from (`SessionServer.OfferFor`). Before that any address on the network got a WebSocket while an offer
  waited. It gained nothing without the key, but learned that mirroring starts, and took a place. Somebody who claims the iPad's address still gets that far.
  The gain is small, because the size of the packets shows anyway that the screen is shown; it mainly saves places. The address is the one that the session's last valid packet came from. **One case can fail:** an iPad on cable
  and Wi-Fi at once may use another address for each connection. Its `/mirror` then gets 404 and mirroring doesn't start, while the pen goes on.
  **Someone on the path can become that address:** they hold back a valid packet of the iPad's and deliver it first, from their own address. That lasts until the iPad's next
  packet. If they also hold back the iPad's first packet for `/mirror` and deliver it first, their connection takes the offer. The result is no picture for anybody and a hint that
  mirroring starts, never a picture for them: they have no key.
- **What a connection there can do:** nothing, until a packet opens with the offer's key. Another packet closes only its own connection, and the offer stays for the iPad.
  So several connections from the iPad's address can be open until the first of them proves itself. That one gets the pictures. The others close at their next packet, at the end of their 10 s, or with the mirroring.
- **When nobody has looked at the port for 5 s,** so that it can't be known whether it may be open, `/mirror` gives the 404 too, also on a connection that was accepted before, and no connection takes the offer. Pictures that run already go on, as the pen does.
- **The budgets hold for it too:** the first packet counts as one of an unproven sender (`agent/src/Network/MirrorSocket.cs`), the limit on
  WebSocket frames covers both paths (`PenListener.cs`), and 10 s without a proof close it. After that the iPad may only answer pictures, one answer for each.

**The places: 4 WebSockets per address and 8 in all stay.** An iPad with the picture uses two. After a drop its old pen connection can stay for up to 10 s
(`ListenerLimits.IdleTimeout`), while the pictures' one is given up after 3 s, so one drop fits. **A second drop within those 10 s fits too, exactly**
(tested in step 18, 2026-12-29, `MirrorSocketTests.Drops.cs`): the two old pen connections and the new pair are all 4. The old pictures' connection gives its place back as soon as
the new session begins. A third drop, or another try of the app that stays open, finds no place until the oldest is 10 s silent, so the iPad waits some seconds then, well within the
minute. More places would also be more for a removed iPad or a stranger to hold, so the limits stay.

### Who sees or causes what

| Who | Sees | Can cause | Can't |
|---|---|---|---|
| **A stranger on the same network,** without a key | That the port is open. **That it is Umbrapen:** a request with the right address, `Origin` and `/pen` is let in as a WebSocket. The iPad's address, the time and size of packets, and the `key_id`, which stays the same (`spec-v0.md` §5, "Known limit"). **While the screen is shown:** that it is, and when something on it changes, by the size and rhythm of the packets, not what | **While the screen is shown,** break the pictures' connection by getting in the way: the pen is then held until the picture is back, for a minute at most each time, and they can break it again after each return ([ADR 0016](adr/0016-live-mirroring.md), "States"). Take all places or use up the limits, alone, by claiming several addresses, so that the iPad connects late or not at all (`spec-v0.md` §6, "Still open"). **On the path,** deliver the iPad's held-back packets first and so take the offer: no picture for anybody ("The second path"). Take over the PC's address and cut the iPad off | Read or change what is sent, a picture included, pair without the code and "Allow", move the pen, start mirroring |
| **The same, recording and replaying** | Nothing more | Recorded first packets of an iPad get an answer, and can keep that iPad out for as long as they come (`spec-v0.md` §6) | Open a session, read, draw |
| **The same, seeing a valid code** | The secret | Scan first, or relay the pairing: the accepted risk of [ADR 0011](adr/0011-security-model-noise-pairing-and-limits.md) | — |
| **A stolen iPad that is still paired** | Without a yes on the PC, no picture. **Taken while the screen is shown, or up to 20 minutes after the last touch: the whole main monitor,** passwords and messages too | **Full control of the pen,** whenever the port is open: click, drag, open programs, and type with Windows' touch keyboard, blind (ADR 0011, "Consequences"). **With the picture, by sight, and for as long as they keep touching,** until somebody at the PC ends it or it locks. What they saw, did or installed stays | Start mirroring directly (a program that the pen started earlier can click the button, as ADR 0016 says), choose another monitor, come back after it was removed on the PC |
| **A paired iPad without an offer,** also a second one while the first one gets the picture | 404 at `/mirror`, as a stranger | What the pen allows it. A session of another iPad ends the pictures | Ask for the picture, or take the other one's offer: its keys went only into the other session |
| **An iPad that was removed** | As a stranger. When it is removed while the screen is shown, up to 2 pictures that were on their way can still arrive | Today: keep holding up to 4 of the 8 WebSockets, if it was connected when it was removed (`spec-v0.md` §6), because only the pictures' connection is cut; the pen's gets a goodbye and nothing more (`agent/src/Session/Sessions/SessionServer.cs:311-321`). **After step 2b: only what a stranger can** | Send input, open a session, or get a new picture: removing it ends mirroring for good |
| **A web page in a browser** on the network | Perhaps, by timing, that something answers at that address | Short connections, which are refused and closed, and which count for that device's address. If it is open **on the iPad itself,** it can take the iPad's own places | Open `/pen` or `/mirror`, read an answer, reach the pairing |
| **A browser on the PC itself** | As above | Once the own-network check is in, very little: rule S4 accepts a sender with the PC's own address and resets it at once ([own-network check](own-network-check.md)) | As above |
| **Another program on the PC** | — | **Out of scope:** it can move the pen without us. It can also take the port first; "Add iPad" then says that another program uses it | — |

### The rules without a page

- **`Origin`.** A browser has to send it with every WebSocket, and a page's script can't change it ([source][origin]). Today only
  the page's own origin gets in (`PenRequests.cs`): `http://`, the PC's address and the port. **No page that a release serves has
  that origin, because a release serves none,** and the app has to send the same value as today. Two pages can still have it: a development
  page left open in Safari, and one from somebody who took over the PC's address. They get to the door and no further, for want of a key.
  Any program that isn't a browser can send what it likes, as [the standard says][origin].
- **`Host`.** Must be the PC's address and port, as today (`PenRequests.cs`). It stops names that were made to point at the PC.
- **Limits.** All stay as they are, in both builds (`agent/src/Network/ListenerLimits.cs`): 32 connections and 8 WebSockets in all, 12
  and 4 per address. Three addresses can fill the connections and two the WebSockets, and one device can claim several addresses.
- **Budgets before a key is proven, and for key exchanges:** unchanged. **They count packets inside an open WebSocket.** Nothing limits
  how many new connections or refused requests somebody makes in a second, today either. What that does to an iPad is measured on `/pen` since
  2026-12-29, between containers: nothing that it notices from one address, but two or more together can keep a new iPad out (part 5). On `/mirror` it is measured too, since the same day (part 5).
- **Pairing:** unchanged. The code works once, for 2 minutes, and needs "Allow".

### When the port is open

**Decided by the maintainer on 2026-12-25: (b). In the first release the port opens only after a click on "Connect iPad", then for 10 minutes.** "Add iPad", and
the 2 minutes after a pause or a lost connection, stay as they are (the maintainer made the time after a lost connection 10
minutes, or 2 after a lock or a sleep, on 2026-12-28, [ADR 0012](adr/0012-when-and-where-the-agent-listens.md#longer-after-a-lost-connection-2026-12-28)). The three ways that were compared, for an iPad that is already paired; in all of them only
a saved key gets a session:

| | (a) 10 minutes at every start, as the development build | **(b) Only on "Connect iPad"** | (c) 2 minutes at every start |
|---|---|---|---|
| For somebody who draws every day | Nothing to do on the PC | **One click on the PC per start** | Nothing, if the iPad is at hand at once. Otherwise one click |
| Strangers on the network | Reach Kestrel after every start, though nobody asked for a connection | Reach it only after somebody at the PC clicked | As (a), for a fifth of the time |
| A stolen iPad, still paired | Connects after a start, with nobody touching "Connect iPad" | Connects only while the port is open for something else that somebody did: the 10 minutes after a click, "Add iPad", the 2 minutes after a pause or the 10 after a lost connection | As (a), for a fifth of the time |

(b) costs one click and takes away the time in which nobody asked. **It doesn't stop a stolen iPad for good:** in the 10 minutes after a click it can still connect, and only
removing it on the PC ends its access. The switch is `ConnectionParts.WaitsAtStart`: a release sets it to false, and "Connect iPad" works
on its own (`Connection.StartWaiting`). The development build keeps (a). **Ask
again if Umbrapen ever starts with Windows:** then every start of the PC would count.

### What the yes to ADR 0018 accepts

The maintainer said yes to the rest of [ADR 0018](adr/0018-waiting-for-a-paired-ipad.md) on 2026-12-25, to count once its own security review had passed. **That review took place on 2026-12-26** (step 8b), and
the ADR is Accepted since then. It holds about 20 rulings. Its row "At the start" doesn't count for a release. The yes accepts the others, and with them that for 10 minutes after each click every
paired iPad can connect, a stolen one included:

- **"Connect iPad"** opens the port for 10 minutes; pressing it again begins a full 10 minutes. Only a saved key gets an answer, and the last pairing
  code is deleted first.
- **It is over** once an iPad connects; with "Add iPad", "Stop waiting" or a pause; with a lock, a sleep, another user or an administrator prompt;
  when the last iPad is removed; when the network changes; and after an error that nobody expected. After each of these it takes a new click.
- While the PC is locked it opens nothing. When the network or the firewall says no, the window says why.
- "Stop waiting" also forgets an iPad from an earlier pause, and leaves one alone that has just connected.
- "Connect iPad" ignores clicks within 2 s of pen input.
- **"Back soon":** only when Umbrapen quits, it tells the connected iPad so. The Safari page then keeps its key for 10 minutes and tries every 10 s; its
  five other rulings are about that page alone. The app keeps its key after every goodbye but "device removed" (ADR 0019).

Its sentence "A release opens nothing" is replaced by this plan.

### Does Kestrel stay?

**With mirroring in the first release a hole in Kestrel weighs more:** it would be in a program that can also capture the screen. That doesn't change the choice below, because
such a hole would already reach the pen, but it is a reason to keep the 7 days.

Kestrel is Microsoft's web server inside .NET. It reads the first request, which anyone on the network can send.

| | Kestrel, without the page | Our own small reader, then .NET's WebSocket | No web request at all: plain TCP with a length before each packet |
|---|---|---|---|
| Who reads a stranger's first bytes | Microsoft's code, used by very many servers | Ours: .NET has the WebSocket, but [whoever uses it answers the request][dotnet] | Ours, but only 2 bytes |
| Code of others in the program | The most, nearly all of it unused | Little | Least |
| What browsers can do | Refused by `Origin` | The same | They can't speak it |
| Work | Take parts out. The tests exist (`agent/tests/Network.Tests`) | New reader, limits, time-outs, fuzzing | The same, and a new transport in the app |
| Fixes | From Microsoft; we ship them (below) | The same for the WebSocket; the rest is ours | Ours |

**Chosen: Kestrel stays for the first release.** The development build and the release then run the same code, so every day
of use tests it, and the own-network check is planned on it. Our own reader would swap well-tested code for new code at the
one place that strangers reach. **The price: a hole in Kestrel is ours to ship a fix for.** An example is [CVE-2025-55315][dotnet], rated 9.9
of 10. It confuses servers that stand behind another one, so it probably wouldn't have hit this listener; but programs that brought their
own .NET had to be built and shipped again.

**Plain TCP is the better end state.** USB is planned that way already ([ADR 0010](adr/0010-transport-websocket-then-udp-then-usb.md)).
Look at it again when USB or UDP is built, or after a hole in Kestrel that reaches us.

### Does the release bring .NET along?

No document has decided this yet, and today's release build relies on the .NET that is installed. For the Store and for a download:

| | **Bring it along** | Rely on the installed one |
|---|---|---|
| Store package | Works by itself. Seen on 2026-12-30 with the test package, in Windows Sandbox, where neither .NET nor `vcruntime140.dll` was installed ([fourth run](raw-sources/ms-windows-sandbox-fourth-run.md)): it started, showed its window and used its own copies | In a discussion in .NET's own repository, a collaborator says that for such a package ["option is to use self-contained deployment only"][dotnet]. No page of Microsoft's found that says otherwise `[NEEDS VERIFICATION]` |
| Download | Works by itself | The user first installs **two** things, [as administrator][dotnet]: the Desktop Runtime for the window, and the ASP.NET Core Runtime for Kestrel |
| Fixes | [Only with a new version from us][dotnet] | [Microsoft Update can bring them][dotnet], if the user's PC takes them |
| Which version runs | The one we tested | The newest 10.0.x on that PC |
| Size | Larger. Not measured | Small |

**Chosen: bring it along, in both.** The Store leaves hardly another way, and for a download two installers with an administrator prompt would
lose people and add steps to go wrong. The one real loss is that Microsoft no longer repairs it behind our back. So two things are part of the
plan: step 11, which notices a fix, and the maintainer's promise of 2026-12-25: **after a serious fix that reaches us, a new version is submitted within 7 days.** If that can't be
kept, the download is taken down and testers are told. **Old copies can't be switched off** ([ADR 0004](adr/0004-release-through-the-stores-open-core-licence.md)): whoever doesn't update keeps the hole.

## 2. How the app reaches the PC

**The code.** A development build shows a web address: `http://`, the PC's address, the port, `/#` and the secret
(`agent/src/Session/Pairing/PairingLink.cs`, in no release). A release shows the other form of
[`spec-v0.md`](protocol/spec-v0.md) §5: `UMBRAPEN`, a space, and 74 characters that hold the version, `key_id`, secret, IPv4
address and port (`agent/src/Session/Pairing/AppCode.cs`). `agent/src/App/CodeImage.cs` chooses, and draws the release's inside
`AppCode.Draw`. **The core reads both** (`swift/Sources/Umbrapen/Session/Pairing/PairingCode.swift`) and the examples
exist (`docs/protocol/vectors/pairing-codes.json`).

**What the Camera app does with it is tried once and noted; it stops nothing** (decided by the maintainer on 2026-12-25). The plain text that ADR 0019 chose stays,
also if the Camera app offers a web search for it. **The accepted risk:** somebody who taps that search sends the secret to a search engine. It works once and for 2
minutes, and still needs "Allow". The words beside the code tell people to scan it inside the app (step 4).

**The app needs nothing from the page.** From either code the core takes the address, the port, the `key_id` and the secret, and nothing
else (`PairingCode.swift`, `PCAddress.swift`). The app has to send the `Origin` and `Host` that the PC checks, and both follow from the
address and port. ADR 0019 chose Apple's Network framework, which [can add that header](raw-sources/apple-local-network-and-websocket.md).

**What iPadOS asks for:**

| Subject | What Apple says | For us |
|---|---|---|
| App Transport Security, the rule against plain http | It ["doesn't apply"][apple] to the Network framework; there "you take responsibility for ensuring the security of the connection" | No exception to ask for. The security is ours: Noise |
| Local network permission | An outgoing TCP connection to a local address [needs it][apple], with a text that says why. The user can change it at any time | One question at the first try, which can fail while the question is open. The app goes on trying and explains a "no" (step 9 of the [app's plan](native-app-plan.md)) |
| A special entitlement | Only for [multicast and broadcast][apple] | None. That would change if the app searched for PCs |

**Is `ws://` with Noise inside acceptable to Apple?** By what is written, yes. The review guidelines don't name TLS, HTTPS or App
Transport Security at all; 1.6 asks for ["appropriate security measures"][apple]. Noise encrypts and proves both sides with a key
that never crossed the network in the clear. What stays readable is that Umbrapen is used, the addresses and the `key_id`. Not known:
how a reviewer sees it `[NEEDS VERIFICATION: the first review by Apple]`. The notes for the review should say it in one sentence.
The question about encryption at each upload is a separate one, and is the maintainer's (ADR 0019).

**A risk that isn't about this listener:** guideline 2.5.5 says that apps ["must be fully functional on IPv6-only networks"][apple].
Umbrapen speaks IPv4 only, on purpose. Whether Apple holds a connection inside the home to it is `[NEEDS VERIFICATION]`. The
notes for the review should say that the app talks only to a PC in the same home, which has an IPv4 address.

## 3. What is development only today

This is how it was on 2026-12-25. The rows of step 14 also say what was built. `agent/src` had 49 `#if DEBUG` in 43 files, and no other condition of that kind but two in `Umbrapen.App.csproj` (lines 38 and 42);
the same search finds those two. Every one is in this table.

| Where | What it is | Sorted | Why |
|---|---|---|---|
| `App/ConnectionParts.cs` | Starting the listener; a release threw | **Moved in step 9** | It is the point of this plan. Only the page's folder and the wait at the start stay behind |
| `App/CodeImage.cs`, `QrImage.cs` (since step 9) | Drawing the code as a web address | **Stays** | A release draws the code for the app alone |
| `Platform/CrashReports.cs`; its call is in `App/Agent.cs:81` | Asks Windows to leave the program's memory out of crash reports | **Moves, now** (step 3) | See "Memory in crash reports" below |
| `App/Agent.cs:56-61` | Counting delays | **Stays** | Measuring is for us. The release then takes no figures from a client |
| `App/Agent.cs:70-98` | The start options for mirroring and for lost strokes, and the call that turns mirroring on | **The options stay. The call moves:** a release always makes it, with the real screen as the only source | An option that anyone can add to a shortcut isn't an agreement. The question on the PC is |
| `App/Agent.cs:38, 196`; `App/StrokeFile.cs`, `StrokeLine.cs`, `StrokeLog.cs` | The file of lost strokes | **Stays** | The event log does this for the release, with fewer details |
| `App/MadeUpPictures.cs` (with `MirrorOption`) | Made-up pictures, and the options' names | **Stays** | Only for tests |
| `Core/Delay/`: `MirrorTimings.cs`, `MirrorSkip.cs`, `PictureFacts.cs`, `TileFigures.cs`, `SentFigures.cs`; `Core/Pictures/PictureTiles.cs` | Timing each picture, and what its figures say | **Stays,** with what uses it: the `*.Measuring.cs` files of `ScreenCapture`, `Mirroring`, `PictureWriter`, `ScreenPictures` and `SessionServer` (`MirrorMeasuring`) | Measuring is for us. The code that moves named these types, so step 14 cut these ties first, but for `MirrorSocket.cs`: `Mirroring.cs` (`MayMakePicture` says why not, as a `MirrorSkip`), `SessionServer.Mirroring.cs`; `IPictureSource.cs`, `ScreenCapture.cs` and `ScreenPictures.cs` (`PictureFacts`); `PictureShrinker.cs` and `ChangedTiles.cs` (the counting) |
| `Platform/Capture/DesktopRect.cs` (with `DesktopMove`), `ScreenCapture.Changes.cs`, and the two calls in `IDesktopFrames.cs` and `DuplicatedMonitor.cs` that list what changed | Which parts of a picture to read ([ADR 0023](adr/0023-pictures-in-tiles.md), step 1) | **Moves,** in step 14, without the figures (decided on 2026-12-29; first sorted under measuring) | A fast picture is a main goal, and what a development build measures must hold for a release. It reads the places of changes and no content. They are cleared before the read returns, never logged or saved, and what goes out is only the tiles. A failure, or a list that is empty, cut short, too long, negative, overflowing or outside the monitor, means that the whole area is read |
| `Network/PenRequests.cs`; `Network/MirrorSocket.cs` | `/mirror` and its connection | **Moved in step 16.** Its measuring stays behind, in `MirrorSocket.Measuring.cs` | "The second path" in part 1 |
| `Session/Sessions/`: `BackdropNeed`, `IPictureSource`, `MirrorAgreement`, `Mirroring`, `MirrorQuestion`, `MirrorState`, `PictureBuffers`, `PictureLoss`, `SessionServer.Mirroring`; added later: `PictureWriter` | Agreement, limits, ends, keys | **Moves,** in step 14 | Mirroring needs it |
| `Platform/Capture/`: `DuplicatedMonitor`, `FrameInfo`, `GraphicsDevice`, `IDesktopFrames`, `OutputPlace`, `ScreenCapture`; `Platform/MainMonitor.cs` | Reading the screen | **Moves,** in step 14 | Mirroring needs it |
| `Core/Pen/MirrorScope.cs`, `MonitorPlace.cs`; `Core/Pictures/PictureShrinker.cs`; `App/Backdrop.cs`, `PictureJpeg.cs`, `ScreenPictures.cs`; added later: `Core/Pictures/`: `ChangedTiles`, `PictureCanvas`, `TilePieces`, `ViewTiles`; `Core/Protocol/`: `PictureSizes`, `TilesCodec`; `App/WpfThread.cs` | What is shown, and making the pictures | **Moves,** in step 14 | Mirroring needs it |
| `App/MirrorQuestionPage`, `MirrorSign`, `SignFacts`, `SignWindow`, `MainWindow.Mirroring`, `WindowModel.Mirroring`; `App/WindowModel.Home.cs:69`, `WindowPage.cs:48`, `TrayIcon.cs:11, 36`, `App.xaml.cs:110`, `AgentWiring.cs:64`, `Agent.cs:10` | The question, the sign, the menu and their wiring | **Moved in step 15,** with the later `SignFile`, `SignMove`, `SignOpening`, `SignPlace` and `SignSize` | The question's sentence about the test page stays behind, because a release has no page |

**In the release although nobody uses it.** These have no `#if DEBUG`, so a release holds their code today:

| What | Sorted |
|---|---|
| `Network/PageFiles.cs`, and the part that serves files, `PageAnswers.cs` since step 7. Release builds before it hold the name `PageFiles` and the text `/index.html` | **Development only since step 7,** and the guard looks for it. A folder named `page` beside the program then does nothing |
| `Session/Pairing/PairingLink.cs`, the code as a web address | **Development only since step 9,** and the guard looks for it |
| The delay table: `App/DelayModel.cs`, `DelayFiles.cs`, `DelayNotes.cs`, `DelayRow.cs`, `DelayCells.cs`, `DelayTable.xaml` and `MeasurementsPage.xaml` with their `.cs`. In a release nothing makes the model (`Agent.cs:117`) | **Becomes development only.** `Core/Delay/DelayStats.cs` stays: the pen's code takes it as "none" |
| "The page for your iPad is missing" (`App/ProblemTexts.cs`) | **Gone since 2026-12-29.** Both builds say "one of its files is missing or damaged", because a DLL can stop the listener of either. The number in the event log stays, so that older logs can be read |
| Mirroring's message formats: `Session/Envelope/PictureChannel.cs`, `Core/Protocol/PictureCodec.cs`, `MirrorOffer` in `Core/Protocol/Message.cs` | **Stays, and is used** from step 16 on. An offer that reaches the PC is dropped (`spec-v0.md` §5, "Mirroring"): only the PC makes one |

**Memory in crash reports.** The flag was made for pictures, so it is only in development builds. **A release gets it too,** because its memory
holds the keys of paired iPads and, for 2 minutes, the code's secret. When a .NET error ends Umbrapen, it already ends itself before Windows
makes a report; a fault in native code bypasses that (threat 13), and libsodium and the pen's calls are native. The price is that a report without
memory says less about a crash, and we use none today. **If Windows refuses the flag, there is no mirroring and the pen works,** in a release as in a development build: that is
ADR 0016's rule ("Built so far", "Memory"), and pictures of the screen weigh more than the keys. The window says so. How much of .NET's memory the flag covers is `[NEEDS VERIFICATION]`.

### Mirroring: in the first release, after the pen

**Decided by the maintainer on 2026-12-25: the first release shows the PC's screen on the iPad.** This plan had recommended the second one. What spoke for that is still true, so it
becomes work before the release: mirroring turns the pen into nearly full control, by sight ([ADR 0016](adr/0016-live-mirroring.md)), and rows 31 to 37 of the
[threat model](threat-model.md) have steps by hand without an answer.

**The order.** The pen's part (steps 1 to 13) is finished and reviewed while the guard still forbids mirroring in a release. Then mirroring joins (steps 14 to 21) with its own security
review. **Nothing goes to anyone else before both are done.** If mirroring takes long, the pen's part waits for it, unless the maintainer decides otherwise.

**How it starts in a release.** With "Show my screen on it" in the window, or from the tray menu, while an iPad is connected. The question comes each time, and only the person at the PC can say yes directly, with the
mouse or the keyboard: not the pen, not a message of the iPad, not a start option, and not a saved setting. **Not covered,** as ADR 0016 says: a program that the pen started earlier can click the button. A development build keeps its
start option, because its Safari page can be altered (threat 32).

**One call turns it on, in one place.** Before step 15 the sign, the pen's reach and the source of the pictures were handed over inside `Agent.cs`, which no test may start (`scripts/guards/check_capture.py`), and a call without a sign is allowed
and means "don't wait for one" (`SessionServer.EnableMirroring`). A slip there would have passed every test. **So since step 15** `AgentWiring.TurnOnMirroring` makes the call in both kinds of build, with a test that the sign,
the reach and the report of a loss are set, and `AgentWiring.OfferTheScreen` alone makes the pictures. `Agent` hands it the call that opens the real monitor, so no test gets that by calling the wiring. Nothing else may call `EnableMirroring`.

**Since step 16 a yes in a release shows the screen.** What opens the monitor is made in one place, by a connection at `/mirror` whose first packet opened with the offer's key (`MirrorSocket.Open`). A yes that no iPad follows still captures nothing:
the sign goes after 10 s, when the offer ends, the window comes back into captures, and the pen goes on. In those 10 s the sign says that the iPad sees the screen, which is more than is true, and no words say why it went.

**What keeps its rules, unchanged:**

- **Protected content:** the pictures go on, and Windows leaves out what it protects.
- **The sign:** shown first, without it nothing is offered, and when it is gone the pictures end. It is in no capture.
- **The pairing code and "Allow":** "Add iPad" ends the pictures before a code exists, and mirroring can't start while a code works or a pairing is open.
- **The questions on the PC:** two seconds to read, no click within 2 s of the pen, no answer in a minute is a no.
- **The ends, one monitor only, and the limits,** but for the time after a pause (decision 7), and no start without the shortcut Ctrl+Alt+P.

**One rule couldn't be copied as it was: when Umbrapen's own window is kept out of captures.** With the start option it was missing from every screenshot and screen share for the whole run, until step 15. A release always offers mirroring, so its window would always be missing, and by the maintainer's decision of 2026-12-23 it was, without the
option, kept out only while a code or "Allow" shows. **Decided on 2026-12-25 in its place:** in a release it is kept out from just before the mirroring question until mirroring is over, also while
paused or away, besides the code and "Allow". Otherwise the iPad would see Umbrapen's own buttons, and only the timing would keep a code out of the pictures. If Windows refuses, mirroring doesn't start, as now. Windows is asked before the question, and once more when the yes counts.

**One class, `CaptureRule`, owns both reasons,** since step 15 in both kinds of build: two rules in one class would be one too many. Before that it let the window back in half a second after a code closed, and knew nothing of mirroring. A question opened in that half second could have been let back into the pictures.
So the window comes back only when neither reason holds, and a test does just that: a code closes, and the question opens at once.

**What ADR 0016 still demands before other people get it:**

| What | Where it stands | Step |
|---|---|---|
| The steps by hand with the real screen: every end, the pause, lost connections, an administrator prompt, a change of resolution, **and that Umbrapen's window isn't in the picture,** for which nothing else is proof | **Done in part on 2026-12-30,** with a release and the app ([what came out](#what-step-20-showed)). Locking the PC isn't asked for any more. The pause and the rest followed on 2027-01-01, with a development build | 20, with the app |
| The two limits: opening a picture takes at most 4 ms (median), and the pen's network time (p95) rises by at most 5 ms | **Both met on 2026-12-30, near the router** ([the figures](#what-was-measured)): 0.20 ms, and the pen's time didn't rise. **On weak Wi-Fi the pen's figure isn't measured** | 20 |
| At most 100 ms from the PC's light to the iPad's, on film | **Missed on 2026-12-30 for changes of the whole screen:** typically about 117 ms ([the figures](#what-was-measured)). The maintainer accepted that for the first release on that day. Small changes weren't filmed | 20 |
| **Lower picture quality on weak Wi-Fi,** which the maintainer chose on 2026-12-22 | **Open, and not built** (ADR 0016, step 7). The release may go out without it, unless the pen's network time (p95) on weak Wi-Fi rises by over 5 ms (decision 8). **Near the router it isn't needed:** the pen's time didn't rise there on 2026-12-30 ([the figures](#what-was-measured)). Weak Wi-Fi won't be measured before the first release (decided on that day) | Built if testers report a slow pen |
| A test that no file, log or error holds a known test picture (threat 35) | **Built on 2026-12-29,** in both kinds of build (`NoPictureLeftTests`, `NobodyWritesPicturesTests`, `CrashProcessTests`). It can't look at Windows' own crash reports, nor at the page file | 18 |
| A help text: an interview may forbid a second screen, and people in a call don't see the sign | **Written on 2026-12-29:** [showing your PC's screen](showing-your-screen.md). The maintainer approved the words on that day. **Open: linking it.** So far nothing links to it, neither the program nor the website. The names of the app's buttons in it need a look at the app | 18 |
| Whether Windows' crash reports leave out the memory of .NET, of the encoder and of Direct3D too (ADR 0016, "Memory and disk") | Not verified. Windows takes the setting, and mirroring stays off without it | Open |
| A click of the pen at the place of the sign, and whether the sign is really missing from the pictures (ADR 0016, "Chosen") | **Tried on 2026-12-30:** the sign is missing from the pictures, and the pen reaches "Stop". The small sign needed two taps; fixed since, and the fix isn't tried on an iPad | 20 |
| Which causes end the capture and how soon: a lock, an administrator prompt, a change of mode, a full-screen program (ADR 0016, "Capture") | An administrator prompt and another resolution end it (2026-12-30). A full-screen program isn't tried, and a lock won't be. Every one ends mirroring, so this is about comfort, not safety | 20 |
| The sign with the Magnifier, which people need to see, and with Remote Desktop: it may be missing there | **The Magnifier doesn't hide it** (2026-12-30): it shows when the enlarged part contains it. So the decision that was open here isn't needed. Only that one way of using the Magnifier was tried, and Remote Desktop wasn't | 20 |
| A PC with two graphics cards, where the capture may fail | Not tried. It ends with a message and the pen goes on | Testers |
| An altered iPad that is paired shows, drops and returns about once a second for as long as the yes holds (row 36 of the threat model) | **Known, and no cap now,** because an ordinary bad Wi-Fi would hit it. About 24 to 56 MB of buffers are made anew each time, by the code. **Not measured:** the program's memory, and whether the pen and Windows stay quick meanwhile. The attack test or a measurement of its own should look at it | 21, or a measurement |
| How long mirroring may go on | Decided again on 2026-12-25: it ends 10 minutes after the pause, not 60 (decision 7). **Built on 2026-12-29** | 15 |
| The iPad wipes the picture when the app is hidden, paused or cut off | The app's own step 14 ([plan](native-app-plan.md)) | 20 |
| Remote control | Doesn't exist, so "never both" isn't touched | — |

## 4. How a release proves what it holds

**The development build is always the control:** what the search must find there and not in the release.

1. **Forbidden marks.** `scripts/guards/check_release.py` does this, and `scripts/check.sh` runs it for the release build (line 220) and for the package (line 310). Of mirroring it forbids what the list below keeps out for good. Since step 16 `/mirror` and `MirrorSocket` are allowed in the network's DLL only, and must be there. It passes over three exact texts that only look like a mark: WPF's addresses of the question's and the sign's pages, and `MirrorSignal`, a message's name.
   New marks: the type names `PageFiles` and `PairingLink`, `index.html`, `text/html`, the delay table's types. **Until step 14 every mark of mirroring stayed forbidden;** steps 14 to 16 each allowed only what they moved. Now
   these are still forbidden: `--mirror-test`, `--mirror-screen`, `MirrorOption`, `MadeUpPictures`, `MirrorTimings`, `MirrorStage`, `MirrorSkip`, `PictureFacts`, `TileFigures`, `SentFigures`, `SentPicture`, `PictureTiles`, and everything of the file of lost strokes. A list of
   forbidden names misses what nobody thought of, so also:
2. **The only allowed paths and options. Not built yet:** the guard looks for the names of check 1, and the tests of check 7 send made-up paths. As planned, the guard reads the texts of **every** `Umbrapen*.dll`. It reads .NET's own list of texts in the
   file; a search through the raw bytes finds noise that looks like paths, as a try on two release builds showed. Texts that begin with `/`: `/pen` and `/mirror`, each only in the network's DLL, and
   those that WPF makes, `/Umbrapen;component/…`. Texts that begin with `--`: `--after-problem` and `--after-problem-pen-down`, which start the message
   after a crash (`agent/src/App/AfterProblem.cs:11-12`). The development build must show `/index.html` and the start options too.
3. **No other way to switch something on.** No `Umbrapen*.dll` of a release calls for the command line in a second place or for an environment
   variable. `GetCommandLineArgs` is only in `Agent.cs:69`, inside `#if DEBUG`, and a search for `GetEnvironmentVariable` in `agent/src` finds
   nothing. Since step 15 `NobodyCapturesTests` checks both in the code of a release's DLLs. `Program.cs` still hands its arguments to `AfterProblem`, as check 2 says.
4. **No path of the PC that built it.** Before step 1, all six `Umbrapen*.dll` of a release build held one: where the `.pdb` lay. Under a user's folder that
   publishes an account name, which rule 5 of `AGENTS.md` forbids. The compiler [writes it there itself][dotnet] and can write another text
   instead (step 1). A release build now makes no `.pdb` at all, and the guard refuses one.
5. **The only allowed files.** A list of every file in the package. An extra one fails: a page, a script, a `.pdb`.
6. **Each DLL says "Release".** .NET writes the build's name into the file; the existing release builds have it. This is weak alone: a release built with
   the `DEBUG` symbol still says "Release". Marks 1 to 3 catch that one.
7. **It is asked.** The tests of the listener and of the window run on the release's code too, since step 9, and those of `Core` and `Session`
   since step 14 (`release_tests` in `scripts/check.sh`). They send every path that the development build knows, and a few hundred made-up ones: all get 404. **Only `Day.Tests` doesn't compile as a release:** it makes the window's model with the delay table, which a release doesn't have. **Not built yet: the guard compares.** The
   DLLs that were tested and those in the package have the same SHA-256. Whether two builds of one commit come out equal is
   `[NEEDS VERIFICATION: step 10]`; if not, the tests run on the package's own DLLs.
8. **The .NET inside is the tested one.** The package names [one exact version][dotnet], and the guard compares it with the version that the tests
   ran on. Another one fails. **Built on 2026-12-27, without the package around it:** `bash scripts/check.sh package` and
   `scripts/guards/check_self_contained.py`. It takes the newest .NET 10 on the PC for the tested one. **That is an assumption:** the tests run on that one when they run here, but the guard
   doesn't see whether they did. So step 10 must ask for the recorded full check of the same tree (`scripts/check.sh full`) before it makes a package.
9. **What must be there with mirroring (from step 15 on).** A release that can start it must also hold the question, the sign, the look at the sign, the crash-report flag and the call that keeps windows out of
   captures. One missing fails, and so does a missing button, tray entry or call of `EnableMirroring`. The names `EnableMirroring`, `AskToMirror` and `AnswerMirroring` are only in the DLL that defines them and in the program's. Each other part that joined is only in the DLLs that the guard's table names (`ONLY_IN`), and the development build must have it there too.
   **`NobodyCapturesTests` looks into the code of all our DLLs,** because a second place or a helper with a new name would pass the guard: only `Agent` hands on what opens the real monitor, only `AgentWiring.OfferTheScreen` makes `ScreenPictures`, only `AgentWiring.TurnOnMirroring` calls `EnableMirroring`, only what reads the screen names `GraphicsDevice`, only `PenRequests.AnswerAsync` hands on what makes a source, and only `MirrorSocket.Open` makes one. It doesn't see a call by reflection, or one by a place in a table that doesn't go through `GraphicsDevice`.
10. **One way to capture (from step 14 on).** `DuplicateOutput` and `AcquireNextFrame` are only in `Umbrapen.Platform.dll`. **The other ways are forbidden in every `Umbrapen*.dll`, always:** `CopyFromScreen`, `BitBlt`, `PrintWindow` and
    `GraphicsCapture`, the list of `check_capture.py`. `agent/src` has none today, while the same search finds `DuplicateOutput`. Because the development build has none either, the control is a made-up DLL that holds each.
    **Built on 2026-12-29, with more:** the other copies of GDI, `GetPixel`, `DuplicateOutput1` and the GUID of its interface, Direct3D 9's
    `GetFrontBufferData`, live thumbnails, the Magnifier, `GetDisplaySurfaceData`, `D3DKMTOutputDupl*`, `Windows.Media.Capture`, Windows Desktop
    Sharing (`RDPSRAPI`) and `DwmGetDxSharedSurface` (`OTHER_CAPTURES`, each with the header that has its name). The last is in no header of the
    SDK `[NEEDS VERIFICATION: that it exists, and what it gives]`, and so is a class `ScreenCapture` in `Windows.Media.Capture` `[NEEDS VERIFICATION]`, whose whole namespace is refused.
    **Not found by a name:** a GUID written as numbers, an import by its number, the message `WM_PRINT`, and Print Screen with the clipboard. **It finds names, not calls:** one made by
    its place in an interface's table, as our own are, shows only by a name or a GUID. So the GUID that `DuplicateOutput` needs is in one DLL too.

**A name in a file proves that something is there, not that it is used or connected correctly.** The connection is tested in `AgentWiring` (part 3). And the behaviour is tested on the DLLs of check 7: `/mirror` answers the same bytes as a made-up path when no offer waits,
when it is taken and after every end; no message brings an offer; without a yes, a drawn sign, the flag or the shortcut there is none; each end cuts the
connection. **The tests use made-up pictures from the test program itself,** never the real screen (`scripts/guards/check_capture.py`), so the release needs none inside.

**What the list of texts in check 2 doesn't see:** a path written as `"…"u8` or built from single characters. `agent/src` has none today; check 7 would still
find one that answers, if it is asked for.

**The guard runs on the very package that is uploaded,** as rule F6 of the own-network check asks, not on a build folder that
looks like it. That guard also refuses the test package's switch and identity (built on 2026-12-28).

**The test package isn't the uploaded one.** The attack test needs switch F6, which the uploaded package must not have. So the guard compares the two, file by
file. Only the manifest, the signature and the one DLL with the switch may differ, and that DLL's only new texts are the switch's mark and the test identity. **Not built:** it belongs to step 21, because the test package is
a development build until then.

### Trying a release on the maintainer's PC

Possible as soon as step 9 below is done, long before the Store: the script's narrow firewall rule is enough for one's own PC.
The app's core reads both codes, so no new kind of app is needed.

1. Quit the usual Umbrapen. Only one can run, and both use the same list of iPads and settings, so rename the folder first, as in the
   [package test](store-package-test.md#get-ready).
2. Build the release and run the guard on it (the command is in `agent/README.md`, "Trying a release"). Allow this program's path with `scripts/firewall-allow.ps1`.
3. **Before the first real code: the Camera app,** once, on a made-up one (`agent/README.md` says how to draw it). Write down what it offers. Nothing stops here, whatever it is.
4. "Add iPad", scan in the app, "Allow", draw. Pause and resume. Quit and start again: nothing connects until "Connect iPad" is
   clicked, and then the iPad comes back without a code.
5. On another device, open `http://`, the PC's address and `:47810/` in a browser while the code shows. **An empty page or the browser's own error is right;** any
   word or picture from Umbrapen is wrong.
6. The event log and "Report a problem" show nothing about measuring, and before step 15 nothing about mirroring. Started with `--mirror-test`, `--mirror-screen` or
   `--log-lost-strokes` it behaves as without. (`--after-problem` does do something: it shows the message after a crash.)
7. **After the steps in `agent/README.md`, "Trying a release":** remove the iPad and quit. Take the rule away with `scripts/firewall-remove.ps1`, delete the folder that the release made, and give the
   renamed one its name back. The usual Umbrapen then needs its own rule again, and **the iPad must be paired with it again,** because the app
   remembers one PC only (ADR 0019).

**The second try, with mirroring (step 20), shows your real screen:** a release has no made-up pictures. So first close everything but an empty drawing, as in `agent/README.md`, "The first capture of the
real screen", and say yes to it on that day (ADR 0016, step 4). Then that list, with the app in place of the page.

#### What step 20 showed

Tried by the maintainer on 2026-12-30, with a release build of `9ee788b` and the app's Build 11:

| Tried | What came out |
|---|---|
| Pairing and a new start | Paired with a code. After a new start nothing was open for over a minute, and the iPad didn't connect. After "Connect iPad" it connected by itself, without a code |
| The question and the picture | "Show my screen" was grey until the end of the warning. The picture came, and drawing was smooth. Dragging to the edges: nothing odd was reported |
| Umbrapen's window and the sign | Neither was on the iPad |
| Fast scrolling of dark text | Sharp after it stopped |
| "Stop" in the sign | One click of the mouse stopped the picture. **With the Pencil it took two taps** on the small sign at the top right. Fixed since ([why](adr/0016-live-mirroring.md#chosen)). **Tried later that day,** on main `0da1960` with the same Build 11: one tap of the Pencil on "Stop" stopped the picture |
| The Magnifier | It doesn't hide the sign, which shows when the enlarged part contains it |
| An administrator prompt | The picture went away and didn't come back by itself |
| Another resolution | The picture ended, and the window asked for a restart before showing the screen again. With the first resolution back it worked without one. Fixed since ([why](adr/0014-tools-on-the-ipad.md#the-view-any-part-of-the-screen)). **Tried later that day,** on main `0da1960` with the same Build 11: after another resolution the pen drew in the right place and the screen was shown again, without a restart. It was logged as "monitor changed" (46) |
| "Add iPad" | The picture was gone before the code showed |
| Ctrl+Alt+P | Picture and pen stopped at once. Pressed again, only the pen came back |
| The iPad's Wi-Fi off and on | Connected again after 11 s, and the picture came back without a question |

**Not tried, and never to be asked for: locking the PC.** Automatic tests show only how Umbrapen reacts to a made-up lock. How Windows
behaves at a real one stays unverified: what an injected pen does on the lock screen, how fast the message comes, and whether a picture
still goes out just before the end. The maintainer accepts that risk ([threat 30](threat-model.md)).

The administrator prompt is a related case, because it also shows Windows' secure desktop, but no proof for the lock: the event log had
"Windows took the picture away" and "pen off: locked" in the same second, and the pen was back 5 s later.

**Tried on 2027-01-01,** on main `0da1960`, a development build, with the app's Build 11:

| Tried | What came out |
|---|---|
| 10 minutes without a touch | The iPad was dark and said that it is paused. The sign said "Picture paused" |
| 10 minutes more | The sign was gone, and a tap on the iPad brought nothing back. The event log: started 19:09:57Z, "nobody touched the iPad for a long time" (49) at 19:29:57Z |
| A full-screen video | Fine, as the steps describe it: the sign on top of the video, the video on the iPad, the pen, and still shown after Esc. The event log has no end |
| The iPad's app switcher, and unlocking the iPad | No screen of the PC in the small preview, and no old picture after unlocking |
| **The PC's monitor turned off by Windows' power settings** (not planned) | The picture ended, and the event log said "Windows took the picture away" (53). It had to be allowed again. Seen once, while the picture was running. Not tried during a pause or while the iPad is away |
| The Camera app on a made-up code of a release | It offers "Search the web" with the whole code. That is the accepted risk of ADR 0020, "The code" |

**Not tried in these rounds, so still open:** Remote Desktop, the browser on another device while the code shows, "Report a problem" and crash reports.

#### What was measured

By the maintainer on 2026-12-30, with a development build of main `0da1960` and the app's Build 11, on home Wi-Fi close to the router:

| Measured | Without the picture | With the picture, zoomed out | The limit |
|---|---|---|---|
| The pen's network time, p50 / p95 | 4.1 / 6.7 ms | 3.6 / 5.9 ms, one outlier of 62 ms | p95 rises by at most 5 ms: **met,** it didn't rise |
| Pencil to Windows, p95 | 27.3 ms | 26.6 ms | None |
| Points | 7,009 | 20,009 | — |
| Opening a picture on the iPad, p50 / p95 | — | 0.20 / 1.95 ms, over all 79 minutes with the drawing screen open | 4 ms, median: **met** |
| Pictures a second while moving | — | 51 | None |
| Tiles answered, p50 / p95 | — | 17.7 / 29.4 ms | None |

**On film: the goal of 100 ms is missed when the whole screen changes.** 16 presses of Tab in Krita, each of which changed the whole screen: from the
first change on the PC to the first on the iPad typically about 117 ms, from 75 to about 185, and 6 of the 16 within 100. The film had 120 pictures a second;
its speed was worked out from the sound, which ends below 6 kHz. **The maintainer accepted this for the first release on 2026-12-30.**

**What follows:** near the router, lower picture quality isn't needed. **The maintainer decided on the same day not to
measure far from the router.** So nobody knows whether the picture slows the pen on weak Wi-Fi. If testers report that, it is measured and lower
quality is built.

**Not measured:** far from the router, and on film small changes such as strokes.

**For later:** the biggest known part on the iPad is the way from a picture's arrival to the display, p50 / p95 37.9 / 60.4 ms. Decoding, with the wait for the
app, takes 21.0 ms (p50).

Without an iPad, and in the automatic check: the core's test program reads a release code, pairs with the real listener and
draws a stroke (`agent/tests/Network.Tests/SwiftCore`). It carries packets, not Apple's WebSocket, so only step 4 above tests that.

## 5. The order with the other parts

| # | Part | Waits for |
|---|---|---|
| 1 | Steps 1 to 6 below | Nothing. None changes when the port opens; only 2b touches the listener's code, in `PageSocket.cs` |
| 2 | [Own-network check](own-network-check.md), its steps 0 to 7, on the development listener | Its own plan. It changes `PageListener.cs`, so step 7 below comes after its step 2, or the two collide |
| 3 | **The pen's release path:** steps 7 to 11 below, the review of ADR 0018 (8b) included | The accept of the own-network check |
| 4 | **The pen's path is finished:** the maintainer tries it on their own PC (step 12), and part A of the attack test runs on it (step 13) | 3 |
| 5 | **Mirroring joins:** steps 14 to 19 below, with a security review of its own | 4 |
| 6 | The maintainer tries mirroring with the app, by the list (step 20) | 5, and step 14 of the [app's plan](native-app-plan.md) |
| 7 | A test package for the Store with the **whole release** in it, part A of the attack test **again,** and since 2026-12-30 one short test by hand in place of part B (step 21). **Both passed,** on 2026-12-29 and 2026-12-30 | 2 and 6 |
| 8 | The maintainer's yes, and the wider firewall rule for the Store's signature (ADR 0012, condition 6). **Yes on 2026-12-30, built and reviewed for security on that day, with nothing critical or important** ([step 9 there](own-network-check.md#the-plan)). A package with the real Store signature is first seen in 9 | 7 |
| 9 | The Store with a private audience, then testers | 8, the fuzzer's long run (ADR 0011, condition 3), and step 18 of the app's plan |

**Nobody else gets a release before row 8,** not even one with the pen alone. The test by hand needs the maintainer, so it runs once on the whole release and not already in row 4.

**Part B was cut short on 2026-12-30, by the maintainer, for the first release only.** Kept: [one short test with the
iPad](own-network-check.md#the-attack-tests-package), a public network and an update from version 1 to version 2. It passed on that day. Dropped, with the risk accepted: the floods from a
second device, the attempt from another network, a VPN, switching to another network, cable and Wi-Fi together, and the request from WSL or on the wrong
adapter. Part B hasn't passed: [what stays unproven](own-network-check.md#left-out-and-what-stays-unproven). It is looked at again if testers report trouble or the listener changes.

**Because the two listeners are one piece of code** with the page left out, the own-network check is in both by construction. The
second round of the attack test still runs: a build is judged by what it does.

**What changes in the attack test:**

- **A flood from the same network.** Until now every flood came from outside and was refused at the accept. The likelier attacker is on the same Wi-Fi
  and reaches Kestrel. Two floods of 60 s: one asks for a page that isn't there, again and again; one opens `/pen` and closes it at once. The limits are the same:
  a new iPad gets in within 5 s, and one that is drawing keeps 99 of 100 frames at most 100 ms late (in part A every frame, since 2026-12-29). It is in part A of the
  [own-network check](own-network-check.md#the-attack-test); its place in part B was dropped on 2026-12-30. **After a miss nobody else gets the release** until a limit on new connections per address is built
  and passes. A device that claims many addresses, or the PC's own, can still get in the way: no limit here stops that. **Part A ran on a release on
  2026-12-29, and nothing was missed.** It got two more floods, by a stranger who wants every place. From one address no new iPad notices. From three, and as measured later from two, a new iPad
  is kept out while it goes on, mostly, and the open session isn't touched ([the figures](own-network-check.md#a-stranger-who-wants-every-place)). That is
  known and not prevented (`spec-v0.md` §6, "Still open"). **The maintainer accepted it on 2026-12-29 for the first release, for `/pen`, with two or more addresses:** neither a limit
  on new connections nor places kept for paired iPads is built, and it is looked at again if it happens to anybody.
- **Three more rows since 2026-12-29:** nobody new begins a session while a look at the network takes over 5 s (step 9), and the port closes at "Stop
  waiting" and after the 10 minutes, each while a stranger holds places. They run the product's own `Connection.cs`.
- **Its control can't ask for the page any more** in a release. "It works" is a WebSocket on `/pen` that opens, and a pairing.
- **Should part B, step 3 (dropped on 2026-12-30) ever be done, any answer counts as "it got through", a 404 too.** A closed connection alone proves nothing, because one too many is closed as well. So the
  count of refused senders decides.

**What it gains for `/mirror`** (step 21). **Part A passed on 2026-12-29, on a release of main commit `5cf2e31c`**
([the round](own-network-check.md#the-round-with-mirror)). It counts, because the security review of mirroring as a whole (step 19) had found no hole in the program before,
unless a later review changes the listener or `/mirror`. Two addresses or more can keep the pictures away after a drop for as long as the attack goes on; the pen is held
meanwhile, but only for up to a minute. Then mirroring is over, the pen free although the attack goes on, and a new yes is needed; right after the attack a second yes may be needed. **The maintainer accepted this on 2026-12-29, with the round's figures, for the first release only:** whoever does it sees and controls nothing.
An iPad that loses both connections falls, for the pen, under the limit accepted for `/pen`. A place kept free for the iPad's own address is a possible later remedy, not decided. **Two addresses are enough,** also on `/pen` (measured on 2026-12-29), and both limits are accepted for two or more. **Not accepted:** a
picture that others see, a late pen frame of an iPad that is connected, or a lock-out that goes on after the attack. **The review's question, an altered iPad that shows a picture, drops and returns about once a second after one yes, is
answered too:** in a minute the PC's memory didn't grow, and no frame that reached the pen was late. Part A uses made-up pictures from the test program. The short test by hand shows no screen.

| Who | Sends | Must happen |
|---|---|---|
| The iPad (control) | Takes an offer after a yes | It gets pictures. Otherwise no refusal below proves anything |
| A stranger | `/mirror`, with nothing offered, while an offer waits, and while pictures run | The same 404 as for a made-up path, each time. The iPad still gets its pictures |
| A stranger with the iPad's address, while an offer waits (part A) | `/mirror`, then a made-up first packet | Closed without a picture. The offer stays good for the iPad |
| A paired iPad without an offer, and a second paired one while the first gets pictures | `/mirror`, and every message of the protocol | 404, no picture, and no question on the PC |
| A stranger on the iPad's own network | A flood of 60 s on `/pen` **and** `/mirror` at once, while pictures run | The limits for the pen as above. The pictures' connection stays: if it breaks, the pen is held, so that counts as a miss |
| The same flood while the iPad has to come back after a drop | | Within the minute the picture is back, or mirroring ends and the pen is free. It never starts by itself later |
| An iPad that is left alone while pictures run | Nothing for 20 minutes, then a touch | The pictures stop after 10 minutes. The touch brings nothing back, and `/mirror` answers 404 |
| An iPad that is removed while pictures run | Goes on sending on both connections, then connects again | The pictures' connection is cut at once, the pen's right after its goodbye (step 2b). At most 2 pictures that were on their way still arrive. Neither path gives it anything more, and it holds no place that a stranger couldn't |

## 6. Steps

Tests first; each new test is seen to fail once. "Review" is the `security-reviewer` agent, before the commit.

| # | Step | Files | Tests to write first | Review |
|---|---|---|---|---|
| 1 | **No path of the building PC in a release.** The compiler writes a neutral one, with its `PathMap` option. **Built on 2026-12-26** | `agent/Directory.Build.props`; `check_release.py` | The guard first: it finds an absolute path in today's release and fails, and finds none after. The control: it still finds one in the development build, which stays as it is | Yes, for the guard |
| 2 | **Removing an iPad also deletes `devices.dat.unreadable`.** A list that couldn't be read is kept beside the new one, with its keys, encrypted (`agent/src/Platform/DeviceStore.cs:133-134`). A removed iPad's key can still be in it. The price: that old list can't be rescued afterwards. **Built on 2026-12-26** | `DeviceStore.cs`, `App/WindowModel.cs`; `docs/protocol/spec-v0.md:810`, which says that an unreadable file is kept | The old file is gone after a removal; the new list is saved first; without a removal it stays. When only the old file can't be deleted, the iPad is removed all the same, and the window says so in words of its own: "The iPad is removed, but an old copy of the list couldn't be deleted." | Yes |
| 2b | **Removing an iPad also closes its pen connections,** right after the goodbye went out, and after a second at the latest. Before, they stayed open and kept their places. **Built on 2026-12-26** | `Session/Sessions/IPeer.cs`, `SessionServer.cs`; `Network/PageSocket.cs`; `docs/protocol/spec-v0.md:671-672`, which says that a removed device can hold its 4 | Every connection that proved itself with that key is closed, an older one of the same iPad too; the goodbye still arrives; an iPad that doesn't read is cut all the same; another iPad's connection stays; the pen is lifted first | Yes |
| 3 | **The flag for crash reports in every build** (part 3). **Built on 2026-12-26** | `Platform/CrashReports.cs`, `App/Program.cs`, `Agent.cs`; `check_release.py`, which forbade `LeaveOutHeap` and now demands it | It is asked for before anything else in both builds; a refusal keeps mirroring off and lets the pen work | Yes |
| 4 | **The right words beside the code.** **Built on 2026-12-26.** "Point its Camera app at the code" was wrong for the app, and stood in `App/CodePage.xaml` twice. **Only that sentence changes:** "Open the Umbrapen app on your iPad, and scan this code inside the app." What follows it stays: "Don't let anyone else scan it, and stop sharing your screen first." The development build adds: "For the test page, use the Camera app." `#if` doesn't work in XAML, so the code behind the page chooses the sentence | `CodePage.xaml`, `CodePage.xaml.cs` | Both places say the same; the warning still stands there; the words fit in the smallest window with large text; a release doesn't name the Camera app | No |
| 5 | **The release's code as text.** The PC can write it; no build shows it yet. **Built on 2026-12-28:** it hands the text out as bytes, only while the QR code is drawn, and erases them after. **What it can't erase:** the drawn image, which stays in memory until that memory is used again, also after the window let go of it, and QRCoder's working copies, the same `[NEEDS VERIFICATION]`. What is left for the window is in step 9 | New `agent/src/Session/Pairing/AppCode.cs` | Equal to each valid release code in `pairing-codes.json`; port 0 and an IPv6 address are refused; the bytes that hold the secret are cleared | Yes |
| 6 | **Take the delay table out of a release.** `#if` doesn't work in XAML, so the page and its button are added from code, as mirroring's page is. **Built on 2026-12-26** | `App/Delay*`, `App/MeasurementsPage*`, `MainWindow.xaml:24`, `HomePage.xaml:89` and `.cs:46`, `WindowModel*.cs`, `WindowPage.cs`, `Agent.cs`, `Umbrapen.App.csproj`; `check_release.py` | The guard's new marks fail on today's release and pass after. A missing control fails (`scripts/tests/test_guards.py`). The development build still shows the button and the table | Yes, for the guard |
| 7 | **Split the listener:** the port, the limits and `/pen` in one part, everything of the page in another that a release leaves out. New names, because it isn't the page's any more. No change in behaviour but one: **the accept refuses new connections when the last finished look of `Connection` is several seconds old,** because a look that waits for Windows ends nothing in time (finding 4 of the review of ADR 0018, 2026-12-26), with a test. **Built on 2026-12-29:** `PenListener`, `PenRequests` and `PenSocket` in every build, `PageAnswers` and `PageFiles` in development builds only. "Several seconds" is over 5 (`Connection.WatchedForUs`). It counts from the beginning of the look, so one that waited long for Windows doesn't count, and one that failed neither. After a sleep nobody gets in before the first look | `Network/PageListener.cs`, `PageRequests.cs`, `PageSocket.cs` (their names until this step), `PageFiles.cs`; `check_release.py`; the guard of rule S8 | The existing tests and the own-network check's. Their listener starts from a folder with a page (`agent/tests/Network.Tests/Listening.cs`), which a release won't have, so first that helper learns to start without one, and the page's own tests become development only | With 9 |
| 8 | **The release's answers:** one 404 for every refused request. **Built on 2026-12-29** for every listener without the page. Kestrel's own answers are listed in [`spec-v0.md`](protocol/spec-v0.md) §6, "Listener". New with it: the path is compared letter by letter as it was sent, in every build | The same | Each refusal in part 1 gives the same bytes but for the `Date`; a connection too many is closed without an answer; Kestrel's own answers are listed | With 9 |
| 8b | **The security review that [ADR 0018](adr/0018-waiting-for-a-paired-ipad.md) asks for itself,** of what is built of it (`App/Connection.Waiting.cs`, "back soon") and of what a release takes over. **Done on 2026-12-26:** the design is safe and nothing critical was found. The mistakes in the code (a double-click that opened the port again, an iPad that came just after a lock or a sleep and stayed, paired iPads taken for new ones) are mended with tests, the maintainer said yes to the eight open details, and the ADR is Accepted. **Left:** the look that ends a wait also waits for Windows (finding 4: since step 7 nobody new gets in meanwhile, but whoever connected just before stays). The words for a missing file (finding 5) came with step 9 | `docs/adr/0018-waiting-for-a-paired-ipad.md`, threats 38 and 39 | What it finds gets a test first | **Yes, this is one** |
| 9 | **The release listens and shows its code;** the web address leaves it; it doesn't wait at the start (decided). `HasListener` gets a name that says this, such as `WaitsAtStart`: under the old name somebody would "correct" it to true, and the port would open at every start. **Left by step 5, for a release:** the code is drawn inside `AppCode.Draw`, with QRCoder's `byte[]` overload. `PairingStart.Ready` and the model hold only the frozen image: no string, and no binding of the bytes. `QrSecret.Secret` is cleared in a `finally`, which nothing does today. If drawing throws, the code that `ShowPairingCode` made is ended. `Ready.ToString` still tells nothing, and `Page = Code` still comes before the image is shown. **Built on 2026-12-29, all of it,** and for both kinds of build alike but for the code's text, which in a development build is a string. **What stays in memory:** the image, its shapes and QRCoder's own working copies, as step 5 says. **Known, and left so:** the words for a missing file are for one that the listener needs. Without `QRCoder.dll` the code can't be drawn, and Umbrapen ends with the message after a crash; the code pairs nobody then. **Also known:** while Windows takes over 5 s for a look, nobody new gets in, and only the first page says so ("Not ready for your iPad"). Beside a code nothing does: those words follow rules of their own (`WindowModel.KeptOut.cs`). **Reviewed on 2026-12-29,** nothing critical or important, and the small findings mended. **Not tried by hand** (step 12) | `App/ConnectionParts.cs`, `Connection.cs`, `Connection.Waiting.cs`, `OpenPort.cs`, `ProblemTexts.cs`, `QrImage.cs`, `PairingStart.cs`, `WindowModel.cs`, `CodePage.xaml`; `Session/Pairing/PairingLink.cs`, `QrSecret.cs`; `scripts/check.sh` | The tests of the listener and of `Connection` in both kinds of build; `Only_a_development_build_has_a_listener` (`WaitingTests.Failures.cs:116`) becomes "only a development build waits at the start"; a release opens nothing at the start and opens on "Connect iPad"; its code holds no `:`, `/`, `.` or `@`; the core pairs with a release code and draws. The image is frozen, and read back it holds `AppCode`'s text; in a release `Ready` and the model have no text or bytes of the code; the secret's array is zero after drawing, also when that throws, and then the code no longer pairs; `Ready` prints only its name; the page is `Code` when the image arrives | **Yes, all of 7 to 9 together** |
| 10 | **The package, with one exact version of .NET inside, and its guard** (part 4). **Written on 2026-12-27:** the package and the guard on the finished file ([how to](../agent/packaging/release/README.md)). **Not to be uploaded yet:** `package store` refuses until a committed switch says that all six conditions of [ADR 0012](adr/0012-when-and-where-the-agent-listens.md) are met. They are since 2026-12-30, for the first release; the switch waits for the maintainer's yes to it, in a commit of its own with a security review. Since 2026-12-28 the guard refuses the mark and the identity of rule F6's test package. It compares each file with the release, and for the Store asks for the recorded full check of the same tree. **On a clean Windows (2026-12-30, [four runs in Windows Sandbox](../agent/packaging/sandbox/README.md#what-the-runs-showed)):** the test package installs, with its one firewall rule, starts without administrator rights, shows its window and keeps a made-up iPad's pairing through a crash. Uninstalling leaves no package, folder, rule, autostart or pairings. Windows' own report about the forced crash stays, and what it holds is unknown `[NEEDS VERIFICATION]`. Not shown there: an update from one version to the next, anything over the network, an iPad, and a click in the Start menu. The attack test's package showed these on the maintainer's PC on the same day (step 21). Not shown at all: the Store's own signature. **Left:** checks 2, 3, 6 and 7 of part 4. The tests run on a development build, so nothing shows yet that the packaged DLLs are tested ones. **Also left, before testers get a package:** the logos in all sizes and without a plate, which need a `resources.pri`, and the guard must learn to check that file | `agent/packaging/release/`, `check_package.py`, `msix_files.py`, `Umbrapen.App.csproj`, `check_release.py`, `check.sh` | Made-up packages, each with one thing wrong: another .NET than the tested one, a page, a `.pdb`, `/mirror` in another DLL than the network's, one single development DLL, a release built with the `DEBUG` symbol, an unknown start option, a DLL that wasn't the tested one, the test package's mark | Yes |
| 11 | **Notice a fix. It must exist before testers get a release:** the release brings its own .NET, and nothing in `check.sh package` notices that a newer one with a fix is out. A script compares what the last release holds with the newest: .NET, NSec with libsodium, QRCoder. It runs **once a week** and at each security notice, not only before a release. The maintainer owns it; an agent may run it and prepares the update. **The maintainer also subscribes** to [Microsoft's .NET announcements][dotnet], from written steps. **They come as all of `dotnet/announcements`, not only security:** the page names no way to get the security ones alone, but they have a label of their own. A serious fix starts the 7 days. **Written on 2026-12-28:** `scripts/dev/look_for_fixes.py` and [when a fix comes out](when-a-fix-comes-out.md). Its first real run, on the same day, read every list. The maintainer subscribed on 2027-01-01. **Left:** running it each week from the first upload on. Shipping a fix is tried with the first update of the Store's copy, before any tester has one (the maintainer, 2026-12-30) | `scripts/dev/look_for_fixes.py`; `DEPENDENCIES.md`; `docs/when-a-fix-comes-out.md` | An old version in a made-up release is reported; a list that can't be read is a failure, not "all fine" | Yes |
| 12 | The maintainer tries it, the pen alone (part 4) | — | — | — |
| 13 | Part A of the attack test on the pen's path (part 5). **Run on 2026-12-29 on a release,** with `bash scripts/dev/attack-test.sh`: every row passed, and each of nine protections that a copy lacked was noticed ([results](own-network-check.md#part-a-the-results)). Steps 7 to 9 had been reviewed before (two security reviews and a re-review on 2026-12-29, nothing critical or important), so for the pen's path this round counts for condition 5 of [ADR 0012](adr/0012-when-and-where-the-agent-listens.md). **Repeated with `/mirror`** on the same day (step 21); the short test by hand, in place of part B, passed on 2026-12-30. **Decided on 2026-12-29:** two or more addresses that keep a new iPad off `/pen` while the attack goes on are accepted for the first release (part 5). It isn't the packaged program, and runs on Linux | `agent/tests/Attack/` | Its controls, changed as above; the flood from the same network | Results are looked at |
| | **The pen's path is finished here. Mirroring begins** | | | |
| 14 | **Mirroring's inner parts join a release,** without a way to start them: agreement, limits, ends, capture, pictures. First the ties to `MirrorTimings` and the other types of measuring are cut (part 3), so that measuring stays behind. **Built on 2026-12-29.** Three things differ from what was written here. `ChangedTiles` joined, without its counting: the tiles need it. The calls that list what changed joined too, without their figures, so a release reads the same parts as a development build (part 3). And `MirrorSocket.cs` kept its ties until step 16, which moved it. **In a release `App.Tests` leaves out** only what it doesn't have: the delay table and the other measuring, made-up pictures, the start options, the question, the sign and the file of lost strokes. `WindowModelTests`, `.KeptOut` and `.Captures` among them, run in both kinds since step 9. **Left:** both `LostStrokeTests` (`Core` and `Session`) run in a development build alone, though a release's event log uses the watch that they test | The files of part 3 marked "step 14"; `check_release.py` | Their tests run in a release build too (`check.sh agent`: the same files of `Core.Tests`, `Session.Tests`, `Network.Tests` and `App.Tests`, built with `-c Release`); nothing in a release calls `EnableMirroring` (`NotTurnedOnTests` for the DLL that has it, the guard for all others); the guard still forbids the question, the sign and `/mirror`, and finds each other way to capture in a made-up DLL (checks 9 and 10) | Yes |
| 15 | **Built on 2026-12-29.** Two things to know: the window's rule for captures is the same in a development build now, and a yes that no iPad follows captures nothing and ends after 10 s (part 3). **It starts from the window and the tray menu,** by the question each time. The window is kept out of captures from the question to the end (part 3). A refused crash flag says "Mirroring is off" and the pen works. The one call to `EnableMirroring` moves into `AgentWiring`. **Mirroring ends 10 minutes after the pause, not 60, in every build,** and the question says "For 10 more minutes" in place of "for an hour" | `Session/Sessions/MirrorAgreement.cs` (`EndAfterPausedUs`); `docs/protocol/spec-v0.md:507` and `agent/README.md:272`, which say an hour and 70 minutes; `App/Agent.cs`, `AgentWiring.cs`, `CaptureRule.cs`, `MainWindow.Mirroring.cs`, `WindowModel.Mirroring.cs`, `MirrorQuestionPage.xaml`, `MirrorSign.xaml`, `TrayIcon.cs`, `App.xaml.cs`, `Umbrapen.App.csproj` | A touch just before the 10 minutes after the pause goes on, one just after them brings nothing back (`MirrorLimitsTests`); the method in `AgentWiring` sets the sign, the reach and the report of a loss, and is the only caller; a code closes and the question opens at once: the window stays out; the guard fails when a part of check 9 is missing; a release offers the button without any option, and no option changes anything; the window is out of captures before the question and until the end, paused and away included, and back in after it; a refusal keeps mirroring off; the question doesn't name a test page | Yes |
| 16 | **Built on 2026-12-29, and reviewed for security on that day (two reviews and a re-review). `/mirror` in the release's listener:** the one 404 without an offer, and only the address of the pen session gets further ("The second path" in part 1) | `Network/PenRequests.cs`, `MirrorSocket.cs`; `Session/Sessions/` for the address; `check_release.py`; `docs/protocol/spec-v0.md` §5, "Mirroring" | The same bytes as for a made-up path, without an offer, when it is taken and after each end; another address gets 404 while an offer waits, and the iPad still gets through; the address is that of the session's last valid packet, also after it changed; the guard allows `/mirror` in the network's DLL only | Yes |
| 17 | **Built on 2026-12-29. The core takes an offer from a release** and gets made-up pictures through `/mirror`. The core opens each packet and checks the picture's header and size; turning a JPEG into a picture on the screen is the app's own code, which step 20 tries | `agent/tests/Network.Tests/SwiftCore`; `scripts/check.sh` | The mirroring tests of the core and the agent, on the release's code (`check.sh swift`) | No |
| 18 | **What ADR 0016 still owes:** no known test picture in a file, log or error; two drops within 10 s; the help text; lower quality on weak Wi-Fi, only if the pen's network time (p95) there rises by over 5 ms. **Built on 2026-12-29:** the two tests, which found no fault in the program, and the help text. The maintainer approved its words on that day. **Open:** linking it; lower quality, which near the router isn't needed ([measured on 2026-12-30](#what-was-measured)) and otherwise waits for the measurement on weak Wi-Fi (part 3). Reviewed in step 19 | `agent/tests/App.Tests/Capture/NoPictureLeftTests.cs`, `NobodyWritesPicturesTests.cs`; `agent/tests/Network.Tests/MirrorSocketTests.Drops.cs`; [the help text](showing-your-screen.md) | They are the tests | Yes, for the tests about leaks |
| 19 | **The security review of mirroring in a release,** all of 14 to 18 together, with rows 31 to 37 of the threat model and rule 7a of the reviewer. **Done on 2026-12-29, on the local commit `7314a2a`, since squashed into the one that added this row's result: no hole in the program,** two important mistakes in the help text (what to do about a lost iPad) and some minor points, all corrected on that day; the sign says "Picture paused" since. One thing is known and not limited: a paired iPad that shows, drops and returns once a second (part 3, and row 36). **Still open before anybody else gets the program:** see [below](#open-before-anybody-else-gets-mirroring) | — | What it finds gets a test first | **Yes, this is one** |
| 20 | The maintainer tries mirroring with the app: the list of part 3 on a release, the figures and the film with a development build, which can be done any time before. **The list was done in part on 2026-12-30** ([what came out](#what-step-20-showed)), and so were the figures and the film ([the figures](#what-was-measured)): two limits met, and the 100 ms on film missed and accepted. Open: the pen's time on weak Wi-Fi | `agent/README.md`, whose steps are written for the Safari page and need the app's words first | — | A result that ADR 0016 calls a reason to stop, stops the release |
| 21 | The attack test on the whole release: part A with `/mirror`, and one short test by hand in place of part B (part 5, changed on 2026-12-30). **Part A done on 2026-12-29:** it has the rows about `/mirror` and six more breaks, and [the whole round](own-network-check.md#the-round-with-mirror) passed on main commit `5cf2e31c`, after the review of step 19. It runs again if a later review changes the listener or `/mirror`. **Decided on 2026-12-29:** for the first release only, two or more addresses may keep the pictures away after a drop for as long as the attack lasts, and the pen for up to one minute; then a new yes is needed, right after the attack perhaps a second one (part 5). **The [short test](own-network-check.md#the-attack-tests-package) passed on 2026-12-30** | `agent/tests/Attack/`; `agent/packaging/store-test/` | The controls of part 5 | Results are looked at |

The tests of `Core`, `Session`, `Network` and `App` pass as a release (2026-12-29), and `check.sh agent`, which is part of the full check, runs
them so, each with a number of tests that must run at least. The other test projects run in the development build alone.

### Open before anybody else gets mirroring

As of the review in step 19, compared with ADR 0016, 0020 and 0023. ADR 0020's condition 2, the three security reviews, is met,
and [the tiles](adr/0023-pictures-in-tiles.md) (step 4) were fine by hand on an iPad on 2026-12-29, with a development build.

- **Step 20, by hand:** most of it was fine on a release on 2026-12-30 ([what came out](#what-step-20-showed)). One tap of the pen on
  "Stop" worked on the same day, with the fix. The pause after 10 minutes and the end after 10 more, a full-screen video, and the app switcher and the locked iPad (ADR 0023, step 4) were fine on 2027-01-01, with a development build. Stopping from the
  iPad, removing it, quitting, and stopping while the Wi-Fi is gone aren't repeated on a release: the maintainer accepted that risk on 2026-12-30
  ([ADR 0020](adr/0020-what-a-release-listens-for.md#before-anyone-else-gets-a-release), condition 5). The maintainer is never asked to lock the PC; that risk is accepted, not tested.
- **Another resolution** asked for a restart of Umbrapen on 2026-12-30 before the screen could be shown again. Fixed since, and
  the fix worked by hand on the same day; the other steps are open ([`agent/README.md`](../agent/README.md), "Another screen ends it").
- **Step 21:** part A on the whole release with `/mirror` passed on 2026-12-29, and the short test by hand, in place of part B, on 2026-12-30. Nothing is left of it.
- **Crash reports:** whether Windows leaves the memory of .NET, the encoder and Direct3D out of them too (part 3).
- **The help text:** the maintainer approved its words and the pictures of the sign on 2026-12-29. Still open: linking it from the program and
  the website.
- **The other conditions of [ADR 0020](adr/0020-what-a-release-listens-for.md#before-anyone-else-gets-a-release):** the own-network check and ADR 0012's
  conditions 1 to 6 (met on 2026-12-30, for the first release), the fuzzer's long run (done on 2026-12-31), the Camera app tried on a made-up code (done on 2027-01-01), pairing and drawing with a release on the
  maintainer's PC (done on 2026-12-30), the weekly look for fixes with the notices (subscribed on 2027-01-01) and one trial of shipping one, and the exact version of .NET.

**Only the maintainer can:** subscribe to `dotnet/announcements` (done on 2027-01-01); say yes to showing their real screen, on the day (step 20); scan with the Camera app and the iPad; run the firewall script as administrator; the short attack test with the
iPad (done on 2026-12-30); everything at Apple and at Microsoft; the yes at the end.

## 7. What the maintainer decided

All on 2026-12-25. No question is open.

| # | Question | Decision |
|---|---|---|
| 1 | When does the port open after a start? | **Only after a click on "Connect iPad",** then for 10 minutes, in the first release. A stolen iPad that is still paired can connect in those 10 minutes; only removing it ends its access |
| 2 | A new version within 7 days of a serious fix in .NET that reaches us? | **Yes, submitted within 7 days.** The way out: take the download down and tell the testers. [The Store's up to three business days][dotnet] come on top, and copies that are installed can't be switched off. The small regular duty: a check once a week, and the notices, which come as **all** of `dotnet/announcements`, not only security. It also falls into holidays and illness |
| 3 | The first release without the PC's screen on the iPad? | **No, it belongs in the first release** (part 3) |
| 4 | May anyone who watches the Wi-Fi recognise an iPad again by its `key_id`? | **Yes, accepted for the first release.** The number says nothing about the user or what they draw, but shows that the same iPad is there again, also in another network where the app tries. The privacy text says so. The price: a change after the first release is harder than before it, because both sides need it and PCs and iPads that know only the old way are out there |
| 5 | Stop, if the Camera app offers a web search for the code? | **No.** The plain text code stays. Accepted: somebody who taps that search sends the secret to a search engine; it works once and for 2 minutes. The Camera app is tried once and noted |
| 6 | The rest of ADR 0018? | **Yes, after its own security review** (step 8b). That includes that every paired iPad, a stolen one too, can connect for 10 minutes after each click |
| 7 | After mirroring has paused, for how long may one touch bring the screen back without a question? | **10 minutes, not 60, for everybody, the maintainer included.** So it is over 20 minutes after the last touch at the latest. The pause after 10 minutes without a touch stays, and so does "no end while the iPad is touched". The reason: the app keeps the iPad awake while it is connected, so one left on a table stays open. The price: after a longer break, one more trip to the PC. Built in step 15, on 2026-12-29 |
| 8 | May the first release go out without lower picture quality on weak Wi-Fi? | **Yes.** It is measured on weak Wi-Fi first, and built only if the pen's network time (p95) rises by over 5 ms there, which is ADR 0016's own limit. On good Wi-Fi the figure proves nothing for the people it is about. It needs only a development build and the app, so it happens before step 18. The price: weak Wi-Fi shows fewer pictures a second. **Changed on 2026-12-30:** it isn't measured on weak Wi-Fi before the first release |
| 9 | May Umbrapen's own window be missing from screenshots and screen shares while mirroring runs? | **Yes, from the mirroring question until mirroring is over,** also while it is paused. This replaces the decision of 2026-12-23, by which only a code or "Allow" hid it; those two still do. On the monitor it looks as always |

### Decided without asking

- **Kestrel stays,** and the release **brings .NET along,** in the Store and as a download (part 1). What that costs the maintainer is decision 2.
- **4 WebSockets per address and 8 in all stay,** although an iPad with the picture uses two (part 1, "The second path").
- **`/mirror` answers only the address of the open pen session** (step 16), if its review agrees.
- **Removing an iPad also closes its connections** (step 2b), so that it keeps no places.
- **12 connections per address stay,** in both builds. Fewer would gain little, because one device can claim several addresses, and could break the Safari page, for
  which Safari opens up to 6 (`ListenerLimits.cs:9`) and one more for the pen.
- **The delay table isn't in the release.** Testers can't send delay figures; it wrote files, and it is a tool for us.
- **One empty 404** for every refused request, and not silence, because the attack test must see who got through.
- **The flag for crash reports** is in every build (part 3).
- **Removing an iPad deletes the old unreadable list too** (step 2).
- **The build's paths leave the program** (step 1).

### Open, for the maintainer: the terms of what the release brings along

Nothing here is decided. Read on 2026-12-27 ([source](raw-sources/dotnet-vcruntime-and-self-contained.md)); a reading, not legal advice.

- **Terms for the people who use Umbrapen.** The .NET Library License asks that they agree to terms that protect Microsoft's code at least as much
  as that license does. Umbrapen's own is Apache-2.0, and no other terms exist yet. For .NET's packages themselves, which say MIT, this may not be needed.
- **Umbrapen's own copyright notice.** The same license asks for one. `LICENSE` is in the release; no line names the owner and the year.
- **Indemnifying Microsoft.** The same license asks us to defend Microsoft against claims about our program.
- **The text of the Windows SDK License** for `D3DCompiler_47_cor3.dll`. The release links to .NET's page that names it, and doesn't hold the text.

**Already decided, and still to do:** the fuzzer's long run before any public release (done for the first one on 2026-12-31), and an outside expert's review before a paid one, which will cost
money (ADR 0011).

## What isn't known

- Whether mirroring's figures hold with the real screen, on other PCs and on weak Wi-Fi, and whether Windows keeps our window and the sign out of the pictures on every PC.
- Whether Apple's reviewer accepts `ws://` with our own encryption, and IPv4 only.
- Whether the tests pass as a release, and whether two builds of one commit are equal.
- What a flood does to the real program on Windows and over Wi-Fi. Between containers part A has shown it (step 13). For the first release this stays
  unknown, and the maintainer accepted that on 2026-12-30. The same goes for
  [the other dropped parts of part B](own-network-check.md#left-out-and-what-stays-unproven), such as a real device from another network and a VPN.
- How much memory the flag for crash reports covers, and what Microsoft shows a developer about crashes of a Store app.

[origin]: raw-sources/browser-origin-and-websocket.md
[apple]: raw-sources/apple-ats-and-network-framework.md
[dotnet]: raw-sources/dotnet-websocket-stream-and-runtime-updates.md
