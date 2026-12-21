- URL: https://github.com/dorssel/usbipd-win/blob/000e60f063f703e690f24aa78fe484d705c769c5/.github/workflows/slsa.yml ; https://github.com/dorssel/usbipd-win/releases/tag/v5.3.0
- Read: 2026-12-21
- Licence: GPL-3.0-only (repository); quoted for review
- Commit: 000e60f063f703e690f24aa78fe484d705c769c5 (master on 2026-12-21)

Release asset metadata, command `gh api repos/dorssel/usbipd-win/releases/tags/v5.3.0 --jq '.assets[]|[.name,.created_at,.uploader.login,.digest]'`:

```
multiple.intoto.jsonl       2026-11-18T12:09:14Z  github-actions[bot]  sha256:e982299a85c9527fda34d3d853199a7ca4a35fb8a95708294d2f3911506662fd
usbipd-win_5.3.0_arm64.msi  2025-10-11T09:34:08Z  dorssel              sha256:efd7c4eb99b144c1623e616064a7b262f83d0994b0d7fde16c95d4b07528b24d
usbipd-win_5.3.0_x64.msi    2025-10-11T09:34:14Z  dorssel              sha256:1c984914aec944de19b64eff232421439629699f8138e3ddc29301175bc6d938
```

Decoded `multiple.intoto.jsonl` (sigstore bundle): predicateType https://slsa.dev/provenance/v1; subjects the two MSIs;
builder id `https://github.com/dorssel/usbipd-win/.github/workflows/slsa.yml@refs/heads/master`.

slsa.yml lines 10-19, 34-39, 50-54:

```yaml
on:
  release:
    types: [published]
  workflow_dispatch:
    inputs:
      tag_name:
        description: 'The existing release tag to generate provenance for (e.g., v1.2.0)'
...
      - name: Download Existing Release Assets
        run: |
          gh release download "${RELEASE}" --dir release-artifacts --repo "${{ github.repository }}"
...
      - name: Generate attestation
        uses: actions/attest@1e69f48acb82d1966a394da916b4c1698aa569d6 # v4.2.2
        with:
          subject-path: release-artifacts/*
```

build-installer.yml at aa3db8b (tag v5.3.0), lines 10-14: triggers only on push / pull_request to master; lines 70-74
upload the MSIs as a workflow artifact (`actions/upload-artifact@v4`), not to a release. No signing step in the file
(`grep -n -iE "sign|attest|release" .github/workflows/build-installer.yml` hits only `--configuration Release`).
