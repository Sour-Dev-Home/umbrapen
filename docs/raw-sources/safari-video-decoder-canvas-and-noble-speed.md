- URL: https://github.com/WebKit/WebKit/blob/main/Source/WebCore/Modules/webcodecs/WebCodecsVideoDecoder.idl ;
  https://github.com/WebKit/WebKit/blob/main/Source/WebCore/crypto/SubtleCrypto.idl ;
  https://github.com/mdn/content/tree/main/files/en-us/web/api (videodecoder, videodecoder/configure,
  htmlcanvaselement/getcontext, window/requestanimationframe) ;
  https://github.com/mdn/browser-compat-data/tree/main/api (VideoDecoder.json, HTMLCanvasElement.json) ;
  https://github.com/paulmillr/noble-ciphers/blob/2.5.0/README.md
- Read: 2026-12-22
- Licence: WebKit: BSD-style, in each file's header; MDN prose CC-BY-SA 2.5; browser-compat-data CC0-1.0; noble-ciphers MIT.
  Short excerpts
- Commit: WebKit 8cc0269ec32aa328207497276f808e6205b047cb (blobs 774e9e19, aa4fe83a); mdn/content
  bf3ae29c839071db41d54ba917e01b5571a809fc (16b5d363, 12d146e7, cf1bcf8d, ebec8cfc); browser-compat-data
  f1c5d4cde171e9df987240f13bdd915dfe3d0bce; noble-ciphers 2.5.0, 32885b0cc92b7e7b3ffb69bc777501dba5fd7ab9 (e04e30ea)

**Is VideoDecoder there without a secure context?**
- MDN marks both VideoDecoder pages with "secure context".
- WebKit's own interface file for VideoDecoder has `Exposed=(Window,DedicatedWorker)` and
  `EnabledBySetting=WebCodecsVideoEnabled`, and **no `SecureContext`**. Control: its file for SubtleCrypto does have
  `SecureContext`. That fits an iPad which showed VideoDecoder, and no crypto.subtle, over plain http.
- This is WebKit's main branch on the date read, not the version in Safari 26.6.4. That it decodes there wasn't tried.
- Browser-compat-data: VideoDecoder in Safari 16.4.
- `optimizeForLatency`: "this is a hint that the selected decoder should be optimized to minimize the number of
  EncodedVideoChunk objects that have to be decoded before a VideoFrame is output."

**Canvas.**
- `desynchronized`: "hints the user agent to reduce the latency by desynchronizing the canvas paint cycle from the event
  loop." Browser-compat-data: for a 2D canvas in Safari 15; for WebGL and WebGL 2 not in Safari.
- `requestAnimationFrame()`: "requests the browser to call a user-supplied callback function before the next repaint."

**noble-ciphers 2.5.0, its own benchmark, "measured on Apple M5":** chacha20poly1305, 1 MB: 541 MiB a second; 64 bytes: 615 ns.

**Not stated:** how fast noble is on the iPad Air 3 or in Safari; whether `desynchronized` changes anything in Safari on iPadOS.
