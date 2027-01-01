# The first two submissions to the Microsoft Store

For the maintainer: what to choose and paste in Partner Center. Nobody else signs in there. The individual developer account is open and the
name "Umbrapen" is reserved: both are done.

1. **Submission 1: a private audience, only you.** It shows whether the Store's own copy works.
2. **[Submission 2](#submission-2-testers-by-an-open-link): public, but only by its link.** Testers come from a public post. There is no way back to private.

**Don't upload yet:** [part 5](#5-before-the-upload) says what must be true first. You can prepare the draft before that, without a package.

Sources, all read on 2026-12-30: **[S]** [the first two pages](raw-sources/ms-store-submission-pages.md), **[L]**
[the other pages, pictures and certification](raw-sources/ms-store-listing-and-certification.md), **[A]**
[the agreement, the accounts and the EU](raw-sources/ms-store-agreement-and-eu.md), **[P]** [the policies](raw-sources/ms-store-policies-input-and-network.md).
`[NEEDS VERIFICATION]` means that no page that was read says it: go by what you see, and note it here.
**Never write your name, the account's address, or a value from "Product identity" into this file or a chat.**

## 1. The steps

Everything up to "Submit, and after it" is submission 1.

### What can't be taken back

| Don't | Because |
|---|---|
| Submit with **Public audience** before the Store's copy has worked for you | Private can't be chosen again after that [S]. **It is the default, so look at it again right before you submit** |
| Tick **Make this product public on** | After that date every submission is public [S] |
| Choose the category **Games** | It can't be changed to another one [S] |
| Name the group carelessly | It can't be renamed or removed, only its members can change [S] |
| Count on a recall | Once "Publishing" has begun, it can't be cancelled [L]. Installed copies stay; a fix needs a higher version number [L] |
| Count on turning the account into a company's | Not supported: that needs a new account [A] |

### Before the draft: the group

1. Partner Center: **Engage**, **Customer groups**, **Create new group** [S].
2. Name: `Umbrapen private 1`. Tick **Known user group** [S].
3. Enter one email address: that of the **personal** Microsoft account that you use in the Store on your PC. A work or school account doesn't work [S].
   Nobody else joins: testers come with submission 2, and no addresses are collected.
4. **Save.**

### Page 1: Pricing and availability

Open the app, **Product release**, **Start submission** [S].

| Field | Choose | Why |
|---|---|---|
| Markets | **Show options**, **Unselect all**, then only the country you live in. None in the EU | Decided. The EU is left out of the first release ([ADR 0004](adr/0004-release-through-the-stores-open-core-licence.md)). Adding a country later is easy; removing one cuts off the updates of whoever has the app there [S] |
| The box for future markets | Untick | Otherwise new markets join by themselves [S] |
| Audience | **Private audience**, group `Umbrapen private 1` | Nobody else sees the listing, even with its address [S] |
| Make this product public on | Leave it unticked | See above |
| Discoverability | The default, "available and discoverable" | Counts only for the group, who can then find it by searching [S] |
| Schedule | Nothing | Release dates can't be set for a private audience [S] |
| Base price | **Free** | Free while testing |
| Free trial, sale | None | There is nothing to buy |
| Organizational licensing | Untick both boxes | Only for public apps, and an old way [S] |

The choices on this page count for the private audience too [S]. **How the Store decides the market of somebody outside the chosen country is open**
`[NEEDS VERIFICATION]`: a traveller, or a PC set to another region.

**If you ever choose many markets,** untick these 34 for the EU:

- The 27 members [A]: Austria, Belgium, Bulgaria, Croatia, Cyprus, Czechia, Denmark, Estonia, Finland, France, Germany, Greece, Hungary, Ireland, Italy,
  Latvia, Lithuania, Luxembourg, Malta, Netherlands, Poland, Portugal, Romania, Slovakia, Slovenia, Spain, Sweden.
- Parts of them that the Store lists as markets of their own [S]: French Guiana, Guadeloupe, Martinique, Mayotte, Réunion, Saint Martin (French Part)
  [A], and the Åland Islands `[NEEDS VERIFICATION: that they belong to the EU]`.

### Page 2: Properties

| Field | Enter | Why |
|---|---|---|
| Category | **Utilities + tools**, no subcategory | It isn't a drawing app: you draw in another program |
| Secondary category | **Multimedia design** | People who draw look there |
| Does it access, collect or transmit personal information? | **Yes** | The iPad's name and the picture of the screen go over the home network. A desktop program needs a policy in any case [P] |
| Privacy policy | `https://umbrapen.com/privacy` | |
| Website | `https://umbrapen.com` | |
| Support contact info | `umbrapen.support@gmail.com` | The Store may show it to everyone [A]. **Never your own address** |
| Phone number and address | Leave empty | Optional for individual developers [S]. If the page insists, stop and ask |
| Display mode | Nothing | |
| System requirements | Nothing | Minimum memory and graphics were never measured. What people need goes into the listing |

**Product declarations** [S]. Look at each box, because three are ticked by default:

| Box | Choose | Why |
|---|---|---|
| Purchases without the Store's system | Untick | Nothing is sold. The page's explanation could be read otherwise, but its title says "allows users to make purchases" |
| Tested to meet accessibility guidelines | **Untick** | Only for who did all of Microsoft's list: accessible names, everything by keyboard, contrast of 4.5:1, a run of a tool such as Inspect, and the main steps with Narrator, Magnifier, On-Screen Keyboard, high contrast and high DPI. We have parts of it, and no record of all |
| Alternate drives or removable storage | Untick | Never tried |
| **Automatic backups to OneDrive** | **Untick** | It is ticked by default. The list of paired iPads with its keys must not go there, and [Privacy](../PRIVACY.md) says that it isn't backed up |
| Pen and ink input | Tick | It is about drawing with a pen |
| Generative AI features | Untick | It means what the program does, not how it was written |

### Page 3: Age ratings

A questionnaire of the rating body IARC. **It gets your publisher name and email address** [L]. Microsoft's page doesn't list the questions, so these are
the honest answers by subject `[NEEDS VERIFICATION: the real wording]`. Click the info sign beside a question if you aren't sure.

| About | Answer |
|---|---|
| Kind of app | The one for tools or utilities. Not a game, not social, not a browser |
| Violence, fear, sex, bad language, drugs, gambling | No. Umbrapen has no content of its own |
| Can users talk to each other or share things with others? | No. The picture goes only to the user's own iPad |
| Does it share the place where the user is? | No |
| Does it share personal data with others? | No. Nothing goes to us or anyone else |
| Can people buy something in it? | No |
| Does it open the internet without limits? | No, it has no browser. **But the iPad shows whatever is on the user's own screen.** If the info sign counts that, answer yes |

**Save and generate** [L]. A higher rating than you expect is no harm. Never change an answer to get a lower one.

### Page 4: Packages

1. Upload `Umbrapen-store.msix`, only with the SHA-256 that the guard printed ([how to make it](../agent/packaging/release/README.md#the-package-for-the-store)).
2. The page must show x64 and **Windows 10/11 Desktop** only. Untick the box for future device families [L]: it was never tried there.
3. A refusal because the package has no signature: stop and note the words. No page says clearly whether one is needed [L].

### Page 5: Store listing

**English (United States)** only, as in the package. Paste the texts of [part 2](#2-the-texts) and add the pictures of [part 3](#3-the-pictures). Leave short title,
sort title and voice title empty.

### Page 6: Submission options

| Field | Choose |
|---|---|
| Publishing hold | **Don't publish this submission until I select Publish now** [L]. So you choose a day on which you have time |
| Notes for certification | The text in part 2, with the date and both links filled in |
| Restricted capabilities, `runFullTrust` | The text in part 2 |

### Submit, and after it

1. Go back to page 1. **It must say Private audience, your group, Free, and one country.**
2. **Submit for certification.** It takes up to three business days [L].
3. Passed: **Publish now.** The listing is there after about 15 minutes [L]. Refused: read the report, change only what it names, and submit again.
4. Open the link under **Product identity** called "URL if your app is only visible to certain people (requires authentication)", not the ordinary one [S].
5. Install it, pair, draw, and show your screen once. It is the first copy with the Store's signature. **If it says that another firewall rule is in the way,
   stop and report it:** nobody has seen yet how Windows names such a copy.

**The likeliest reason for a refusal is that it can't be tested** (policy 10.3) [P]: without an iPad and the app, nobody can draw. The notes, a film and, if there is
one, a TestFlight link are the answer. The film alone may not be enough.

### Submission 2: testers by an open link

**Only after** the Store's copy has worked for you, TestFlight has a public link, and the list [before submission 2](#before-submission-2) is done.
**The TestFlight link may take time:** Apple may review a build before anyone outside can join ([step 18](native-app-plan.md#18-testers-in-small-groups)). So send the
build to Apple first, and start this submission when the link works.

1. Decide the markets again: one country, or more, none in the EU ([open](#still-open)). Do this before the post.
2. Start a new submission. Everything stays as it was but for page 1:

   | Field | Choose |
   |---|---|
   | Audience | **Public audience.** From here there is no way back: "you can't choose **Private audience** in a later submission" [S] |
   | Discoverability | **Make this product available but not discoverable in the Store** |
   | Below it | **Direct link only: Any customer with a direct link to the product's listing can download it, except on Windows 8.x.** Not "Stop acquisition" |

3. Fill in the notes again: a new date, and the TestFlight link. Certification may look at it anew [S].
4. **Submit for certification,** then **Publish now** on a day with time.
5. Open the ordinary link of the listing in a private window, and install from it once. Then write the post, with both links: the Store's and TestFlight's.

**What the link means.** Whoever has it can see the listing, with your publisher name, and install the program. It isn't found by searching in the Store, but the link can be
passed on, and other programs may find it [S]. Microsoft advises a private audience for a small, controlled group [S]; you chose the open link so that nobody has to give an address.

**The number of testers is limited on the iPad's side:** TestFlight's public link takes 10 people, then 50, then it is open. The Windows program does nothing without the app.
Apple's help page "Invite external testers" (App Store Connect Help, read on 2026-12-30 [through a summary](raw-sources/apple-testflight-public-link.md)) says of the limit: "Enter a
number between 1 and 10,000". It can be changed later, the link can be turned off, and conditions for the device and its system can be set: here an iPad with iPadOS 26 or later.
A limit by country isn't mentioned there.

**To stop:** **Make app unavailable** on the app's page. New people can't get it within a few hours [S]. Installed copies stay, so also stop the build in TestFlight.

## 2. The texts

The words are the website's where it has them. If you change one, change it there too.

### Short description

**Approved by the maintainer on 2026-12-30.** At most 270 characters show [L].

```text
See your PC's screen on your iPad and draw right on it with Apple Pencil. Your PC gets a real pen, with pressure and tilt. Works only together with the Umbrapen app for iPad, on your home network.
```

### Description

**Approved by the maintainer on 2027-01-01, word for word.** What it depends on must stand at the beginning (policy 10.2.4) [P]. No web addresses in it [L].

```text
Umbrapen shows your PC's screen on your iPad, and you draw on it with Apple Pencil. You need two halves: this program on your PC, and the Umbrapen app on your iPad. Neither works without the other.

Your PC gets a real pen, with pressure and tilt. Umbrapen isn't a drawing app: you draw in a program on your PC, and your drawing stays there. The iPad's screen can also stay dark while you look at your monitor, as with a drawing tablet.

HOW TO START
1. Open Umbrapen on your PC and choose "Show the code".
2. Scan the code inside the Umbrapen app on your iPad.
3. When your iPad says it's waiting, choose "Allow" on the PC.
4. Draw in a program that works with Windows Ink.
5. To see your PC's screen on the iPad, choose "Show my screen on it" on the PC and answer the question.

BEFORE YOU SHOW YOUR SCREEN
- The iPad shows everything on your main monitor, live: also messages, notifications and passwords that can be read there. Umbrapen can't hide single windows.
- Whoever holds the iPad can see it and use your PC.
- People near you can see the iPad too.
- People in a call, or who watch a recording, don't see the sign that an iPad is watching. Tell them. The iPad also shows what they show you.
- It is off until you start it on the PC. "Stop" on the sign ends it. Ctrl+Alt+P ends it and pauses the pen, unless another program uses these keys.

WHAT YOU NEED
- A PC with Windows 11
- An iPad with iPadOS 26 or later, and an Apple Pencil that works with it
- The Umbrapen app on the iPad
- Both on the same home network, not a guest network or a phone's hotspot. In Windows it must be set to "private". A VPN can block the connection.

WHAT WE TESTED
One iPad so far: an iPad Air (3rd generation) with the first Apple Pencil. On the PC, Krita on Windows 11. Other iPads and Pencils should work, but we haven't tried them. That Pencil can't show where it is before it touches, so hovering is untested.

PRIVACY
No account, no ads, no tracking. Your iPad and your PC talk to each other over your home network. What you draw and the picture of your screen are encrypted on the way. Umbrapen itself sends nothing to us.

PRICE
Free while we're testing. We plan to charge for it later, once the features are finalized and the app is stable.

To remove Umbrapen, uninstall it in Windows' settings, under Apps.
```

### Product features

One field each, without bullets [L].

```text
See your PC's main monitor on your iPad, after you allow it on the PC
Draw on it with Apple Pencil: your PC gets a real pen, with pressure and tilt
Draw in programs that work with Windows Ink
Or leave the iPad's screen dark and look at your monitor, as with a drawing tablet
Pair by scanning a code, and allow each new iPad on the PC
Light touch, Steady hand and bigger buttons, set in the iPad app
Encrypted between your iPad and your PC. No account, no ads, no tracking
```

### What's new in this version

**Leave it empty the first time** [L]. For later versions: "Fixed: ..." and "New: ...", one line each, in the words that people see on the screen.

### Keywords

Seven at most. No prices and no names of other products [L], so neither "iPad" nor "Apple Pencil".

```text
pen tablet
drawing tablet
draw on screen
screen mirroring
pen pressure
stylus
digital drawing
```

### Additional system requirements

Under **Minimum hardware**, one field each. Leave **Recommended hardware** empty.

```text
iPad with iPadOS 26 or later, with the Umbrapen app
Apple Pencil that works with that iPad
PC and iPad on the same home network, set to "private" in Windows
To show the screen on the iPad: a main monitor that isn't rotated
```

### Copyright and trademark info

At most 200 characters [L].

```text
iPad and Apple Pencil are trademarks of Apple Inc. Windows is a trademark of Microsoft. Neither company made, sponsors or endorses Umbrapen.
```

**Additional license terms** and **Developed by:** leave both empty. "Published by" shows your publisher name in any case [L].

### Explanation for runFullTrust

```text
Umbrapen is a desktop program (.NET, WPF). It turns a paired iPad into a pen for this PC. It declares runFullTrust because it is a packaged classic desktop app that runs at medium integrity, and because its main functions need Win32 calls that work across programs:

1. Pen input: CreateSyntheticPointerDevice and InjectSyntheticPointerInput pass on the pen's place, pressure, tilt, eraser and pen button, so that the user can draw in the drawing program of their choice.
2. Undo and redo, and no other shortcut: SendInput sends Ctrl+Z or Ctrl+Shift+Z, only when the user taps that button on the iPad, or taps with two or three fingers. The iPad sends which button or tap it was, never a key.
3. Showing the main monitor on the iPad: Desktop Duplication, only after the user says yes to a question on the PC. A sign on the monitor shows that it is on. No pictures are saved.
4. A global shortcut (Ctrl+Alt+P) and an icon near the clock, so that the user can pause the pen at any time.

How the user stays in control: an iPad must scan a code from the PC's window, and the user must choose "Allow" on the PC. The connection is encrypted.

Network: the package declares one inbound firewall rule, TCP port 47810, for private networks only. The port is closed when the program starts. It opens only after the user chooses to add or connect an iPad, and closes again if none connects, after 10 minutes at the latest. The program turns away senders from outside the user's own network.

It does not run as administrator, install a driver or a service, start by itself when the user signs in, or download code.
```

### Notes for certification

Fill in the date and the links, or delete the line of a link that you don't have. Customers don't see this text [L].

```text
Date: [DATE]

Hello, and thank you for testing Umbrapen.

Umbrapen for Windows works together with the Umbrapen app on an iPad with an Apple Pencil. Without them you can check the program itself, but not the drawing. There is no account and no password.

Film of everything together, on a real iPad and PC: [LINK]
The iPad app, if you have an iPad with iPadOS 26 and an Apple Pencil: [TESTFLIGHT LINK]

WHAT YOU CAN CHECK WITHOUT AN IPAD
1. Start Umbrapen. It says "Add your iPad".
2. Choose "Show the code". A QR code appears. It works for 2 minutes; then the window says that the code has expired and offers a new one.
   The PC must be on a network that Windows calls "private". On a public network, with a VPN, or in some virtual machines, Umbrapen says why it doesn't connect. That is intended: it opens its port only on a home network.
3. Choose "Report a problem". You see the whole text of a report. Nothing is sent; the user copies it.
4. Close the window. Umbrapen keeps running, with an icon near the clock. Right-click it for "Open Umbrapen", "Pause" and "Quit". Ctrl+Alt+P also pauses.
5. Uninstall it in Settings, Apps.
If you take screenshots: while the code or a question shows, and from the question about showing the screen until that is over, Umbrapen asks Windows to keep its own window out of captures, so the window may be missing in them. That is intended.

WHAT YOU CAN'T CHECK WITHOUT AN IPAD
- The question "Allow this iPad to use the pen?"
- Drawing with pressure and tilt in other programs
- Showing the PC's screen on the iPad, with its question and its sign
The film shows all three.

WITH AN IPAD
Put both on the same private network. Scan the code inside the app, choose "Allow" on the PC, and draw in a program that works with Windows Ink. Then choose "Show my screen on it" on the PC. Please close private windows first: the iPad shows the whole main monitor.

Questions: umbrapen.support@gmail.com
```

**The film** (an idea; at most 2 minutes, one take, without cuts where the pen draws). iPad and monitor are both in the picture:

1. Start Umbrapen, "Show the code", scan it in the app, "Allow".
2. Draw in an empty picture: light, then hard, then with the Pencil tilted.
3. "Show my screen on it", the question, the yes. Draw on the iPad's picture. Show the sign.
4. "Stop" on the sign, then Ctrl+Alt+P: the pen does nothing.

Film a Windows account made for this, with a made-up name, notifications off and an empty desktop. No face, no post, no router, no reflection, no sound of the room. Show no page with
addresses. Put it online only after the code has run out. Where it goes is your choice; a page on umbrapen.com that nothing links to avoids an account with your name.

## 3. The pictures

**Made by code** (2027-01-01): screenshots 2 to 5 and the app tile. **Still to make:** screenshot 1, a drawing, which comes later. Made-up content only, and no file names, taskbar icons, notifications, codes or iPad names that are real.

**How to make them.** From the repository root, on Windows:

```bash
dotnet build agent/tests/App.Tests -c Release
agent/tests/App.Tests/bin/Release/net10.0-windows/Umbrapen.App.Tests.exe -method "*Every_page_shows_its_texts_in_both_themes"
python agent/icons/make_icons.py --tile agent/tests/App.Tests/bin/Release/net10.0-windows/pages
```

They are then in `agent/tests/App.Tests/bin/Release/net10.0-windows/pages/`, never committed: `store-2-ready.png`,
`store-3-question.png`, `store-4-add.png`, `store-5-report.png` and `store-tile-300.png`. The files that end in
`-window.png` are only checks; don't upload them. The test draws Umbrapen's own pages in the light look, 1.75 times as large, on a plain
ground, without opening a window and without the Windows title bar ([the code](../agent/tests/App.Tests/WindowModelTests.Store.cs)).
Only a release build draws them, because a development build's pages have more on them. The Windows build number in
the report is made up.

**Approved by the maintainer on 2027-01-01:** screenshots 2 to 5, their captions and the app tile, with the "What
happened?" box of 5 empty.

| Picture | What the Store asks [L] | Ours |
|---|---|---|
| Screenshots | At least 1, at most 10; 4 or more suggested. PNG, 1366 x 768 or larger, at most 50 MB. The important part in the upper two thirds. No added logos or slogans | Five, each 1920 x 1080, below |
| App tile icon | 300 x 300 PNG, "strongly recommended" | The approved icon, from the same shapes as the package's logos |
| 16:9 Super hero art | 1920 x 1080 PNG, optional. No text, no name, no user interface, no recognisable device | Later, for the public release: one plum stroke with its shadow |
| Trailer | Optional, MP4 or MOV, 1920 x 1080, 60 seconds or less, with a PNG of the same size and a title | Later, cut from the film |
| Poster and box art, Xbox | For games and Xbox | None |

The five screenshots, with their captions (at most 200 characters each):

1. A made-up drawing in a drawing program, full screen. "Your main monitor. The iPad shows it too, after you allow it on the PC."
2. Umbrapen's window with "Ready to draw". "Your iPad is connected, and the pen draws."
3. The question "Show your screen on this iPad?". "You decide on the PC each time, and read what the iPad will see."
4. The first page, "Add your iPad". "Pair by scanning a code. You also need the Umbrapen app on your iPad."
5. "Report a problem" with a made-up report. "You read a report before you send it. Umbrapen never sends one by itself."

- **While the screen is shown, a screenshot has neither the sign nor Umbrapen's window** ([ADR 0016](adr/0016-live-mirroring.md),
  [help](showing-your-screen.md#how-to-see-that-it-is-on)). So 3 comes from the program's own tests, and the sign is seen only in the film.
- Never show a real pairing code.
- A drawing program's own window shows its name and icon. Crop to the canvas, or use one whose terms allow the picture.

## 4. What the maintainer decides

### Decided on 2026-12-30

| Question | Decision |
|---|---|
| Version number | **1.0.0**, as in `agent/Directory.Build.props`; the package makes 1.0.0.0 of it. Every later upload gets a higher one |
| Category | **Utilities + tools**, and Multimedia design as the second. It can be changed later |
| Markets | **Only the country the maintainer lives in,** none in the EU ([ADR 0004](adr/0004-release-through-the-stores-open-core-licence.md)) |
| Who is in the private group | **Only the maintainer** |
| Testers | **They come from a public post, by an open link** (submission 2). No addresses are collected |
| Terms | **Microsoft's standard ones:** the field stays empty. They say "as is", and forbid taking the program apart; for the source Apache-2.0 still holds. Whether they meet what .NET's license asks is a reading, not advice ([open point](release-listener-plan.md#open-for-the-maintainer-the-terms-of-what-the-release-brings-along)) |
| Backups to OneDrive, and the accessibility box | **Both unticked** |
| Short description | **Approved as it stands in part 2** |
| Long description | **Approved word for word on 2027-01-01,** as it stands in part 2 |

### Still open

| Question | Recommendation |
|---|---|
| Are testers from more than one country wanted? | **Decide before the post.** With one country, readers elsewhere may be turned away by the Store, and how it decides that is `[NEEDS VERIFICATION]`. Try it with submission 1, or say in the post which country it is for |
| Kind of account | **Keep the individual one while it is free.** Microsoft wants a company account for whoever acts "in relation to" their trade or profession [A]. The listing says that we plan to charge, so decide this before any price, best with a lawyer. A change means a new account |
| The name that people see | "Published by" shows the account's publisher name, from submission 2 on to everyone with the link. If you don't want that, solve it before then |
| A TestFlight link for Microsoft's testers | **Yes, if it is possible by then.** ADR 0019 allows only you as a tester today, so it must change first |
| Date | **No fixed one.** After part 5, on a day with two free weeks behind it: a serious fix is due within 7 days |

## 5. Before the upload

`READY_FOR_STORE` in `scripts/guards/check_package.py` is off, and `package store` refuses until then. **Only your yes turns it on,** in a commit of its own with a
security review. As of 2026-12-31:

**For the switch:** the six conditions of [ADR 0012](adr/0012-when-and-where-the-agent-listens.md#the-firewall-rule-of-a-store-install)

- [x] The [short test with the iPad](own-network-check.md#the-attack-tests-package). It passed on 2026-12-30 and completes conditions 4 and 5.
- [x] Condition 6: you saw the results and said yes on 2026-12-30. The change that accepts the rule passed its security review and is merged. It also
  brought ADR 0012, [ADR 0011](adr/0011-security-model-noise-pairing-and-limits.md) and the [threat model](threat-model.md) up to date.

**From [the plan](release-listener-plan.md#6-steps) and [ADR 0020](adr/0020-what-a-release-listens-for.md#before-anyone-else-gets-a-release)**

- [x] The rest of step 20 by hand (2027-01-01, [what came out](release-listener-plan.md#what-step-20-showed)).
- [ ] What else is [open about showing the screen](release-listener-plan.md#open-before-anybody-else-gets-mirroring).
- [x] The fuzzer's long run. Nothing was found ([the run](../agent/tests/Fuzz/README.md)).
- [x] The Camera app tried once on a made-up code (2027-01-01). It offers to search the web for it.
- [x] You get .NET's notices ([how](when-a-fix-comes-out.md)), since 2027-01-01.
- [ ] Your calendar reminds you of the weekly look.

**Words that must be true on that day**

- [x] [Privacy](../PRIVACY.md) no longer says that only development builds show the screen, and says what was tried about uninstalling.
- [ ] Privacy says whether we get crash reports from the Store `[NEEDS VERIFICATION: what Partner Center shows]`.
- [ ] **A release of the website is online with the new texts:** Privacy, and that the first version will also show the screen. They are changed in the repository only
  ([how](website.md#how-a-change-goes-live)). `released: true` doesn't fit yet, because it wants both links and tells everyone.
- [x] The program has a link to the privacy policy, "Privacy" on its first page. The agreement asks for a prominent one, "such as within your App" [A].
- [x] [Troubleshooting](troubleshooting.md) says what to do about the firewall with a copy from the Store.

**The package**

- [ ] `identity.local.json` is filled in, only on your PC. The publisher has the form that the guard expects.
- [ ] The full check passed for exactly this commit, and the commit has its tag.
- [ ] The Windows App Certification Kit found nothing. Microsoft runs it too [L]. Whether it takes a package without a signature is `[NEEDS VERIFICATION]`.
- [ ] The file's SHA-256 is the one that the guard printed.
- [x] The long description is approved (2027-01-01).
- [ ] The film, the pictures and the group are ready.

### Before submission 2

- [ ] The Store's copy has worked on your PC, also through one update. That update is also the trial of
  [shipping a fix](when-a-fix-comes-out.md), so follow those steps as if it were urgent.
- [ ] ADR 0019 allows testers other than you (the app's plan, [step 18](native-app-plan.md#18-testers-in-small-groups)), and TestFlight's public link works.
- [ ] **The website says that Umbrapen is out, and is online before the post:** both store links and `released: true` in `site/settings.ts`, and "It is not released
  yet" gone from the start of [Privacy](../PRIVACY.md) ([how](website.md#how-a-change-goes-live)). Both links must work by then.
- [ ] The link's limit is set to 10 before the post, and its conditions to an iPad with iPadOS 26 or later.
- [ ] The icons without a plate are in the package ([why](../agent/packaging/release/README.md#what-is-in-it)).
- [ ] The markets are decided, and the post says which countries it is for.
