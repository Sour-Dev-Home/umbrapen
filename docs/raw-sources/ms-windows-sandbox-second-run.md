- URL: none; the second run of the kit in `agent/packaging/sandbox/`, and what was tried on the PC afterwards
- Read: 2026-12-30
- Licence: facts only, nothing copied
- Commit: the coordinating session says that the kit was made from our own c34135f. The results don't name it, so they can't prove it. The test
  package's SHA-256 begins with 5f3cfe4ac5b5

**Not a web page.** Windows 11 (10.0.26300).

## What the run answered

- `uac=off` and `user.way=other-user`: the task with few rights had administrator rights all the same or didn't work, and the second user had none
  (`user.administrator=no`, with its control).
- `pen=made`: Windows let that user make a pen device in the Sandbox.
- That user could install the package, and the firewall rule was the expected one. Nothing started by itself.
- **The last line was `idle.autostart.control=2`.** Neither `start.program` nor `end` came. So something failed while the made-up entry was removed, while
  Umbrapen was started, or while its window was looked for. The reason stood only in the black window, and nobody noted it.

## Tried on the PC, as the user who was logged on

With Windows PowerShell 5.1 and an installed package of Microsoft's, PowerShell:

- The worker's own way to start a program (`Process.Start`, `UseShellExecute` off, working directory `%SystemRoot%`) starts the package's `pwsh.exe` from its
  file. So neither the code nor the working directory is wrong for a user who is logged on.
- Asked for the right to execute that same file, Windows refuses (`UnauthorizedAccessException`). The controls: it gives the right to read it, and the right
  to execute `cmd.exe`. The file's list of rights gives ordinary users reading, and executing only when `WIN://SYSAPPID` names the package. So a
  plain start of such a file works only because Windows does something more for it.
- When `Process.Start` fails, PowerShell wraps the error, and the number that the worker reported was always the wrapping's, `0x80131501`.

## The third run: the reason

On the same day, with a kit from b2937a6, as the coordinating session passed it on; its results weren't read for this page. It stopped at the first start with
`stopped.step=8`, `stopped.why=order-error`, `stopped.number=00000005`, and the window said "Access is denied". `user.way`, `pen`, the installation, the rule and `idle.*`
were as in the second run.

**So Windows didn't let the second user, logged on by `CreateProcessWithLogonW`, start the installed program from its file.** That the file's list of rights (above) is the
reason fits, but Windows gave only the number. The ways that the kit tries since then are in
[another file](ms-windows-start-as-an-ordinary-user.md#starting-the-installed-program).
