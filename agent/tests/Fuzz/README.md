# The fuzzer

It changes inputs again and again, keeps those that reach new code, and looks for one that breaks a rule. ADR 0011
(condition 3) asks for it before any public release. SharpFuzz counts what the code reaches, libFuzzer makes the inputs
([how they work](../../../docs/raw-sources/sharpfuzz-and-libfuzzer-dotnet.md)). It needs Docker and nothing else:

```
bash scripts/fuzz.sh                             every target, 60 seconds each
bash scripts/fuzz.sh --seconds 3600 session      one target for an hour
bash scripts/fuzz.sh --release                   the code as a release has it
```

**When:** the short run after a change to `src/Core/Protocol`, `src/Session` or what they call. An hour for each target now
and then, and before a public release, also with `--release`. It is neither in `check.sh` nor in GitHub's workflows, so
nobody is told when it wasn't run.

| Target | What it feeds, and what must hold |
|---|---|
| `message` | Any bytes to the decoder, as they are and with the right version and length. It never throws, a broken header is named as such, values are in range, what was read is written as the same bytes, and little memory is reserved. Whether a broken body gets the right error is left to the vectors |
| `envelope` | Sealed packets with any counter, session and content, altered ones, the agent's own sent back, and junk. The ones that count are those of a second, simple replay window |
| `picture` | The same for the picture connection, where each counter must be the next one |
| `tiles` | What is inside those packets, for a client that takes tiles: whole pictures and tiles, one after another. Nothing throws, what was read is written as the same bytes, and a canvas takes exactly the pieces that a simple model takes: those that lie on it and never overlap |
| `handshake` | First packets from a stranger, from a client with the secret, altered, and with a chosen public key. Only a right one gets an answer, and the client can finish with it |
| `pairing` | One or two devices that saw the QR code, with the whole server. They never move the pen, their names are safe to show, and only one is saved, after the user's yes and its own answer |
| `session` | Up to 40 steps with a made-up key, with the whole server and the pen's logic: messages, altered and repeated packets, time, lost connections, a locked PC, another device. The pen always comes up, and stays away while the PC is paused or locked; a refused packet changes nothing |

A tag or a length field would stop nearly every changed input. So the targets seal packets and write lengths themselves,
and the changes land inside. The starting inputs are the [shared vectors](../../../docs/protocol/vectors) and a few
sequences from `Seeds.cs`. Every run begins with those again, not with what an earlier one found.

**The result:** `edges` counts the pairs of places in our code that the inputs reached, with the starting inputs and at the
end; `features` is libFuzzer's finer count. A run fails when something was found, when nothing was instrumented and when
the features didn't grow. Logs and inputs are in `.build/fuzz/`.

**After a finding,** the input is there as `crash-…` or `timeout-…`:
1. `bash scripts/fuzz.sh --replay TARGET FILE` shows what fails, and `--reduce` looks for a smaller input.
2. Don't describe a fault that isn't fixed in anything that is committed or public. Tell the maintainer.
3. It becomes a normal test that fails without the fix, and an invalid vector when the decoder must refuse the message
   (spec-v0 §9).

**The long run before the first release:** on 2026-12-30 and 31, on the code of main `bf99510`, an hour for each of the 7 targets, first with `--release` and then
without. Nothing was found, in about 139 million inputs with `--release` and 141 million without. `src/Core` and `src/Session` were the same as on main
`8e45669`, but for one new number for the event log (`LogEvent`). After a later change to them the last release's run doesn't count for the new code.

**What to know:**
- The project isn't in `Umbrapen.slnx`: no normal build, format check or lock file check restores it, and only the script
  finds out that a change broke it. `check.sh` still wants its lock file. The instrumented copies exist only in the image.
- The container has no network, 2 processors and 2 GB, can't change the sources, and writes to its result folder alone.
- It sees which code ran, not what was compared. A fault that needs several exact bytes is found one byte after another,
  slowly. Tried on 2026-12-24 with made-up faults in a copy, from the times and counts in its `log.txt`: behind 2 exact bytes of a pen frame, 4 minutes (3.3 million runs); behind 4,
  not in 10 minutes. In `session`, which does about 400 runs a second, a fault that needed two locks of the PC, a wanted
  view and then a touch took 3 minutes. **The usual 60 seconds would have found none of these three.** `PASSED` means only
  that nothing was found in that time, so the long run matters.
- It runs on Linux, and the agent on Windows. One call of .NET's behaves differently there, and
  [`LinuxOnly/HKDF.cs`](LinuxOnly/HKDF.cs) evens it out.
- Keys and session ids are random in `pairing` and `session`, so a rare finding there may not repeat with the same input.
- Not covered: the web server and sockets (`src/Network`), mirroring as a whole, saved files, the page and the Swift core;
  a paired device's pen while the "Allow" question is open; and of the public keys that give no secret, all but 0 and 1.

A new or changed package: write its version in `Directory.Packages.props`, then make the lock file in a container of the
SDK image with `dotnet restore`, without `--locked-mode`, so that nothing is downloaded on the PC.
