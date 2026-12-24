# Metrics

Figures that were already written down in this repository, gathered on 2026-12-24. Nothing was measured anew, and an
empty cell means that the source doesn't say. What is measured from now on:
[harness plan, "Metrics"](../harness-plan.md#metrics-approved-2026-12-24).

## `latency.csv`

| Column | Meaning |
|---|---|
| `date` | The day of the measurement as the source gives it, else the day of the commit |
| `commit` | The commit that wrote the figure down (`git blame`). **Not necessarily the build that was measured,** which was not recorded |
| `measured`, `method` | What, and how (below) |
| `median`, `p95`, `worst` | Only where the source names that statistic |
| `value` | Any other figure: a single number, a range, or "about" |
| `unit`, `samples` | As in the source; KB and Mbit/s too |
| `setup` | The device and network, or made-up pictures |
| `source` | File and line at commit `66430fe`; lines have moved since. `git show 66430fe:docs/adr/0016-live-mirroring.md` shows such a file as it was |

| Method | How it was taken | How exact |
|---|---|---|
| `film` | A phone's slow-motion film, frames counted by eye | Steps of 8.3 ms. Pencil to line rests on six strokes only, and the source calls it not exact |
| `delay table` | The programs' own timestamps, shown in the PC's window ([spec](../protocol/spec-v0.md), "Diagnostics") | Pencil to Windows off by up to 18.7 ms; the page's figures are rounded up to a bucket's edge; units in [`GLOSSARY.md`](../../GLOSSARY.md) |
| `timings` | Timers around one stage, kept in memory | How exact isn't recorded. Those of 2026-12-23 ran on made-up pixels, not a real screen |
| `count` | Pictures counted | — |
| `not stated` | The source gives the figure only | Unknown |

These are first sessions on one iPad and one network, not benchmarks, and there is no spread between runs. The film
figures for mirroring used pictures compressed ahead, without encryption ([ADR 0016](../adr/0016-live-mirroring.md)).

## `work.csv`

Merged pull requests per day in UTC, from this repository's history: the commits whose subject ends in the pull request's
number, split by the subject's type. The last day is incomplete: it ends at commit `66430fe`. The first commit came
without a pull request. CI durations aren't here yet.

```
TZ=UTC git log --date=format-local:%Y-%m-%d --format='%cd %s' --grep='(#[0-9]*)$'
```
