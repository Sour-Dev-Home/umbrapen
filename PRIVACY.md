# Privacy

Umbrapen has no accounts, no ads and no tracking. It is not released yet, and this page will change with it.

## What goes over the network

Your iPad and your PC talk to each other over your home network. Umbrapen itself sends nothing to us or to anyone else,
and your pen goes only to the PC whose code you scanned. The iPad sends the pen (place, pressure, tilt, eraser), taps
and buttons, how you move the drawing area and its size, which pen features it has, timing figures and its name
(normally just "iPad"), all encrypted.

While it is open, the app keeps trying to reach your PC, also on other Wi-Fi networks; it stops when you leave the app. A
random number for the pairing isn't encrypted, so on any network someone watching can recognise the iPad by it.

**"Search for my PC":** only when you tap it, the iPad knocks once at each address of the network it is on (at most 253),
without sending anything. You can do this up to 3 times in 10 minutes; closing the app starts the count again. Devices
that answer (at most 4 for each tap) get the random number above, so that your PC can recognise the iPad. One that passes
on your PC's answer can get it again. Others on this network can see the search, so use it only in your own network.
It doesn't search when it sees a VPN on the iPad. It can't see every kind, such as some that a workplace sets up, or one
that is just starting. Then the search could reach the VPN's network: its owner could see that you use Umbrapen, and
devices there that answer could get the random number, but never what you draw.

**Your PC's screen on the iPad:** after you allow it on the PC, pictures of your main monitor go
to the iPad, encrypted. Umbrapen doesn't save them. Only development builds have this so far.

## On the PC

Where the files are depends on how you got Umbrapen. Neither kind reads or changes the other's files.

- **From the Microsoft Store:** in `LocalCache\Umbrapen`, in the folder of `%LOCALAPPDATA%\Packages` that Windows made for
  Umbrapen. Microsoft says that Windows doesn't back this place up to the cloud. Uninstalling Umbrapen should delete the
  files, with every pairing and its key. **We haven't tried any of this yet:** neither that the files are there, nor that
  uninstalling deletes them.
- **Any other copy:** in `%LOCALAPPDATA%\Umbrapen`. They stay when you delete the program.

To delete everything yourself, close Umbrapen and delete what is in its folder (you then pair again). The firewall rule,
copied text and Windows' own crash reports are separate. A crash report can hold pieces of Umbrapen's memory.

| File | What is in it | Never in it | How to delete it |
|---|---|---|---|
| `devices.dat` | Each paired iPad: name, pairing date, pairing number and secret key, encrypted for your Windows account | What you draw | Removing an iPad in the "iPads" list deletes its entry |
| `settings.json` | Only if an older version left it: its switches and perhaps a pressure curve. Umbrapen no longer reads, changes or deletes it | Names, drawings | Delete the file |
| `events.log` | Times and fixed events, such as "Connected". The last 7 days, at most 256 KB; older ones are deleted while Umbrapen runs | Names, addresses, drawings, typing | "Delete log" on the report page |

Helper files ending in `.lock`, `.new` or `.unreadable` can stand beside them. `.unreadable` ones keep old keys or
settings until you delete them; removing an iPad also deletes the one with keys, or tells you if it can't. An old copy of
`devices.dat`, put back, lets removed iPads connect again. Developer test builds can also save timing files (`delay`),
`sign.json` (where on the screen you put the mirroring sign) and `umbrapen-lost-strokes.log` (when strokes were lost) there.

## On the iPad

- **Keychain:** your PC's address, the pairing number and the secret key (two sets while you change to a new code). With
  a passcode, it can't be read while the iPad is locked. It doesn't go to iCloud Keychain, and a backup restores it only
  to the same iPad.
- **Small files:** your tool bar, "Pen feel", "Steady hand", "Fingers", an older "Light touch" setting and a mark that the app was
  installed. They are in your iPad's backups, also in iCloud.
- **A log:** events with times, the last 7 days, at most 64 KB, no names, addresses or drawings. The app asks iPadOS to
  leave it out of backups. "Delete log" deletes it.

What you draw and the camera picture stay in memory only. iPadOS may keep its own crash reports. Removing the PC in the
app deletes the key, so remove the iPad on the PC too; removed on the PC, the app deletes its key once it hears of it.
Deleting the app may leave the key until you install and open it again.

## "Report a problem"

Umbrapen never sends a report by itself; you read it first and send it yourself ("Copy" on the PC, "Share" on the iPad).
It holds versions, the last 7 days of events (times, no dates, so it shows when you used Umbrapen) and what you write. The
PC adds your monitors' number, size and scaling, and how many connections it turned away since Umbrapen started, never
from where; the iPad adds its model and whether the Pencil showed pressure. Copied
text follows your clipboard settings; so do the figures from "Copy measurements" on the iPad. They also name the iPad's
network adapters, their kinds, such as Wi-Fi, whether each is on and whether it has an address (IPv4 or IPv6), and so
tell whether a VPN may be on, but never the address itself.

## Apple and Microsoft

The App Store and the Microsoft Store collect data of their own, which we don't control. If you use TestFlight, Apple
automatically collects crash logs and usage data and gives them to us, with any feedback you send. You can't turn that off
while testing.

## This website

umbrapen.com sets no cookies and has no code in it that counts visitors. It runs no scripts from others and loads nothing
from other addresses. Its one script stays in your browser: it draws the demo and puts the half for your device first.

Cloudflare delivers the pages. For that it handles data about your visit, such as your IP address, and it can show us
totals, such as how many requests and visitors there were, and, for requests that it blocked or found suspicious, the IP
address. We don't know how long Cloudflare keeps data about your visit.
Its own words are in [Cloudflare's privacy policy](https://www.cloudflare.com/privacypolicy/).

## If you write to us

Write to umbrapen.support@gmail.com. We then have your email address and what you wrote, and Google, which runs the mailbox,
stores it. We use it only to answer you and to fix the problem. We delete it at the latest 12 months after the last message,
or earlier if you ask.
