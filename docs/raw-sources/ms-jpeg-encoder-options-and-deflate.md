- URL: https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/wic/jpeg-format-overview.md ;
  https://github.com/MicrosoftDocs/sdk-api/blob/docs/sdk-api-src/content/wincodec/ne-wincodec-wicjpegycrcbsubsamplingoption.md ;
  https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/Media/Imaging/JpegBitmapEncoder.cs ;
  https://github.com/dotnet/dotnet-api-docs/blob/main/xml/System.IO.Compression/DeflateStream.xml ;
  https://developer.apple.com/documentation/compression/compression_zlib ;
  https://developer.apple.com/documentation/compression/compression_decode_buffer(_:_:_:_:_:_:)
- Read: 2026-12-26
- Licence: CC-BY-4.0 (MicrosoftDocs, dotnet-api-docs), MIT (dotnet/wpf), Apple's pages quoted for review
- Commit: win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583; sdk-api 656e9656bfaef34dd29cd7ee9e1146aec17e924c; wpf
  6bdc37ecaa75215588bf41ee80704df115756be8; dotnet-api-docs 6522aef11d5b4ff014e08c2c3ec4f99ab54cb75b

**Windows' own JPEG encoder (WIC),** its options: ImageQuality; BitmapTransform; Luminance and Chrominance (64 entries each, own
quantisation tables); JpegYCrCbSubsampling, default WICJpegYCrCbSubsampling420; SuppressApp0, default FALSE.
- WICJpegYCrCbSubsamplingOption: 420 "uses both horizontal and vertical decimation", 444 "uses no decimation". "The native JPEG
  encoder uses WICJpegYCrCbSubsampling420."

**WPF's `JpegBitmapEncoder`,** `SetupFrame`: "There are only two encoder options supported here", and the code writes
"BitmapTransform" and "ImageQuality" (`QualityLevel` / 100). So through WPF the colour stays at half the size, and no table can be
left out or set.

**.NET's `DeflateStream`:** "This class represents the Deflate algorithm, which is an industry-standard algorithm for lossless file
compression and decompression. This class uses the zlib library".

**Apple's Compression framework.** COMPRESSION_ZLIB: "The zlib compression algorithm, which is recommended for cross-platform
compression." "The encoded format is the raw DEFLATE format". `compression_decode_buffer`: "If there is not enough space in the
destination buffer to hold the entire decompressed output, the function writes the first dst_size bytes to the buffer and returns
dst_size."

**Not stated on these pages:** how long one call takes for a small picture; whether the encoder writes the example Huffman tables of
the JPEG standard.
