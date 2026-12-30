# The Windows package

How to make the `.msix` for the Microsoft Store. Nothing here signs, installs or uploads anything.

## A package to look at

From the repository root, in Git Bash, on a PC with the Windows SDK 10.0.26100.0:

```bash
bash scripts/check.sh package
```

It builds the release with its own .NET, searches it, packs it and searches the package. The result is
`agent/artifacts/package/Umbrapen-test.msix`, with a made-up identity. A package that the guard refuses is deleted.

## The package for the Store

**Not yet: no package may be uploaded before all six conditions of [ADR 0012](../../../docs/adr/0012-when-and-where-the-agent-listens.md),
"The firewall rule of a Store install", are met.** Until then `package store` refuses: `READY_FOR_STORE` in `scripts/guards/check_package.py` is off.

Only the maintainer, on their own PC.

1. Write `agent/packaging/release/identity.local.json`. Git ignores it. Never put its values into a chat, a commit or a log.
   The three values are in Partner Center: "Product management", then "Product identity"
   ([source](../../../docs/raw-sources/ms-msix-store-package-rules.md)).

   ```json
   {
     "name": "the package's identity name",
     "publisher": "CN=the publisher's code",
     "publisherDisplayName": "the publisher's name that people see"
   }
   ```

   The guard expects `CN=` and a GUID as the publisher `[NEEDS VERIFICATION: what Partner Center shows]`. If yours looks different,
   don't change it to fit: the guard's rule must change, with a review.

2. Commit everything, then run `bash scripts/check.sh full`. It must end with "PASSED". It records that for exactly these files.
3. In the same folder, run `bash scripts/check.sh package store`. The result is `agent/artifacts/package/Umbrapen-store.msix`,
   and the guard prints its SHA-256. Upload only a file with that SHA-256.

**The package holds the publisher's name,** so it never goes into the repository, a CI artifact or a chat.

## What is in it

- **The version** is `Version` in `agent/Directory.Build.props`, with `.0` behind it. The Store keeps the fourth number for
  itself, and the first can't be 0 ([source](../../../docs/raw-sources/ms-msix-store-package-rules.md)).
- **The manifest** is `AppxManifest.template.xml`. It has no comments, because the guard refuses them in a package.
  `scripts/guards/check_package.py` holds the same manifest a second time, value by value. So each change is made in two places,
  on purpose.
- **The firewall rule:** inbound, TCP, port 47810, private networks, this program. **It isn't limited to the local subnet,** because a
  manifest has no field for that ([source](../../../docs/raw-sources/ms-msix-firewall-and-startup.md)).
  **So Umbrapen itself has to turn away every sender from outside the own network,** as
  [ADR 0012](../../../docs/adr/0012-when-and-where-the-agent-listens.md), "The firewall rule of a Store install", decided. That ADR
  also says what must be built first. Until then a packaged Umbrapen refuses to listen behind this rule.
  On a clean Windows the test package brought exactly this one rule, and uninstalling took it away
  ([in Windows Sandbox](../sandbox/README.md#what-the-runs-showed), 2026-12-30). Whether the rule works wasn't tried: the Sandbox had no network.
- **Its own .NET, libsodium and `vcruntime140.dll`.** In the same runs it used them on a Windows that has no .NET and no `vcruntime140.dll`. It started
  there without administrator rights, kept a made-up iPad's pairing, and uninstalling deleted the list. Not tried: an update to a newer version, a start
  from the Start menu, and the Store's own signature.
- **Nothing of the attack test.** Its package (`agent/packaging/store-test/attack/`) takes that rule, by a build switch and only under its own
  identity ([rule F6](../../../docs/own-network-check.md)). The guard refuses a package that holds the switch or that identity in any file. As
  its control, `check.sh package` builds the one DLL with the switch into `agent/artifacts/attack-test`, where the guard must find both.
- **Windows 11 or later** (ADR 0011): `MinVersion` 10.0.22000.0, the first build of Windows 11
  ([source](../../../docs/raw-sources/ms-msix-store-package-rules.md)).
- **Three logos** from `agent/packaging/logos/`, each in one size (200%) under its plain name. The icons without a plate behind them, for the
  taskbar, need an index (`resources.pri`, from `makepri`) ([source](../../../docs/raw-sources/ms-msix-store-package-rules.md)).
  That is a step of its own, before testers get a package.
- **No signature.** The Store signs the package again itself `[NEEDS VERIFICATION: that it takes one without any signature]`
  ([source](../../../docs/raw-sources/ms-msix-store-package-rules.md)).
