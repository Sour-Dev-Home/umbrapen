# Umbrapen prototype page

The page the iPad's Safari will use to send pen samples to the Windows agent. It draws what the pen does, builds the
protocol's frames and, when opened with the code the PC shows, pairs and sends them over a WebSocket on `/pen`
(spec-v0 §5). Without a code it only draws. The agent's listener doesn't exist in this branch, so the connection has
only been tested against a fake agent. Keys are kept in memory: reloading the page needs a new code.

Needs Node (the versions in `package.json`) and the pnpm version named there. From the repository root, in Git Bash:

```bash
bash scripts/check.sh web
```

To look at the page on this computer, in this folder: `pnpm install --frozen-lockfile`, then `pnpm dev`. It listens on
localhost only, so an iPad can't open it yet. A mouse or a finger draws nothing: only a pen does.

## Known gaps

This page is a development tool that the native app replaces (ADR 0011), so these stay open. Neither should affect an
Apple Pencil 1 on an iPad Air 3, which has no barrel button and no hover:

- **A lost pen-up, then a touch that starts with the barrel button held:** the new touch is ignored until the old
  stroke is cancelled, 10 s after its last event.
- **A late `pointerleave` from an earlier touch while another pen hovers:** the PC sees the pen leave until its next
  movement.

Not tried yet: Safari on an iPad, and the C# agent over a real socket.
