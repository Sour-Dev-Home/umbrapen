- URL: https://github.com/nodejs/node/issues/56645 ;
  https://github.com/nodejs/node/issues/58091 ;
  https://github.com/nodejs/node/issues/64322 ;
  https://github.com/nodejs/node/pull/67417
- Read: 2026-12-27
- Licence: quoted for review
- Commit: not recorded; read as web pages

# Node aborts while it closes, on Windows

**Seen here** on 2026-12-27 with Node 26.3.0, once in a full check, in `site/tests/release.test.ts`. The build had written
its whole report ("20 files, 133389 bytes"), then:

```
Assertion failed: !(handle->flags & UV_HANDLE_CLOSING), file src\win\async.c, line 94
3221226505 !== 0
```

3221226505 is 0xC0000409. `site/build.ts` doesn't call `process.exit()` on that path.

**What the pages say**

- Issue 56645 (opened 2025-01-17), a maintainer's diagnosis: "node calls uv_async_send() after uv_close()."
- Issue 58091 (2025-04-30), a maintainer: "actually a bug in Node.js itself".
- Issue 64322 (2026-07-06, Node 24.13.0, closed 2026-07-24): an Astro build that ends with the same text, but at line 76,
  right after "[build] Complete!".
- Pull request 67417 (opened 2026-11-11, still open when read) describes the variant at line 94: while Node ends, a thread
  of V8 frees memory and calls into a part that is closed already. A comment there of 2026-12-19 names aborts with 24.22.1,
  24.24.0, 26.12.1 and 26.15.1, and none with 22.23.4.

**Not settled:** which versions have it fixed (the pages disagree, and we found none named for line 94; the threads were
searched, not read as a whole), and whether our abort has exactly the cause of 67417. The same text and line number are all
that was compared.
