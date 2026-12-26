# Umbrapen's icon

"Standing on its shadow", chosen by the maintainer on 2026-12-26: one icon for the iPad, Windows and the Store.
[`make_icons.py`](make_icons.py) holds its shapes and colours, and draws every file below. To change the icon, change the
script and run `python agent/icons/make_icons.py`. `scripts/check.sh` fails when a file shows something else.

| Files | For |
|---|---|
| `src/App/Icons/umbrapen.ico` | The program, its windows and the taskbar |
| `src/App/Icons/tray-*.ico` | The icon near the clock, one for each state |
| `packaging/logos/*.png` | The manifest of a release package. The test packages keep their orange picture |

There are two drawings of the same picture: up to 32 pixels a sturdier one. At 16, 20 and 24 the pencil's edges lie on whole
pixels.

**Near the clock** the icon has to show a connection
([ADR 0011](../../docs/adr/0011-security-model-noise-pairing-and-limits.md), threat 12), and not by its colour alone. The
window's own poses (`PencilPlace.cs`) weren't enough in 16 pixels: the dark shadow is hardly seen on plum, and "waiting" and
"paused" were the same short pencil on two dark fields. So:

| State | Picture |
|---|---|
| Connected | A long pencil down to its shadow, and the shadow is bright |
| Waiting | A short pencil high above a dark shadow |
| Paused | The two bars of a pause, on the deep field of a paused window |

**For the release package,** still to do: a manifest that names `logos\Square44x44Logo.png`, `logos\Square150x150Logo.png`
and `logos\StoreLogo.png`, without the qualifiers. Whether the package then needs a resource index (`resources.pri`, from
Microsoft's `makepri`) for Windows to find the files: [NEEDS VERIFICATION]. The names and sizes are from
[`ms-app-icon-files.md`](../../docs/raw-sources/ms-app-icon-files.md).
