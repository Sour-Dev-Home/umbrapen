# 0008. The product is named Umbrapen and lives in the Sour-Dev-Home organization

- Status: **Accepted** (2026-12-21, by the maintainer)

## Context
ADR 0006 needs a name before scaffolding: it appears in the repository URLs, the Swift package URL, the C# namespaces
and the bundle ID. "pen-tablet" was a working name.

## Decision
- **Name: Umbrapen** ("shadow pen": a pen on an iPad whose screen stays dark).
- **Owner: the `Sour-Dev-Home` GitHub organization.**
- **Repositories (ADR 0005):** `Sour-Dev-Home/umbrapen`, public later, and `Sour-Dev-Home/umbrapen-app`, private. Both
  are created private.
- **Code identifiers:**
  - C# root namespace `Umbrapen`;
  - Swift package and module `Umbrapen`;
  - bundle ID under a reverse-domain prefix to be chosen with the domain `[open]`.
- **Store name:** "Umbrapen for iPad", in the form Apple's trademark guidelines allow (`apple-trademark-guidelines.md`).

## Evidence (2026-12-21)
- **GitHub:** `gh search repos umbrapen` found 1 unrelated repository. As a control, `penumbra` hit 100.
- **App Store:** the iTunes Search API (US) found no app named Umbrapen. As a control, "penumbra" found 3 apps of that
  name.

## Not yet checked (before any public or paid launch)
- the USPTO and EU trademark registers;
- domain names;
- App Stores outside the US.

A conflict found there reopens this ADR. The cost of a rename grows with each release.

## Consequences
- The local folder and working name `pen-tablet` stay until the repositories are created; files are then renamed in
  one change.
- Rejected:
  - **Penumbra and Nibline:** existing App Store apps.
  - **Tabula:** a crowded name.
  - **Cerapad:** closeness to "iPad", and "Cera" is used by other brands.
  - **Slatewise:** plain.
