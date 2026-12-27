- URL: https://www.w3.org/Graphics/JPEG/itu-t81.pdf (CCITT Rec. T.81, 1992) ; https://www.rfc-editor.org/rfc/rfc2435.txt ;
  https://github.com/libjpeg-turbo/libjpeg-turbo/blob/main/src/jdsample.c
- Read: 2026-12-26
- Licence: quoted for review. T.81 is © ITU; RFC 2435 © The Internet Society; libjpeg-turbo is under the IJG and BSD-style
  licences that its README.ijg and LICENSE.md name
- Commit: libjpeg-turbo a09e1684e478f24a7d37b2413e4e4367b0157541 (main on that day)

## ITU-T T.81

- 3.1.34: "data unit: An 8 × 8 block of samples of one component in DCT-based processes".
- 3.1.88: "minimum coded unit; MCU: The smallest group of data units that is coded."
- A.2.3, for several components in one scan: each component "is partitioned into small rectangular arrays of Hk horizontal data
  units by Vk vertical data units". (So with colour at half the size in both directions, an MCU covers 16 × 16 pixels.)
- 3.1.36: "DC prediction: The procedure used by DCT-based encoders whereby the quantized DC coefficient from the previously
  encoded 8 × 8 block of the same component is subtracted from the current quantized DC coefficient." (After quantising, so
  nothing is lost by it.)
- A.2.4: "If xi is not a multiple of 8, the encoding process shall extend the number of columns to complete the right-most sample
  blocks." Note: "It is recommended that any incomplete MCUs be completed by replication of the right-most column and the bottom
  line of each component."
- 4.9.2: "The abbreviated format for compressed image data is identical to the interchange format, except that it does not include
  all tables required for decoding. [...] This format is intended for use within applications where alternative mechanisms are
  available for supplying some or all of the table-specification data needed for decoding."
- 4.9.3, tables alone: "a means by which the application may install in the decoder the tables required to subsequently
  reconstruct one or more images."
- Annex K has example tables. The DC tables K.3 and K.4 have 12 codes each, the AC tables K.5 and K.6 162 each.

**Counted from the layouts in annex B, not quoted,** for a JPEG with three components, two 8-bit quantisation tables, the four
example Huffman tables and a JFIF header: Huffman tables 4 + 2 × (1 + 16 + 12) + 2 × (1 + 16 + 162) = 420 bytes, quantisation
tables 4 + 2 × 65 = 134, frame header 19, scan header 14, JFIF 18, start and end 4. **Together 609 bytes,** and up to 15 more when
each table has a segment of its own. Whether Windows' encoder writes exactly these tables isn't stated.

## RFC 2435, JPEG-compressed video over RTP

- "In practice, most of the table-specification data rarely changes from frame to frame within a single video stream. Therefore
  RTP/JPEG data is represented in abbreviated format, with all of the tables omitted from the bit stream where possible."

## libjpeg-turbo, `src/jdsample.c`

- Lines 281 to 286: "Fancy processing for the common case of 2:1 horizontal and 1:1 vertical. The upsampling algorithm is linear
  interpolation between component centers, also known as a "triangle filter"."
- `h2v2_fancy_upsample`, for half size in both directions: "3/4 * nearer component + 1/4 * further component in each dimension", with
  a "special case" for the first and the last column. (So the colour of a pixel at the edge of a block also depends on the block beside it, and at the
  edge of a picture it doesn't.)

**Not stated on these pages:** whether Apple's Image I/O smooths colour the same way, or reads JPEGs without tables.
