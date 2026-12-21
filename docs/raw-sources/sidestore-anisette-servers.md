- URL: https://servers.sidestore.io/servers.json (fetched with `curl -fsS`, no headers beyond curl's defaults)
- Read: 2026-12-21
- Licence: quoted for review
- Commit: n/a

xtool's default anisette server is `https://ani.sidestore.io` (xtool `Sources/XKit/GrandSlam/Anisette/OmnisetteADIProvider.swift:7`
at 6aa880a5d767e75980f0cb7e12d02625f45809f5); the code comment at line 16 points to this list. First entries of the list:

```
{"servers": [
  {"name": "SideStore",          "address": "https://ani.sidestore.io",  "kind": 2},
  {"name": "SideStore (.app)",   "address": "https://ani.sidestore.app", "kind": 2},
  {"name": "SideStore (.zip)",   "address": "https://ani.sidestore.zip", "kind": 2},
  {"name": "SideStore (.xyz)",   "address": "https://ani.846969.xyz",    "kind": 2},
  {"name": "SideStore (New)",    "address": "https://new.ani.sidestore.io", "kind": 2},
  ... (further community-run servers, several by individuals, one over plain http; omitted here)
```

Probe: `curl -sS -o /dev/null -w "%{http_code} ip=%{remote_ip}" https://ani.sidestore.io/v3/client_info`
→ `200 ip=212.56.43.84`. No privacy policy or operator identity for the server was found in this list.
