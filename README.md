# Umbrapen

Turn an iPad and Apple Pencil into a real Windows pen tablet: pressure and tilt reach Windows as a pen (not a mouse),
with low latency. The iPad's screen can stay dark, so it works like a drawing tablet, or show the PC's screen under the pen.

**Hover is untested.** The protocol carries it for iPads and Pencils that have it, but so far everything was tried on one iPad
without it: an iPad Air (3rd generation) with the first Apple Pencil.

**Status: in development, with nothing to install yet.** The Windows side is in [`agent/`](agent/), the iPad app's shared
core in [`swift/`](swift/), and the page that stands in for the app during development in [`web/`](web/).
- [ADRs](docs/adr/) record the decisions so far.
- The wire protocol draft is [`docs/protocol/spec-v0.md`](docs/protocol/spec-v0.md).
- [`docs/reference/target-apps.md`](docs/reference/target-apps.md) lists which drawing and whiteboard apps the
  approach reaches.
- [`docs/security-summary.md`](docs/security-summary.md) summarises the audit of the development toolchain.

## How it will work
- An iPad app captures Apple Pencil input (pressure, tilt, and hover where the iPad has it) and sends it over the local
  network, later also over USB.
- A Windows agent injects it as a real pen through Windows' synthetic pointer API. Apps that read Windows Ink see a pen.

## Windows Firewall
A copy from the Microsoft Store will bring its own rule for Windows Firewall. For any other copy, the firewall keeps your iPad out
until an administrator of the PC lets it in, once: follow [the steps for Windows Firewall](agent/README.md#windows-firewall). What
Umbrapen's messages about it mean is in [troubleshooting](docs/troubleshooting.md).

## Help and privacy
- Something doesn't work: [troubleshooting](docs/troubleshooting.md).
- What is stored and sent: [privacy](PRIVACY.md).
- Help from a person: [support](SUPPORT.md).

## How this project is built
Much of the code and documentation is written with AI assistance (Claude), under the maintainer's direction. Each
design decision is recorded by a person in an ADR, and every change is checked by commit guards and CI:
- no personal data or local paths;
- no signing material;
- gitleaks.

See [`docs/harness-plan.md`](docs/harness-plan.md).

## Licence
- [Apache-2.0](LICENSE), except three development-tooling files (two under `.claude/`, plus
  `docs/agents/brief.md`), which are GPL-3.0 (see
  [`CREDITS.md`](CREDITS.md) and [`LICENSES/GPL-3.0.txt`](LICENSES/GPL-3.0.txt)), and the font Gabarito, which is
  [OFL-1.1](agent/src/App/Fonts/Gabarito-OFL.txt).
- The iPad app's user-interface shell will live in a separate repository (ADR 0005).

## Security
See [`SECURITY.md`](SECURITY.md).
