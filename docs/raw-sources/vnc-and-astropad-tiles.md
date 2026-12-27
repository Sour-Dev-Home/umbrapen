- URL: https://github.com/rfbproto/rfbproto/blob/master/rfbproto.rst ; https://astropad.com/liquid-technology
- Read: 2026-12-26
- Licence: quoted for review. GitHub names no licence for rfbproto; the Astropad page is its owner's
- Commit: rfbproto 3e750973cfce804d2885e6c44127dc5727f1a211

## The RFB protocol (VNC), community version

**Tight encoding,** for one changed rectangle:
- "the width of any Tight-encoded rectangle cannot exceed 2048 pixels".
- "One of three possible compression methods are supported in the Tight encoding. These are BasicCompression, FillCompression and
  JpegCompression."
- FillCompression: "the only pixel value follows [...]. This value applies to all pixels of the rectangle."
- JpegCompression: a length and "jpeg-data", which "is a JFIF stream". (So each rectangle's JPEG is whole, tables included.)
- PaletteFilter: "converts true-color pixel data to indexed colors and a palette which can consist of 2..256 colors."
- BasicCompression uses zlib, with up to four streams that go on from rectangle to rectangle: "Four separate zlib streams (0..3)
  can be used".

**ZRLE encoding:** "tiles of 64x64 pixels in left-to-right, top-to-bottom order". "A single zlib "stream" object is used for a
given RFB protocol connection, so that ZRLE rectangles must be encoded and decoded strictly in order." "If the width of the
rectangle is not an exact multiple of 64 then the width of the last tile in each row is smaller".

## Astropad's LIQUID (the company's own page; no method given for its figures)

- "LIQUID breaks everything down into small, independent tiles — typically 64×64 or 128×128 pixels. Each tile is treated as an
  independent unit and, when changes occur, LIQUID only processes the data for that tile."
- "Every tile is also treated independently and can be updated individually, without needing to reference previous frames. If a
  tile hasn't changed, it's left completely alone."
- "With LIQUID, packet loss is restricted to a small tile, and recovery is much faster because data loss is localized."
- "LIQUID is built using User Datagram Protocol (UDP)".
- "With end-to-end latency often under 16 milliseconds on a local network".
