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
