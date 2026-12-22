- URL: https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/medfound/h-264-video-encoder.md ;
  https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/medfound/codecapi-avlowlatencymode.md ;
  https://github.com/dotnet/dotnet-api-docs/blob/main/xml/System.Windows.Media.Imaging/JpegBitmapEncoder.xml ;
  https://github.com/MicrosoftDocs/sdk-api/tree/docs/sdk-api-src/content/werapi (nf-werapi-wersetflags,
  nf-werapi-werregisterexcludedmemoryblock) ;
  https://github.com/dotnet/docs/blob/main/docs/core/diagnostics/collect-dumps-crash.md
- Read: 2026-12-22
- Licence: CC-BY-4.0 (GitHub's API for MicrosoftDocs and dotnet/docs; the LICENSE file of dotnet-api-docs). Excerpts, with
  markup removed
- Commit: win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583 (blobs 6c977929, 4f531d0a); dotnet-api-docs
  6522aef11d5b4ff014e08c2c3ec4f99ab54cb75b; sdk-api 656e9656bfaef34dd29cd7ee9e1146aec17e924c (9ca70ddb, 5297faa0);
  dotnet/docs 614ef6a1052b01e4e81a1b110b114eba76548fc4 (01745d3c)

**Media Foundation's H.264 encoder.**
- Input subtypes: I420, IYUV, NV12, YUY2, YV12. So a BGRA desktop image must be converted first.
- "If a certified hardware encoder is present, it will generally be used instead of the inbox system encoder for Media
  Foundation related scenarios."
- CODECAPI_AVEncVideoForceKeyFrame: "Forces the encoder to code the next frame as a key frame."
- "The encoder defaults to slice encoding, to minimize latency."

**CODECAPI_AVLowLatencyMode.** "Low-latency mode is useful for real-time communications or live capture, when latency should
be minimized. However, low-latency mode might also reduce the decoding or encoding quality." "The encoder is expected to not
add any sample delay due to frame reordering in encoding process, and one input sample shall produce one output sample."

**WPF's JpegBitmapEncoder** (assembly PresentationCore, which the agent's WPF window already loads). "Defines an encoder that
is used to encode Joint Photographics Experts Group (JPEG) format images." QualityLevel: "The value range is 1 (lowest
quality) to 100 (highest quality) inclusive."

**Windows Error Reporting.**
- WerSetFlags, WER_FAULT_REPORTING_FLAG_NOHEAP: "Do not collect heap information in the event of an application crash or
  non-response."
- WerRegisterExcludedMemoryBlock: "Marks a memory block (that is normally included by default in error reports) to be excluded
  from the Windows Error Reporting (WER) error report."

**.NET.** `DOTNET_DbgEnableMiniDump`: "If set to 1, enable core dump generation." Default value 0.

**Not stated on these pages:** how fast either encoder is; whether the JPEG encoder may be used on a thread of its own at 60
pictures a second; whether NOHEAP also covers memory outside the process heap, or dumps that the user has switched on.
