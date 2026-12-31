# When something doesn't work

Words in quotes are what Umbrapen shows. First check: Umbrapen is open on the PC, it doesn't say "Paused", and the PC is
awake and unlocked.

## The iPad can't find or reach the PC

1. Connect the iPad and the PC to the same home network, not a guest network or a phone's hotspot. If the app says "Allow
   the local network", allow it.
2. Read what the PC and the iPad say, and do what the tables below say.
3. On the PC, choose "Connect iPad" (a paired iPad; the PC waits 10 minutes) or "Add iPad" (a new one). If the
   window already shows "Stop waiting", the PC is waiting: just open Umbrapen on your iPad.
4. If your router or network changed, choose "Add iPad" and scan the new code.

| The iPad says | Do this |
|---|---|
| "Can't find your PC": "Open Umbrapen there and choose Connect iPad. If that doesn't help, scan a new code." | Do that |
| "Paused on your PC" | Resume Umbrapen on the PC |
| "Another device has the pen" | Close Umbrapen on the other device, or remove it on the PC |
| "Removed on your PC" | Pair again with "Add iPad" |

| The PC says | Do this |
|---|---|
| "This PC isn't on a network that your iPad can reach. Connect it to your home network and try again." | Do that |
| "Windows treats this network as public, so Umbrapen doesn't connect here. If it is your own network, set it to private and try again." | Only on your own network: press "Open network settings" and set it to private |
| "This PC has more than one connection, such as cable and Wi-Fi, or a VPN. Keep only the one that your iPad uses, and try again." | Disconnect the VPN. If the PC uses a cable and Wi-Fi together, disconnect one |
| "A device on another network tried to connect and was turned away. If it was your iPad, connect it to the same Wi-Fi as this PC and turn off the iPad's VPN." | Do that. If your iPad connects anyway, it was another device, and there is nothing to do |
| "Umbrapen can't take connections right now. Choose Add iPad to try again. If that doesn't help, restart Windows." Beside the code: "Choose Cancel, then ask for a new code." After it has expired: "Choose Show a new code to try again." | Do that |
| "Umbrapen can't take new connections right now. Add iPad would disconnect the iPad that is connected." | Go on drawing. Choose "Add iPad" only when you don't need the iPad that is connected |
| "Another connection on this PC, such as a VPN, a virtual machine or Wi-Fi beside a cable, gets in the way of your home network. Switch it off and try again." | Switch off the VPN or close the virtual machine. If the PC uses a cable and Wi-Fi together, disconnect one |
| "Umbrapen only works on a home network, and this one's addresses look different. If this is your home network, Umbrapen can't use it yet." | Somewhere else than at home: use your home network. At home there is no way around it yet: please tell us |
| "Windows didn't say clearly which network this PC is on. Try again, or restart Windows." | Try again. The same again? Restart Windows |
| "Windows Firewall doesn't let your iPad in yet. An administrator has to allow it once: see "Windows Firewall" in Umbrapen's instructions. Then try again." | **If you installed Umbrapen from the Microsoft Store, change nothing** and send us the text of "Report a problem" as [Support](../SUPPORT.md) says: a Store copy shouldn't say this. For any other copy an administrator of the PC follows [the steps](../agent/README.md#windows-firewall). Keep the firewall on |
| "Another rule in Windows Firewall is in the way. An administrator has to remove it: see "Windows Firewall" in Umbrapen's instructions. Then try again." | The same |
| "Windows Firewall doesn't let your iPad in yet. Install Umbrapen again from the Microsoft Store, then pair your iPad again. If that doesn't help, choose Report a problem." | Do that. Keep the firewall on. Send us the text of "Report a problem" as [Support](../SUPPORT.md) says |
| "Another rule in Windows Firewall is in the way. Choose Report a problem, and we'll help you." | Send us that text as [Support](../SUPPORT.md) says. Keep the firewall on, and don't install Umbrapen again for this |
| "Windows didn't say whether its firewall lets your iPad in. Try again, or restart Windows." | Try again. The same again? Restart Windows |
| "Another program uses the port that Umbrapen needs (47810). Close it, or restart Windows, and try again." | Restart Windows |
| "The network changed, so your iPad was disconnected. Choose Connect iPad. If it doesn't come back, choose Add iPad and scan the code. It stays paired." | Do that |
| "The network changed, so Umbrapen stopped waiting for your iPad. Choose Connect iPad to wait again." | Choose "Connect iPad" |
| "This copy of Umbrapen isn't complete: one of its files is missing or damaged. Please get a new copy of Umbrapen." | Install Umbrapen again |
| "Not ready for your iPad": "Windows is slow to answer right now. Your iPad can connect as soon as it does." | Wait a moment: it goes on by itself. If it stays, restart Windows |
| "Stopped waiting": "No iPad connected within 10 minutes. Click Connect iPad to try again." | Open Umbrapen on your iPad, then choose "Connect iPad" |
| "Stopped waiting": "The PC was locked, asleep or busy, or Windows asked for permission. Click Connect iPad to try again." | Answer Windows first if it still asks, then choose "Connect iPad" |
| "Stopped waiting": "The PC wasn't ready for over a minute. Click Connect iPad to try again." | Choose "Connect iPad". If it stays, restart Umbrapen |

## Pairing is refused or fails

1. Scan the code inside the Umbrapen app. Choose "Allow" on the PC only if your own iPad says "Say yes on your PC".
2. "The code has expired" (a code works for 2 minutes) or "That didn't work": press "Show a new code" and keep Umbrapen
   open on the iPad.
3. The iPad says "Your PC said no", "This code was already used" or "No answer from your PC": get a new code and scan it.
4. The PC says "The pen was just used. Press Pause, wait two seconds, then try again.": put the Pencil down, do that with
   the mouse and click again.

## The pen draws nothing

1. Check the PC's window. It should say "Ready to draw". If it says "Paused", press "Go on".
2. "Not ready to draw" with "The pen is off: Windows looks locked, or didn't say.": unlock Windows and close any question
   that asks for permission. With "The pen is off: the PC was about to sleep. It comes back within about a minute.": wait.
3. With "The pen is off: Umbrapen has fallen behind. If this stays, restart it.": close Umbrapen and open it again.
4. Lift the Pencil and draw a new stroke, also in another program. Umbrapen may not draw into a program that runs as
   administrator. [NEEDS VERIFICATION]

## The pen draws at the wrong place

1. The pen only reaches the main monitor. Put your drawing program there.
2. Press "Recenter" on the iPad's bar. If you don't see it, look under "More tools".
3. Move or zoom with your fingers to the part you want. The PC shows its edge for a moment.
4. If fingers do nothing, look under "Fingers" in the app's menu. "Turned off on your PC." means that the PC has an older
   Umbrapen with switches of its own: update it, or switch it on there.
5. After another resolution, rotation or main monitor the pen follows by itself, and the part on the iPad starts anew. If it
   still draws at the wrong place, close Umbrapen and open it again, and [report it](#report-a-problem).

## A program shows no pressure

1. In the program's tablet settings, choose "Windows Ink" (also called "TabletPC" or "Pointer Input") instead of
   "Wintab". In Krita it is "Windows 8+ Pointer Input". Restart the program if nothing changes.
2. In Krita, choose a brush that changes size or opacity with pressure.
3. On the iPad, open "Pen feel" and choose "Soft".
4. For web pages, try Chrome or Edge.

## The iPad's screen is dark

1. A dark screen can be normal: you draw on the iPad and look at the PC, as with a drawing tablet.
2. The iPad can go to sleep when it isn't connected. Wake and unlock it, and open Umbrapen.
3. Check the PC's window. If no iPad is connected, choose "Connect iPad".

## Strokes are missing

1. Lift the Pencil, wait a second and draw again. After a lock or a sleep only a new stroke draws.
2. Move closer to your Wi-Fi router.
3. Open "Report a problem". Lines such as "A stroke wasn't drawn (arrived too late)" say why.
4. Close Umbrapen and open it again. If it goes on, send a report (see below).

## The delay is high

1. Move the iPad and the PC closer to the router.
2. Stop large downloads or video calls on the same network.
3. If the PC can use a network cable, try it and turn the PC's Wi-Fi off. With both on, Umbrapen says that the PC
   has more than one connection.
4. Restart the router.

## Report a problem

1. Press "Report a problem".
2. Write what happened under "What happened?".
3. Read the text. The PC says "This is everything that gets sent. Nothing you drew is in it."
4. On the PC press "Copy", on the iPad "Share". Send it to umbrapen.support@gmail.com. See [Support](../SUPPORT.md) and
   [Privacy](../PRIVACY.md).

Found a security hole? Don't use a report. See [SECURITY.md](../SECURITY.md).
