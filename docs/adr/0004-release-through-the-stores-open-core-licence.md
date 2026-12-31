# 0004. Release through the two stores, update without a custom updater, open-core licensing

- Status: **Accepted** (2026-12-21, by the maintainer). Not legal advice: this summarises what the sources say. Anything marked as a
  counsel question needs a lawyer before a paid launch.
- Deciders: the maintainer

## Context

The product may be sold. It has two halves that ship through different stores on different schedules. It contains
encryption. It's a portfolio piece. Much of its code will be AI-written. The maintainer's rules forbid publishing
personal details. Sources are in `docs/raw-sources/` (file names below).

## Decision

### Release and update channels

| Decision | Chosen | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| iPad channel | TestFlight beta, then the App Store with **phased release** (1, 2, 5, 10, 20, 50, 100% over 7 days; pausable; `apple-phased-release.md`) | Ad-hoc/sideload distribution | Apple review time on every release | — |
| Windows channel | **Microsoft Store MSIX**: the Store re-signs it (no certificate to buy), auto-updates it, offers **package flights** for testers and **gradual rollout** (`ms-code-signing-and-artifact-signing.md`, `ms-package-flights.md`). The pen works from such a package ([tried on 2026-12-25](../store-package-test.md)); its firewall rule is open ([ADR 0012](0012-when-and-where-the-agent-listens.md)) | Our own installer plus updater: a custom update channel is the biggest supply-chain target (the private Phase 0 audit) | Store certification delays; Windows users without the Store | Users ask for a non-Store build: add GitHub Releases signed with Artifact Signing (~$9.99/month, US/Canada individuals, paid Azure subscription) |
| Release builds | Tag → CI → **macOS runner** for the iPad build, Windows runner for MSIX, both attested | A build from the dev machine (it holds the xtool credentials) | — | — |
| Version skew | The two halves update independently. `Hello` negotiates the protocol major; **the agent supports the current and the previous major**; on a mismatch the app shows "update the PC app" (or the iPad app) | Lockstep releases (impossible across two phased stores) | Compatibility code for one older major | — |
| Bad release | **Fix forward**: pause the phased rollout or flight, ship a fix. A security fix that touches pairing **forces re-pairing** | Remote kill switch (needs a server and a phone-home, contradicts "no telemetry") | No way to disable old installs remotely | — |

### Business, commission and seller identity

| Decision | Chosen (recommended) | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Pricing | **Paid iPad app, free Windows agent** | A licence-key system in the agent (attack surface, piracy support); subscriptions (more admin, harder review) | Recurring revenue | Sustained demand for ongoing features |
| Commission | Apple: **15%** under the Small Business Program (under $1M proceeds in the prior year; new developers qualify), otherwise 30% (`apple-small-business-program.md`). Microsoft: free account; 15% via Microsoft commerce, **0%** with own commerce for non-game apps (`ms-store-account-and-commission.md`). The agent is free, so neither applies there | — | — | — |
| **Seller identity** | **Before any paid release: enrol as an organisation**, so a company name, not a person, is the seller (details kept in the private repo). Until then: **free TestFlight and beta only** | Individual enrolment: "Your name will be displayed as the seller name" (`apple-enroll-seller-name.md`), and as an EU trader your address or P.O. box, phone and email go on the product page (`apple-dsa-trader.md`). Both clash with the no-personal-details rule | The cost and upkeep of an organisation; an organisation's address is shown in the EU | — |
| EU | **Left out of the first release** (decided by the maintainer, 2026-12-30): in the Microsoft Store no EU country is among the markets ([steps](../store-submission.md)) | Distributing there as an organisation with trader details, for now | People in the EU can't get the first release from the Store | Before a paid release, or when the EU is to be added. Counsel question: is a paid indie app a "trader"? |
| Tax | Apple acts as agent or commissionaire; who collects and remits tax is per country in Schedule 2 Exhibit B, which was **not read** (`apple-tax-role.md`). Income tax is the developer's | — | — | Read Exhibit B for the seller's country before launch |

### Licence and copyright

| Decision | Chosen (recommended) | Rejected | What we gave up | Revisit when |
|---|---|---|---|---|
| Licence model | **Open core**. Public under **Apache-2.0** (it includes a patent grant): the protocol spec and test vectors, the Windows agent, the shared Swift core, the dongle firmware. **The iPad app shell stays proprietary** (private repo, paid) | **All open (MIT/Apache)**: anyone can publish the same app. **GPL**: the FSF says App Store terms are "further restrictions" the GPL prohibits (`fsf-app-store-gpl-2010.md`). **All proprietary**: the portfolio shows only a case study | Competitors can build their own iPad client on the open protocol | Clones appear, or contributions are wanted on the app |
| Contributions | **A CLA or DCO** before accepting outside code, so the maintainer can still ship the code in the paid app | Accepting PRs with no terms | Some friction for contributors | — |
| Borrowed harness scripts | The files adapted from metaphor-accessibility are GPL-3.0 and stay GPL (listed in `CREDITS.md`). They're dev tooling, never shipped in an app. Or the maintainer relicenses them, if they're the sole author `[NEEDS VERIFICATION: other contributors]` | — | A mixed-licence repo (stated in `README.md` and `CREDITS.md`) | — |
| AI-written code | The Copyright Office: AI outputs "can be protected by copyright only where a human author has determined sufficient expressive elements … but not the mere provision of prompts" (`uscopyright-ai-part2.md`). **So protection for largely AI-written code may be thin.** Keep the human design record (ADRs, specs, review decisions, human edits) as evidence of authorship; the proprietary part's real protection is that its source stays private | — | — | Counsel question before a paid launch |

### Store compliance checklist (each item goes into `docs/release-checklist.md`)

- **Review guideline 4.2.3(i):** an app "should work on its own without requiring installation of another app". This
  is a **review risk for a companion app**. 4.2.7 (remote desktop) needs a "user-owned host device … on a local and
  LAN-based network" (`apple-review-guidelines-excerpts.md`). Mitigation: a useful standalone mode (a pressure and
  tilt tester, a practice canvas), plus review notes with a demo video. Whether review accepts it is a judgement call.
- **2.5.1:** public APIs only.
- **2.1(a):** a demo mode needs Apple's prior approval.
- **Privacy:** a privacy policy URL is "required for all apps", and linked in-app; App Privacy details (target: no
  data collected); `NSLocalNetworkUsageDescription` (`apple-privacy-and-local-network.md`).
- **Export compliance:** the app uses its own encryption (pairing and the channel), so `ITSAppUsesNonExemptEncryption`
  is probably YES. Encryption built into the OS (e.g. HTTPS via URLSession) is exempt from documentation upload;
  "proprietary encryption is not". A US BIS annual self-classification report may be due by February 1
  (`apple-export-compliance.md`). Whether a bundled Noise library or CryptoKit counts as exempt: **NOT FOUND, a counsel
  question**. **This feeds the security-model ADR: prefer OS-provided crypto (CryptoKit on iPad, CNG on Windows)
  where it's strong enough.**
- **Trademarks:** Apple marks only in referential phrases ("for", "compatible with"), never in the product name, never
  abbreviated, no implied endorsement (`apple-trademark-guidelines.md`). So a name like "<Name> for iPad" is the
  permitted pattern, and "Pencil" stays out of the name. The trademark list was not read. Search the chosen name
  against the USPTO before launch.
- **Patents:** pen tablets and pen displays are a patented field; **not researched**. A freedom-to-operate question for
  counsel if revenue becomes material.

## Consequences

- No update infrastructure of our own: both stores sign, deliver and roll out. One fewer thing to secure.
- A paid launch has hard prerequisites: enrolment as an organisation, counsel on export classification and copyright,
  and the release checklist.
- The portfolio gets a public repo (agent, protocol, core, firmware) and a story about the business decisions.
