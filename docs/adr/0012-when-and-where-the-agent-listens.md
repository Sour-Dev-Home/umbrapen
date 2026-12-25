# 0012. When and where the agent listens

- Status: **Accepted** (2026-12-22, by the maintainer)
- Deciders: the maintainer
- Builds on: [0010](0010-transport-websocket-then-udp-then-usb.md) and
  [0011](0011-security-model-noise-pairing-and-limits.md), whose conditions still apply
- Facts: [`docs/raw-sources/windows-network-category-and-firewall.md`](../raw-sources/windows-network-category-and-firewall.md)

## Decisions

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| When it listens | **Only when needed:** from "Add iPad" until the code expires, the user cancels or pauses, or the iPad has been gone for 2 minutes | The whole time it runs | The iPad can't start a connection by itself. The Safari page forgets its key when it reloads, so it needs a new code anyway | The native app, which remembers its key |
| After a pause (added 2026-12-22, by the maintainer) | **Resuming opens the port again, for up to 2 minutes,** when an iPad was connected at the pause. It comes back with the key it has, without a new code or Allow | A new code after every pause, as first built | "Add iPad" is no longer the only thing that opens the port: the pause shortcut, the tray menu and the window's button do too | — |
| At the start and on "Connect iPad" (added 2026-12-22) | See [0018](0018-waiting-for-a-paired-ipad.md) (Proposed): **10 minutes, for iPads that are already paired.** Every other condition here still applies | — | — | — |
| On a public network | **It doesn't listen.** The window says so, with a button that opens Windows' network settings | Changing the setting for the user: it affects the whole PC | One step more | — |
| Windows Firewall | **A script that the user reads and runs once as administrator.** It allows only the agent's program, one TCP port, private networks and the local subnet. A second script removes the rule | Windows' own pop-up | A manual step until there is an installer | The installer does both |

## Consequences

- **The rule must exist before the first listen.** When the user cancels Windows' pop-up, or isn't an administrator,
  Windows creates block rules, and those win over an allow rule. The agent therefore checks for its rule first, and
  doesn't listen without it. Reading the rules needs no administrator rights (`FirewallTests`, 2026-12-22).
- **With several private networks it doesn't listen,** and the window asks the user to disconnect the others. A choice
  in the window can come later.
- **The agent binds to one address,** that of the adapter on the private network, and never to all of them. A VPN can
  hold the PC's default route, so the default route alone doesn't tell which adapter the iPad can reach.
- **After a pause** the port opens only on the address and subnet it had, after the same network and firewall checks,
  and only for an iPad that is still paired. However long the pause was, another private network that gives the PC the
  same address isn't noticed. Another paired device can connect in that time too. An iPad that wasn't
  back yet when the user paused again may still come back after the second pause.
- Windows' category says nothing about which ports the firewall leaves open, so both are checked.
- Tests listen on the loopback address only.

## Open: the firewall rule of a Store install (2026-12-25, not decided)

**The problem.** A package's manifest can ask for a firewall rule, but such a rule has no field for who may connect
([`ms-msix-firewall-and-startup.md`](../raw-sources/ms-msix-firewall-and-startup.md)). So a Store install would lack the limit
to the local subnet that this ADR and ADR 0011 ask of the rule, unless Windows itself fills in LocalSubnet, which no page
says `[NEEDS VERIFICATION]`. Not known either: whether Windows makes the rule when a user without administrator rights
installs the package `[NEEDS VERIFICATION]`.

**What the program does itself, in a development build.** A release has no listener yet: the code that starts it is inside
`#if DEBUG` (`agent/src/App/ConnectionParts.cs:35-46`). The listener closes every connection whose sender isn't on the local subnet
(`agent/src/Network/PageListener.cs:230`, with `agent/src/Network/LocalSubnet.cs:42`), before it handles anything it sent. The
subnet is that of the one adapter it listens on (`agent/src/App/ConnectionParts.cs:41`). But Umbrapen also refuses to listen behind a
rule that is wider than the local subnet (`agent/src/Platform/Firewall.cs:47-50`), so **as it is, it would not open its port with the
manifest's rule.**

| Option | What it costs |
|---|---|
| **Accept the wider rule,** in the private profile and for the one port, because the program checks the sender too. **Condition:** the release's own listener, which doesn't exist yet, makes the same check, with a test | One of two layers. An IPv4 sender that is routed to the PC, from another subnet or through a VPN, gets as far as Windows' network code and Kestrel's accept before the program closes the connection. ADR 0011's condition and `Firewall.IsNarrow` change |
| **Ask for administrator rights,** to make the narrow rule | An administrator prompt, and a small program with those rights to secure. Not only once: the Store's folder has the version in its name, so a rule for the program's path stops fitting at each update. The Store doesn't take "apps that require elevation for any part of their functionality" ([`ms-msix-app-data-and-processes.md`](../raw-sources/ms-msix-app-data-and-processes.md)) |
| **Another way to install:** our own installer, which makes the narrow rule | What ADR 0004 rejected: a paid certificate, warnings at first, and updates of our own to secure |

The first option looks like the one to examine first, because the second may not pass the Store's review.
