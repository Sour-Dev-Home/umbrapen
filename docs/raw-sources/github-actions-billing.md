- URL: https://docs.github.com/en/billing/concepts/product-billing/github-actions ("GitHub Actions billing") ;
  https://docs.github.com/en/billing/reference/actions-minute-multipliers ("Actions runner pricing") ;
  https://docs.github.com/en/actions/concepts/runners/github-hosted-runners
- Read: 2026-12-21
- Licence: GitHub Docs content is CC-BY-4.0 (github/docs repository); quoted for review
- Commit: n/a

## Excerpts (verbatim, as returned by the fetch)

GitHub Actions billing:
> The use of standard GitHub-hosted runners is free:
> - In public repositories ...

> The included compute usage is expressed as a monetary amount, not a fixed number of minutes or other usage units.

(The fetch reported $12 USD of included compute per month for GitHub Free; that figure was summarised by the fetch
tool, not quoted. Re-check before relying on it.)

> For example, jobs that run on Windows and macOS runners hosted by GitHub cost more to run than jobs on Linux runners.

Actions runner pricing (per-minute rates):
- Linux 2-core x64: $0.006/min
- Windows 2-core x64: $0.010/min
- macOS 3- or 4-core (M1 or Intel): $0.062/min
> Larger runners are not free for public repositories.

GitHub-hosted runners:
> each GitHub-hosted runner is a new virtual machine (VM) hosted by GitHub.
> GitHub hosts macOS runners in Azure data centers.
