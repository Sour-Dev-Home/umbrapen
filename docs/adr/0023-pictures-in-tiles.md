# 0023. The PC sends its screen in tiles: only the squares that changed

- Status: **Proposed** (2026-12-26). Built so far: step 2, the format and both codecs (2026-12-27), and step 3 without full colour: the PC
  sends tiles to a client that says it takes them ("Step 3 as built"). Step 4, the iPad's half, is written: the pieces ran
  on the maintainer's iPad with two test builds on 2026-12-28 ("Step 4 as written"). Its checks by hand were fine on 2026-12-29, with a development build.
  Step 1 is built too: its shrinking was measured with made-up pictures (row 1 of the steps) and it was reviewed for security, both on
  2026-12-27. Since then it ran on the maintainer's real screen, in step 4's checks by hand of 2026-12-29. Nothing was tried for this record itself
- **Decided by the maintainer:** tiles are the main goal for the picture (2026-12-26). Marked **M** below, yes to both on 2026-12-27: packet
  sizes are rounded up to a few steps, and the picture gets sharper at rest. The rest is the implementation's
- Reviewed for security on 2026-12-26, as a design: nothing critical, 6 important and 11 minor points, all worked in below. Each step
  still gets a review of its own. Full colour (4:4:4) and step 1b, shrinking on the graphics card, came later: that review doesn't
  cover them
- Deciders: the maintainer
- Carries out "Format, next: JPEG of the changed rectangle" of [0016](0016-live-mirroring.md), and would change that record where the
  end of this one says so
- The bytes, the checks and the vectors: [`spec-v0.md`](../protocol/spec-v0.md), §5, "Tiles". What isn't there yet:
  [`picture-tiles-proposal.md`](../protocol/picture-tiles-proposal.md)
- **[E]** marks an estimate, derived here and not measured. Sizes and limits marked **(p)** are first values, which the measurements set

## In plain words

Today the PC squeezes and sends the whole picture again for each small change. With tiles, a grid of squares lies over the
picture. The PC finds the squares that changed and sends only those, and the iPad paints them into the picture it already has.
A pen stroke or a letter gets much faster. **Scrolling, zooming and a film hardly do,** because there nearly every square changes.

The idea isn't new. VNC's Tight encoding sends changed rectangles as JPEG, a palette or one colour, its ZRLE encoding uses tiles of 64
pixels, and Astropad describes independent tiles of 64 or 128 ([source](../raw-sources/vnc-and-astropad-tiles.md)). No code is taken.

## Where the time goes today

The real program, 2026-12-26, pictures of at most 1920 pixels, JPEG quality 75, median / slowest 5 % in ms:

| Grab, copy, shrink | Compress | Seal and send | From the hand-over to the iPad's answer | In it: opening and decoding |
|---|---|---|---|---|
| 8.1 / 13.2 | 4.2 / 6.9 | 0.7 / 1.4 | 23.2 / 42.0 | 3 / 5.5 |

The medians add up to 36 ms (sums of medians aren't exact). Until the iPad's light changes, more time follows, which tiles don't touch.

## Decisions

| Decision | Chosen | Rejected | What we give up | Look at it again when |
|---|---|---|---|---|
| Tile size | **64 × 64 pixels (p).** The PC names it with each whole picture, 32 to 128 in steps of 16, so it can change without a new app | 128: a thin stroke then costs up to four times the pixels. 16 or 32: more edges, and tables cost more than content | Some unchanged pixels go along | The figures for the changed share at 64 and 128 differ by under 10 % in bytes: then 128 |
| Which grid | **Of the picture that is sent,** so of the view and after shrinking, from its top left corner. The last column and row are cut short | Of the full monitor: a moved view could keep its tiles, but the iPad would hold up to the whole monitor in full size, over today's limit of 1920 | After a move or a zoom of the view everything goes again, as today | Moving the view still feels slow after step 5 |
| Edges between tiles | **Tiles are multiples of 16 pixels.** JPEG works in blocks of 8, and with colour at half size in groups of 16 ([source](../raw-sources/jpeg-blocks-tables-and-upsampling.md)); Windows' encoder halves the colour, and WPF can't change that ([source](../raw-sources/ms-jpeg-encoder-options-and-deflate.md)). So a tile's blocks hold what the whole picture's would at the same quality, and nothing shimmers [derived] | Tiles with a margin around them: at 64 pixels 8 more on each side are 56 % more | **Perhaps a hairline of wrong colour,** one pixel wide, where strong colours meet a tile's edge: some decoders smooth colour across blocks, and at a piece's edge there is no neighbour. Whether Apple's does is `[NEEDS VERIFICATION]` | It still shows with the next row |
| Colour in thin lines | **Full colour (4:4:4) for a round's pieces while they fit in 64 KB together (p), and for the sharpening at rest. Whole pictures and larger rounds keep the colour at half size.** By direct calls to Windows' encoder, which has the option; WPF doesn't pass it on ([source](../raw-sources/ms-jpeg-encoder-options-and-deflate.md)). Tried in step 3, with a security look at those calls and what memory they keep. The format needs nothing for it | Only at rest: each new stroke would turn the sharpened lines beside it pale again. For whole pictures too: 16 to 58 % more bytes in two made-up ones (libjpeg, quality 75) | A blue stroke of 2 pixels over 3 × 2 tiles grows from 1.9 to 2.5 KB on white and from 2.5 to 3.6 KB on a painting (the same encoder), so the packet stays at 8 KB. Over dense text from 10 to 12 KB. A seam may show between a whole picture and a piece | The seam shows, or the iPad can't open such a JPEG `[NEEDS VERIFICATION]` |
| Where a picture is shrunk | **On the processor, in step 1. On the graphics card as step 1b, under the condition in "Steps".** There with a program of our own on the card that uses `PictureShrinker`'s whole-number weights, each taken from the pixel's place in the whole picture. Then a part shrunk alone equals that part of the whole [derived] | The card's own scaler or filter: their precision is left to the hardware, so the comparison byte for byte would fail | Two ways to keep in step. The processor's stays, for cards without it and as the measure for the tests | Step 1b |
| Finding changes | **Windows' rectangles say where to look, our own comparison of pixels decides.** Compared is the shrunk picture with the one last *sent*, tile by tile. Moved areas count as changed | Windows' rectangles alone: they can hold unchanged pixels ([source](../raw-sources/ms-screen-capture-apis.md)), and a program that draws with the graphics card may report its whole canvas `[NEEDS VERIFICATION]`. Comparison alone: always copies everything, 14.7 MB for a monitor of 2560 × 1440 | If Windows reports the whole canvas, the grabbing stays nearly as slow as today | "What Windows reports" is mostly over half of the monitor while drawing: then shrinking and comparing on the graphics card is weighed |
| If a rectangle is missed, by Windows or by us | **Every image that was read only in part owes one full read,** 300 ms after the last new image and at most 2 s after the first such one (p), **also when the screen rests.** It covers the whole agreed area. See "No old square stays" | Trusting it: what a password manager showed could stay readable on the iPad, and the pen would click on what isn't there. Whole pictures every 2 s, as 0016 planned: they delay the pen's strokes for nothing | One slower round now and then. A copy of the monitor on the graphics card for up to 2 s | Never dropped, also if it never finds anything |
| How a change is packed | **Neighbouring changed tiles are joined to rectangles, "pieces", each a JPEG of its own,** at most 32 (p). **How:** from the first changed tile, row by row, as far to the right as changed tiles go, then down while the whole row below is changed too; then the next one that is left. So pieces hold only changed tiles and never overlap. If that makes more than 32, the same is done with blocks of 2 × 2 tiles, then 4 × 4, a block counting as changed if one of its tiles is | One JPEG per tile: about 609 bytes of tables each time. **Shared tables:** WPF's encoder can't leave them out, and the app would have to put JPEGs together. It saves about 0.02 ms a piece [E]. **One JPEG of scattered tiles side by side:** the colour of strangers could bleed into each other | About 600 bytes a piece | UDP, where a tile has to fit into 1,200 bytes |
| Flat areas and text | **JPEG too, at first.** The format has room for a lossless kind | A palette with Deflate, which .NET and Apple's Compression framework both have ([source](../raw-sources/ms-jpeg-encoder-options-and-deflate.md)): our own decoder in the app to write and review. PNG: no decoder of ours, but its speed isn't known | Faint JPEG marks around letters, as today, until the picture rests | The comparison that runs now says that text gets both smaller and faster by it. It then needs a new app build |
| Many small changes | **All of one round go in one packet, with one answer,** and appear together | A packet per tile: 29 bytes and an answer each, and a stroke could show in parts | The smallest tile waits for the largest | UDP |
| A tile that changes again while it is on its way | **It simply goes again with the next packet, as it looks then.** Nothing is called back. TCP keeps the order, so the newer one is painted last. The PC marks a tile as sent only once its packet is sealed | Waiting for its answer: slower for the very place where the pen is | Sometimes a tile that is out of date for one frame | — |
| When a whole picture goes | **At the start, after a pause or a loss, for a new view, and when over 60 % of the tiles changed (p).** Also when bringing them down to 32 pieces makes them twice as large as the changed tiles or more, or a packet would be too large | Never after the start: a big change in many pieces costs more than one picture | — | The figures |
| Sharp when still (**M:** that it is done. The 300 ms, quality 90 and 64 KB are the implementation's) | **Yes. Tiles that had no change for 300 ms go once more at quality 90 (p),** at most 64 KB at a time and only when nothing else waits. **Each such packet is filled up to the full 64 KB,** or its size would hint at how long a typed line was | Quality 90 always: more bytes while moving. Not at all | 64 KB or more after each change that rests, also after a single letter. A stroke that starts just then waits up to 1.4 to 2.6 ms [E] | It can be seen as flicker |
| Rounds a second | **At most 60, from start to start, as today** | More: the iPad Air 3 shows 60 | A change right after a round waits up to 16.7 ms | The next row |
| Following the iPad's frame | **Later, if ever:** the app tells about once a second when its display changes, and the PC then grabs so that the tiles arrive shortly before. The app build already sends it | Its time in each answer: it would break the rule that one counter never seals two contents | Up to 16.7 ms stay until then, about 8 on average [E] | Step 7, after the film |
| How many on their way | **2, as today. The new app would take up to 4 small ones. The PC may send more than 2 only once it keeps a queue with the time and kind of each packet** | 4 as a mere other value: today `Mirroring` knows only the oldest and the newest, so with three on their way the answer to a keep-alive could count as the answer to a picture. The pen would come back before the iPad shows anything, and the 3 s would run from the wrong packet | At an answer time of 42 ms, 2 allow 48 rounds a second, not 60 | "No room" is a frequent reason for a skipped round, with tiles |
| What gives the pen back after a pause or a loss | **Only the answer to a whole picture of a view.** Never one to tiles, to an empty packet or to a backdrop. Whatever makes the PC hold the pen also ends the canvas, so a whole picture always goes first there | Any answer to the new type: an empty packet's would free the pen while the iPad is dark | Nothing | — |
| Old and new versions | **The app says "I take tiles" when it connects. Without that word it gets whole pictures** | Guessing by version number | Two ways in the PC program for as long as old apps exist | Nobody uses an app without tiles |
| Today's app in the meantime | **It gets step 1 only.** Everything else waits for the one app build | A changed rectangle that today's app can already show over the whole picture behind it: only for a view of the whole monitor, growing with each stroke, and thrown away later | Less speed until the build | The build is more than a month away |

## No old square stays

Today every new image is read whole, so nothing can be missed. Reading only parts opens that hole. Windows' page says that its merged
rectangles "cover all new updates" ([source](../raw-sources/ms-screen-capture-apis.md)), so a mistake in our own calculation is the likelier cause.

**Chosen: a texture of our own on the graphics card.** For each new image the card copies the whole agreed area into it, before Windows' image is
given back. Only the named rectangles are then read out of it. The full read takes the rest from the same texture, so it needs no
new image. **Rejected:** opening the capture again at rest. That the first image is then the whole screen is still `[NEEDS VERIFICATION]` (0016), and
a capture that can't be opened again would end mirroring while somebody only looks.

- **The full read** compares and refreshes the whole copy in our memory, which the view, the backdrop and the next view after
  a move are all made from. What differs is marked and sent, and the backdrop counts as old. It only reads and marks, so it also
  happens while answers are awaited.
- **What is promised: found and marked within 2 s, sent with the next free turn.** The old content can stay longer than that: while answers
  are slow, for up to 3 s more, after which the connection counts as lost. A picture that fits in no packet at any quality is tried
  again once a second, and until one fits, the old one stays. In the backdrop also for as long as the pen touches and
  a second after, because a newer backdrop waits that long (0016).
- **Everything is read at once** for the first image, when asking for the rectangles fails, when they don't fit, and when the lists are empty although
  the image is new. A moved area counts at its old and its new place. **As built in step 1 also** when a rectangle is empty, upside down or
  reaches off the monitor, and when the parts add up to over three quarters of the area. Such a read owes nothing. The three quarters are a first guess that matters
  little on the processor: from ordinary memory, comparing and copying all of 2560 × 1440 took 0.3 to 0.5 ms, and 75 % of it 0.3 to 0.4
  (2026-12-27, made-up pictures). What reading a real card's copy costs is `[NEEDS VERIFICATION]`.
- **The full read is due** 300 ms after the last image, or 1.8 s after the first that was read only in part. The other 0.2 s are for a wait
  for the screen (15 ms, 100 at most) and for making a picture.
- **A mark stays until its tile's packet is sealed,** also when a round is refused or a piece can't be made.
- **Wiping the texture:** overwritten with zeros **as soon as the full read is done,** so at rest it is empty; and at every pause, loss
  and end before it is given back. The same goes for the small readable texture, which stays "empty but for the time of a read". If that
  one couldn't be opened for a read, wiping tries once more, because the card may only have been short of memory. The zeros are copied
  from it, so it needs no further texture.
- **Only the thread that waits for the screen ever uses the card,** at every end too. Microsoft calls it invalid to use the card's
  context while another thread is in most of the capture's calls ([source](../raw-sources/ms-direct3d-context-one-thread.md)). So at an end another
  thread clears our own memory at once, and only marks the card's copy. **The waiting thread wipes it as soon as its wait returns,** before
  anything else: normally within 15 ms, which is what it asks Windows for, and never for more than 100. **While a wait hangs,
  the copy stays on the card** until Windows returns or the program ends. Rejected: a second thread after a grace time, or with
  Direct3D's own lock, whose page says nothing about the capture's calls. **Can't be promised either:** a card that was removed or hangs.
- **How long it can stay without an end:** about 2 s. About 5 s when the iPad stops reading in the middle of a packet, because the full read
  comes after sending, which is given up 3 s after the oldest unanswered packet.
- **While mirroring runs it holds nothing new:** the same area lies in our own memory for as long. **After an end during a wait that hangs
  that isn't so:** our memory is empty then, and the card's copy is the only one left. Nothing sends it. Accepted by the
  maintainer on 2026-12-27.

## The iPad's side

- **A lasting picture.** A whole picture becomes the canvas. The pieces of a packet are opened away from the main thread, two at a
  time when at least two of them are 128 × 128 pixels or more (p), else one after the other (not in a released app yet). Each is
  painted into the canvas as it is opened; they share no pixel. Nothing shows until the last one is done, and then the whole canvas
  is shown in one step.
- **Answered only when it was shown:** the graphics commands ended without an error, and the result was handed to the display. No
  place to draw into, or a command that failed: no answer, wipe, close. The answer doesn't wait for the display's light, as today.
- **How:** the canvas as one texture on the graphics chip. The pieces are copied in and the texture is drawn in the same batch of
  commands, because a direct write "doesn't synchronize" with the drawing
  ([source](../raw-sources/apple-layers-textures-and-transactions.md)), and it is shown with Core Animation's own transaction,
  which that page allows, so that it moves with the view. **Rejected:** a layer per tile, up to 690 of them, whose edges can show as lines when the view is
  scaled `[NEEDS VERIFICATION]`. A new picture object for each change: simplest, but it may hand the full 11 MB over each
  time `[NEEDS VERIFICATION]`. **The test build tries both this and the texture,** and the simple one wins if it is within 1 ms.
  It did: the plain way becomes the one at first with the next test build, and the chip way stays as a switch ("Step 4 as written").
- **While fingers move the view,** the canvas moves along with the backdrop behind it, as today, until the new whole picture replaces it.
- **Wiped, not covered, at every end:** "paused", hidden, stopped, a lost connection, a piece that can't be opened or shown. In this order:
  1. The layer is emptied and taken off the screen at once, on the main thread. **Nothing depends on a graphics command:** once an app is
     in the background, iPadOS refuses new ones ([source](../raw-sources/apple-layers-textures-and-transactions.md)).
  2. The canvas and the buffers for copying lie in memory that the processor can reach, and it overwrites them, or does so as soon as a command that
     still reads them has ended. When the app is hidden it waits for such a command, for 50 ms at most (p), before it lets iPadOS go on.
  3. The layer with its finished pictures ("drawables"), opened pieces and the packet's bytes are let go. Pieces are opened with Image I/O's cache off.

  After that no tile is taken before a new whole picture. "Paused" is answered only after step 1 to 3.
- **What can't be promised,** as in threat 35: the layer's finished pictures are only let go, because no page says that they are cleared; what
  Image I/O and the display's own process keep; Swift's copies of the packet; and the canvas, when a command still reads it after those 50 ms and iPadOS
  suspends the app first. It is then wiped only when the app runs again, or never, if iPadOS ends it.
- **An unknown view** (for a moment after the iPad was turned) isn't an end at once. As today, the picture is hidden, and one that comes waits
  without an answer until the view is known. **On a still screen nothing else would end it:** no picture waits then, keep-alives are answered by themselves, and the PC
  sees no loss while the hidden picture stays in memory. So **after 3 s without a view the app wipes and closes** (step 4), and gets a new offer.
- **No line of the iPad's own** lies over the picture. The maintainer refused that for the picture.

## Security

**Stays:** the agreement, the sign, the keys, sealing with a counter that must be the next one, 1 MB and 60 a second, the last look at
monitor and lock before sealing, nothing captured during a pause, wiping. Tiles show nothing that a whole picture wouldn't.

**New:**
- **Code that reads a list from the network,** on the iPad. It runs only after the packet was decrypted, so only for somebody
  with the PC's keys. Every number is checked before anything is opened, and pieces may not overlap, or 32 full pictures could fill
  the memory. The list is read in Swift, which today's fuzz target in C# doesn't reach, so the core's own tests cover it: random bytes, damaged
  packets that were valid, and random sequences through the codec **and** the reader with a canvas, against a simple model of it.
- **Up to 32 JPEGs a packet** go to Apple's decoder instead of one, all baseline and of the expected size, together no larger than one picture.
- **More memory on the PC that holds something of the screen:** the picture last sent, the shrunk present one, the texture above, each piece's
  JPEG, Windows' lists of rectangles and the marks of what is still to go. All are cleared like the others, and `ScreenPicturesTests`
  grows. Rectangles and marks tell where something changed, so they never go to a log or a figure. **Can't be cleared:** the copies that
  WPF's encoder makes, now up to 32 small ones a round.
- **An old picture taken for the present one,** if a tile is lost by a mistake of ours. The pen would then click blind, and something that is
  gone from the PC would stay readable. Hence the numbered canvas, no skipping, and the full read.

### What somebody near the Wi-Fi sees

They can't read the content. They see how large each packet is and when it goes, probably also without the Wi-Fi's password
`[NEEDS VERIFICATION]`.
- **When** something changes has always been visible, and 0016 accepts that. It tells more than that record says. One packet a key press, at the
  rhythm of typing and without pen packets beside it, is most likely typing. A password field draws a dot for each key, **so counting gives
  roughly a password's length.** For SSH it was shown in 2001 that the rhythm also hints at which keys were pressed
  ([source](../raw-sources/typing-seen-in-encrypted-traffic.md)).
- **How much** changes is visible today only faintly, because every packet holds the whole picture, and its exact size varies a
  little with each letter. With tiles and no rounding, a letter, a menu and a long stroke would each have a size of their own.

| Way | What they still learn | Price in bytes | Price in ms [E] |
|---|---|---|---|
| 1. Nothing | When, and nearly exactly how much changed. Perhaps how wide a letter was | 0 | 0 |
| **2. Rounded up to fixed sizes: 8, 16, 32 and 64 KB, then every 64 KB up to 960, and at last exactly 1,000 KB (p)** | When, and one of 19 sizes. A letter, a blinking cursor and a short stroke mostly look the same. A menu, a list of suggestions or a page is larger. **Still visible: typing, the length of words and of a password, by rhythm and counting.** Less visible than today: the exact size | A letter 8 KB instead of 1 to 3. A whole picture 32 KB more on average, 7 to 13 % | Small ones about 0.3 at most, whole ones 0.7 to 1.3 on average |
| 3. A steady beat: from a change until a random time after the last one, a packet of 8 KB or more every 16.7 ms by the clock, empty ones included. SSH does the like, every 20 ms | That somebody does something, for how long, and when it was a lot. Not the single letters | 8 KB × 60: about 4 Mbit/s for as long as it runs, and the iPad's battery | Each small change waits for the next beat: 8 on average, 16.7 at most. That is over a third of what tiles gain |

**Chosen by the maintainer on 2026-12-27: the second way (M),** and not the third. What they were told before:

> Each packet is rounded up to one of a few sizes, so its size hardly tells which letter you typed. Somebody near your Wi-Fi still sees when
> something changes, and whether it was a little or a lot. From the rhythm they can guess, as today, that you are typing, how long
> words are and about how many characters a password has, and it gives them hints about the letters. Rounding costs about a third of a millisecond for small
> changes and about one for whole pictures. Hiding the rhythm too would cost about 8 ms on average for each small change, and a steady stream of data.

**The third way can follow without a new app,** because the one build prepares it: the app answers an empty packet after as long as
small tiles took lately (`spec-v0.md`, "Tiles"), or the time of the answer would tell the two apart. How well that hides them is tested
before anybody relies on it. The random time at the end matters, because a fixed one would show exactly when typing stopped.

**Also visible with either way, and not put to the maintainer one by one:** the time of an answer hints at how much was opened. "Paused" and keep-alives are known by
their size. A backdrop without tiles tells that something changed outside the view (threat 37). A second packet 300 ms after a
change is the sharpening, and how many of its 64 KB packets follow each other hints at how much had changed. A film may be known by its pattern.

**`ScreenFrames` adds a packet of 49 bytes on the pen's connection,** once a second at most, while pictures come. No other message has that
size, so it is known by it. It tells that the PC's screen changed within the last second, which the pictures' own packets show already and
more exactly. When it is sent also tells roughly when the iPad's display changes, so 60 or 120 times a second and at which point of that.
That says nothing about the content.

Rounding counts for all pictures that go to an app with tiles, backdrops included, never for keep-alives and "paused". **Today's app gets
no padding, as now, and nor does a new app from an old PC.** The size is that of the sealed packet; KB are 1,000 bytes. The padding is written as zeros each
time, because old pictures lie in that buffer.

## What it should bring

**All [E].** Assumed: a view of 1920 × 1440 pixels, so 30 × 23 = 690 tiles; pictures as dense as those measured for 0016 (336 KB for
1920 × 1080, 1.3 bits a pixel); of the 23.2 ms until the answer, about 10 depend on the size (5 each way for the
network itself, 3 on the iPad). A stroke moves 8 to 75 pixels in a round (50 to 500 mm a second on the iPad), so it touches 1 to 4 tiles.

| | Today | Pen stroke | Typing | Scrolling a large window | Zooming or moving the view |
|---|---|---|---|---|---|
| Changed share | all | under 1 % | under 1 % | 60 to 90 % | all |
| Bytes a round | 250 to 450 KB | 2 to 4 KB, **8 KB padded** | 1 to 3 KB, **8 KB padded** | 150 to 450 KB | as today, and padding |
| At 60 a second | 120 to 215 Mbit/s | 4 Mbit/s | far less, few rounds | 75 to 215 Mbit/s | as today |
| Grab, copy, compare | 8.1 ms | 2 to 5; 5 to 8 if Windows reports the whole canvas | 2 to 5 | 7 to 8 | 8 |
| Compress | 4.2 | 0.3 to 1 | 0.3 to 1 | 3 to 4 | 4 |
| Seal and send | 0.7 | 0.3 | 0.3 | 0.7 | 0.7 |
| To the iPad's answer | 23.2 | 11 to 12 | 11 to 12 | 18 to 24 | 23 to 24 |
| **Together** | **36** | **14 to 18** (up to 21) | **14 to 18** | **29 to 37** | **36 to 37** |

So about **15 to 22 ms less for the pen and for typing, 0 to 7 for scrolling, nothing for zooming.** Rounds a second: with an
answer after 12 ms, 2 on their way no longer limit anything, so up to 60, as often as the drawing program itself has something new. What
the eye sees falls by the same milliseconds, not by the same share.

## Steps

Each is one pull request with its own security review. Since 2026-12-29 a release's code has steps 1 to 3 too, because `/mirror` joined it
([the plan](../release-listener-plan.md), step 16). It is given to nobody before 0020's conditions and the checks below are met.

| # | Step | Files | Test that fails without it | What decides | Works with |
|---|---|---|---|---|---|
| 0 | The figures of the branch that exists: gaps, waiting, sizes, changed share, Windows' share, and new: the share in tiles of 64 and 128, and the number of pieces. **Totals only, never a series with times,** which would be a record of typing. That branch gets its own security review before it is merged | `MirrorTimings`, new `Core/Delay/TileFigures`, `Core/Pictures/ChangedTiles` and `Core/Pictures/PictureTiles` | Made-up changes give the known shares; under 20 pictures no share shows | Two minutes each of drawing, typing and scrolling. **Tiles go on if a round of drawing changes under a tenth at the median** | Today's app |
| 1 | Only what Windows names is copied, shrunk and compared, tile by tile; our own texture and the full read | `DuplicatedMonitor`, `GraphicsDevice`, `ScreenCapture`, `ScreenPictures`, `Backdrop`, `PictureShrinker`, `ChangedTiles` from step 0, `check_release.py` | Random changes: the same pixels as a full shrink, byte for byte, and exactly the changed tiles. **A forgotten rectangle with no image after it is found and marked within 2 s, and sent with the next free turn: in the view, outside it and after a move. In the backdrop, once the pen has rested for a second.** Both textures are empty at rest and after each end. While a wait hangs, all is empty except the copy on the card, which is wiped when the wait returns. The release guard knows the new names | Grabbing falls by 3 ms or more at the median. **Both builds are measured with `DOTNET_TieredPGO=0` and as they ship, several starts each:** the same shrinking of 2560 × 1440 took 6.0 to 9.2 ms in one code path and 11.6 to 26.6 in another, only because .NET compiles by what it saw at run time. Without that, both took 8.2 to 8.5. **Two remedies were timed on 2026-12-27 and neither is taken:** 16 starts each took 5.6 to 6.2 ms as it ships, 6.6 to 7.4 with `TieredPGO` off and 6.6 to 7.5 with `AggressiveOptimization` on the shrinker's hot methods. The slow case came in no start of the rewritten shrinker | Today's app |
| 1b | **Only if copying and shrinking still take 3 ms or more while zooming after step 1:** shrinking on the graphics card. Our texture then stays filled while mirroring runs, and the full-size copy in our memory goes: the full read, a moved view and the backdrop come from the card. **That changes the rules for wiping above, so it is reviewed as a design first** | `GraphicsDevice`, `ScreenCapture`, `ScreenPictures`, `Backdrop`, `check_release.py` | On Windows' software device: random pictures and parts of them give `PictureShrinker`'s bytes. At each start the real card shrinks a made-up pattern; one wrong byte, or a card without feature level 11.0, and the processor does it. Everything is empty after each end | Copying and shrinking fall by 2 ms or more while zooming | Today's app |
| 2 | The format: `caps` bit 8, the longer header, type 4, both codecs, vectors | `spec-v0.md`, `PictureCodec` (C#, Swift), new `PictureTiles.swift`, `PictureReader.swift`, `JpegSize.swift`, `make_vectors.py` | The vectors, and the sequences for the reader. In Swift, random and damaged packets through codec and reader: never a crash, never a piece outside the model's canvas. The same for the C# codec | — | Nothing changes yet |
| 3 | The PC sends tiles to a client with the bit: canvas, pieces, padding. | `ScreenPictures`, `PictureJpeg`, new `Core/Pictures/TilePieces`, `IPictureSource`, `MirrorSocket`, `Mirroring`, `SessionServer`, `MadeUpPictures`, `check_release.py` | A made-up iPad paints what it gets: after random changes, with slow answers and refused rounds, it equals the PC's last picture. Whole after each of the named cases. Packets only in the fixed sizes, backdrops included, and after a large picture a small one's padding is all zeros. **Neither tiles nor an empty packet give the pen back.** A client without the bit gets today's bytes. All memory is empty after each end, also in the middle of a round, and while a wait for the screen hangs all but the copy on the card. **From the review of step 2:** (a) no type 4 is sealed when the canvas's header reaches outside the agreed area, when the view changed since, or when the last look at monitor and lock finds something after the pieces were made (`MirrorSocket.Encode` looks at each picture's header today, and a type 4 has none). (b) One named limit for the largest JPEG, tested at it and one over: `PictureJpeg.Bytes` and `MirrorSocket` allow 999,948 bytes, `EncodePadded` 999,941. (c) One function gives the fixed sizes, with the seal's 29 bytes in it, because the encoders' `length` is the content's: the sealed length is tested at all 19 sizes, one byte under and one over. (d) If full colour comes with direct calls to Windows' encoder, those calls and the memory they keep get a security look, and `JpegKindTests` covers what that encoder makes | Compressing a stroke takes under 1.5 ms | The made-up iPad, today's app unchanged |
| 4 | **The one app build:** the canvas, the bit, taking up to 4, the answer to empty packets, `ScreenFrames`, times per packet | The app; `ScreenFrames` in the core | All pieces or none. No answer when nothing could be drawn. Wiped at each end, also with the graphics chip refusing every command, and after 3 s without a view on a still screen. A tile without a canvas closes the connection. An empty packet is answered after as long as tiles took | By hand: no seams or stale squares in Krita, a browser and a dark editor; **nothing of the screen in the app switcher, after a lock, a pause and a connection lost in the middle of a stroke** | New app only. Today's goes on working |
| 5 | Tuning: tile size, quality, 60 %, pieces | Named values on the PC | As step 3, with other values | **On film: at least 8 ms less for the stroke** (0016's rule); the pen's own network time (slowest 5 %) no worse | New app |
| 5b | Only if "no room" is a frequent reason: up to 4 on their way, with the queue. **64,000 + 64,000 bytes leave no room even for a keep-alive or "paused", so `KeepAliveDue`, `PausedDue` and `TrySeal` must apply the byte rule too** | `Mirroring` | Three and four packets of mixed kinds: the pen comes back only with the whole picture's own answer, and the 3 s count from the oldest | The slowest 5 % of rounds get faster, the pen's own network time no worse | New app |
| 6 | Sharp when still | `ScreenPictures`, `ChangedTiles` | Still for 300 ms: each changed tile once more, never twice. A new change goes first. Each packet has exactly 64 KB | It looks better and nobody sees it switch | New app |
| 7 | Following the iPad's frame | `Mirroring`, `MirrorSocket` | With a made-up clock, packets arrive before the frame, also when the clocks drift | 4 ms less on film | New app |

**Step 0's result, for drawing:** the maintainer drew in Krita for two minutes on 2026-12-27, 1,164 pictures. At the median 0.5 % of the 64-pixel
tiles changed, at the slowest 5 % 6.1 %, and 1 % of the pictures changed over 60 %. A picture had 199 KB at the median. **So the tiles go
on.** The figures are from the measurements that a development build of the PC program saves (commit e0803a5 with the change of
[0022](0022-windows-drawn-without-the-graphics-card.md)), **so without step 1.** Two minutes of typing and of scrolling are still missing.

**What it hints at for step 1:** Windows reported 95 % of the monitor as changed at the median. If that stays so, step 1 reads nearly
everything in Krita and saves little of "Make" (8.8 ms at the median there). Step 1b has its own condition, zooming after step 1, which isn't measured yet.

**Where to stop.** After step 0 if drawing changes most of the picture. After step 3 if the made-up iPad shows under 8 ms of
gain: then no app build. After step 5 when the PC's part is under 6 ms and an answer comes within 3 ms of a keep-alive's: the rest is the
Wi-Fi and the iPad's display. Steps 5b, 6 and 7 are extras.

## Why not video, and when to come back to it

Compared on 2026-12-27 with Windows' own encoders on one PC's graphics card, with made-up pictures shrunk from 2560 × 1440 to 1920 × 1080, at
30 Mbit/s. **From grabbed to decoded, in ms, [E]:** measured encoding, plus the size over the speed, plus 4.9 for the Wi-Fi. **The
iPad's decoding is assumed, not measured:** 5 for video, 1 for a small JPEG and 3 for a large one `[NEEDS VERIFICATION]`. The JPEG is one
changed rectangle, shrunk on the graphics card in 1.3, which this ADR doesn't do yet. So the totals can't be compared with the table above.

| At 300 Mbit/s | Changed part as JPEG | HEVC | H.264 |
|---|---|---|---|
| Pen stroke | **8** | 13 | 15 |
| Zooming and moving | 23 | **14** | 17 |
| Scrolling text | 34 | **14** | 17 |

- **Video stays out because drawing is the goal,** and there it is slower. After a pause its encoder took up to 17 ms for one picture, and
  strokes often start after a pause. Each picture also needs the one before it, so a loss costs a whole new one.
- **For zooming and scrolling HEVC would be 9 to 20 ms faster,** if the iPad decodes in about 5 ms. At 600 Mbit/s
  that shrinks to 6 to 11 for HEVC by the comparison's table; its text says 3 to 10, which fits H.264's column better (3 to 8).
  Text gets a little softer while it moves.
- **Come back to it (0016, step 9) if zooming or scrolling still bothers the maintainer after step 5,** because tiles help least there.
  Measure the iPad's decoding first: HEVC loses its lead at about 14 ms for zooming and 25 for text.
- **Open before any video:** the encoder keeps the last picture in memory of its own, and no call is known that wipes it, against 0016's
  rule; licences for the patents; other graphics cards. `[NEEDS VERIFICATION]`

**Before any release has tiles,** all tests of steps 1 to 4 pass, those of 5b, 6 and 7 for what of them is in it, and step 4's checks
by hand are done on an iPad. **What holds since 2026-12-29:** the tiles are in a release's code, and no release is given to anyone before these
checks.
- Step 4, checked by hand: **all fine, on 2026-12-29,** by the maintainer on an iPad, with the development build of commit
  `16ed979` and the app's Build 11: drawing in Krita and scrolling in a browser and a dark window without seams or old
  squares; the app switcher's preview without the PC's screen; no old picture after unlocking; the picture gone after the
  pause on the PC, and within seconds after the iPad's Wi-Fi was switched off in the middle of a stroke. That was not a
  release. **With a release build of `9ee788b` and Build 11, on 2026-12-30:** drawing was smooth, fast scrolling of dark text was sharp
  after it stopped, and after the iPad's Wi-Fi was off and on the picture came back
  ([all of it](../release-listener-plan.md#what-step-20-showed)). Nothing is reported about the app switcher and the locked iPad with it.

## What the measurements must answer

1. How much of the picture a round of drawing really changes, and whether Windows reports the whole canvas.
2. How large real pictures are. All bytes above rest on a made-up one.
3. What WPF's encoder needs for one call with a small piece, and whether 4 pieces cost 4 times that.
4. What part of the 23.2 ms depends on the size: the answer to a keep-alive that went alone tells the rest.
5. Whether a lossless kind is smaller **and** faster than JPEG for text and flat areas.
6. On the iPad: opening small JPEGs, and painting into a texture. **Measured in part on 2026-12-30:** decoding, with the wait for the app, took 21.0 ms
   (p50), and from a picture's arrival to the display 37.9 / 60.4 ms (p50 / p95), the biggest part known on the iPad. Not split by the picture's size
   ([all figures](../release-listener-plan.md#what-was-measured)).
7. Whether 8 KB really covers most single letters, and what the full read costs when the screen comes to rest.

## Over UDP later

The tiles and their packing needn't change; what lies around them would: the counters, cutting up large packets, answers that name
what came, and how a canvas begins. The list is in the [proposal](../protocol/picture-tiles-proposal.md), part 3. Whether UDP comes at all is
decided by [other figures](../reference/tcp-and-udp-for-the-pen.md).

### Step 3 as built

On 2026-12-27, with made-up pixels and a made-up iPad only: no real screen, graphics card or iPad saw it. Reviewed for security on the same
day: nothing critical or important, and 5 minor points, all worked in.

- **Where:** `TilePieces` joins the changed tiles, `ViewTiles` keeps the marks until their packet is sealed, `PictureSizes` has the 19 sizes
  and the limit of the JPEG, `PictureWriter` knows which canvas the iPad has. `MirrorSocket` asks for tiles first and for a whole picture when
  there are none.
- **A whole picture goes** when the iPad has no canvas, for a new view, over 60 % of the tiles, when a piece or all of them don't fit, after
  anything that wasn't sealed, and after a pause. The pen is held only once the iPad has answered "paused", and the canvas is gone before
  that is sent. After a lost connection a touch can end a pause that the sender never saw, so it also asks: while the pen waits for the picture
  after a touch, no tiles go.
- **More than 32 pieces** are joined in blocks, which then hold unchanged tiles too.
- **(a)** After the last look at monitor and lock, a type 4 whose view isn't the present one is dropped, and a whole picture follows. A canvas
  outside the agreed area ends the mirroring, as such a picture always did.
- **(b)** The largest JPEG is `PictureSizes.MaxJpegBytes`, 999,941 bytes, for every client. **That is 7 less than before for today's app.** One
  in between is compressed again at the next lower quality.
- **(d)** Full colour isn't in it: the pieces are made with WPF's encoder, as whole pictures are.
- **New in the figures,** amounts only: how often a whole picture and how often tiles went, both sizes before and after rounding up, the
  pieces in a packet and what they cover, and the time until tiles were answered. None below 20 pictures, and the older "Answered" line now neither.
  The other older lines (Make, Compress, Seal and Send) still show times and counts from the first picture on, as 0016 accepts.
- **A change for today's app too:** a picture that was made but not sealed goes again even if nothing changes. Before, it was missing until the
  next change.

### Step 4 as written

On 2026-12-27, when no compiler had seen the parts that use UIKit or Metal. Not reviewed for security yet. **Since 2026-12-28 the signed
test build 10 runs on the maintainer's iPad:** the picture was judged good, without seams, and the plain way was faster than the chip way.

- **In the chip way the processor paints, the chip only copies. That differs from "How" above.** The pieces are decoded straight into the canvas, which is one
  piece of memory that both can reach. Then one command copies all of it into the layer's next picture. The direct write that "doesn't
  synchronize" is no danger here, because the next piece is painted only after that command has ended. So there are no buffers for copying to
  wipe, and no program of ours runs on the chip. The price: the whole canvas is copied each time, up to 14.7 MB for 1920 × 1920.
- **Nothing is presented before the command has ended without an error,** instead of when it is scheduled. So a failed one never shows.
- **The plain way, the one at first from the next test build on,** makes a new picture object from a copy of the same
  canvas. On the maintainer's iPad it took 35.8 ms from a packet's arrival until its frame should be on the display, against 48.1 ms
  through the graphics chip (both p50). A switch beside the measurements changes to the chip for comparing and begins the connection
  anew. The app counts for each packet the painting, the making of the picture, the handing over and the whole time since it arrived,
  and from 20 packets on their parts and size.
- **A canvas ends** at a pause, at every end and with a whole picture that no tiles follow. When the app is hidden it waits 50 ms at most for
  what still paints or copies, so for a decoder too, not only for the chip.
- **The 3 s without a view** count for whole pictures from an older PC as well.
- **Tiles are answered as soon as they are handed over,** as pictures always were. **An empty packet waits as long as tiles took:** one of the
  last 16 times from opened to answered, of packets of 8,000 bytes, picked at random; 3 ms (p) before there is any. **Rejected:** both at the
  display's next update. It would hold back every answer to tiles by 8 ms on average and 16.7 at most, and with 2 on their way that costs
  rounds: at an answer time of 42 ms about 40 a second instead of 48 [derived]. **Left:**
  - A timer ends late, never early. So the answers to empty packets come a little later than those to tiles: a bias, which can add up
    over many packets until it tells the two apart. How late iPadOS's timers are is `[NEEDS VERIFICATION]`.
  - Until a small tile was shown every wait is 3 ms, always the same. It stays so if all small tiles take over 50 ms, which aren't counted.
  - While the picture is hidden, tiles aren't answered but an empty packet is.

  **Both kinds of answer are measured on an iPad before the third way is used.**
- **`ScreenFrames`** is sent once a second at most, while a picture shows and frames are told of, after three that follow each other evenly
  (within 1 ms). A frame that was left out, or came earlier because iPadOS changed its way there, tells no wrong rhythm so. The PC does
  nothing with it before step 7.

## What changes in other records when this is accepted

| Record | Change |
|---|---|
| 0016 | "Format, next" becomes tiles; the whole picture every 2 s becomes the full read; "The size and rhythm of the packets" says what the rhythm tells, in the words above; "Memory" and "Pictures of the view" (steps 4 and 5 as built) change with step 1; step 9 points here |
| Threat model, 31 | After a pause or a loss, only the answer to a whole picture of the view gives the pen back |
| Threat model, 34 | New: after a mistake of ours, something that is gone from the PC can still show on the iPad. It is found and marked within 2 s and sent with the next free turn, which slow answers can put off by up to 3 s; in the backdrop it also waits for the pen |
| Threat model, 35 | Everything under "No old square stays", "Wiped, not covered" and "More memory on the PC". To "Not covered": WPF's small copies, the layer's finished pictures, a graphics card that hangs |
| Threat model, 36 | Tiles count as pictures in every limit. More than 2 on their way only with the queue; then up to 4 may still arrive after an end |
| Threat model, 37 | Typing, the length of words and of a password show by the rhythm, today too. Size tells how much changes, in steps, and only between a new app and a new PC. `ScreenFrames`, known by its 49 bytes, tells roughly when the iPad's display changes, and how often a second. The time of an answer hints at how much was opened, and with the third way it could tell an empty packet from tiles |
| `spec-v0.md` | The format is in it since step 2, and since step 3 that the agent sends it. The rest of the proposal follows with its steps |
| `PRIVACY.md` | "Somebody near your network can't see the pictures, but can see when and roughly how much your screen changes. From that they can guess that you are typing and about how many characters." **True today already,** so it needn't wait for tiles |

## Not checked

- Nothing was run, built or filmed. No page of Apple's was found that says how Image I/O smooths colour, or how fast it is with small pictures.
- Whether the iPad's display can be reached one frame earlier with a texture as it can with layers `[NEEDS VERIFICATION]`: step 4 has to
  show it, or tiles could lose there what they gain.
- Rotated monitors and HDR stay as 0016 leaves them.
