# Streaming images in Dnet.Image.Advanced

`ImageStreaming` reads, transforms and writes consecutive blocks of straight RGBA pixels.
All outputs are forward-only. TIFF input requires seeking. JPEG, WebP, PNG and raw inputs
can be forward-only. Input and output must use different storage. Both streams remain open. The caller owns flushing and disposal.

```csharp
using Dnet.Image.Advanced;

// Invert red, even on transparent pixels. Keep green, blue and alpha intact.
// The callback also runs for a short final block.
ImageStreaming.TransformPng16(source, destination,
    static (rgba, width, firstRow, rowCount) =>
    {
        for (int i = 0; i < rgba.Length; i += 4)
            rgba[i] = (ushort)(65535 - rgba[i]);
    }, blockRows: 8);
```

| Method | Input and output | Callback samples |
| --- | --- | --- |
| `TransformPng8` | Non-interlaced RGBA PNG, 8 bits per channel | `Span<byte>` |
| `TransformPng16` | Non-interlaced RGBA PNG, 16 bits per channel | `Span<ushort>` |
| `TransformJpeg8` | Sequential, single interleaved JPEG scan to baseline RGB | `Span<byte>` |
| `TransformWebP8` | Dnet.Image static lossless VP8L to VP8L | `Span<byte>` |
| `TransformTiff8` | Single uncompressed RGB or straight RGBA page to RGBA8 TIFF | `Span<byte>` |
| `TransformTiff16` | Single uncompressed RGB or straight RGBA page to RGBA16 TIFF | `Span<ushort>` |
| `TransformRaw8` | Tightly packed, headerless RGBA8 rows | `Span<byte>` |
| `TransformRaw16` | Tightly packed, headerless little-endian RGBA16 rows | `Span<ushort>` |

Raw calls take `width` and `height` after the two streams. PNG calls read the dimensions
from IHDR. Each callback receives exactly `width * rowCount * 4` samples, the width,
the zero-based index of its first row and the actual number of rows. These spans reuse
one buffer. The callback edits it in place. Omit the callback to skip edits. JPEG always recompresses with loss.
Color values use the original transfer curve and file orientation. PNG samples retain
their full precision, including the low byte of every 16-bit channel.

## Fused adjustments

```csharp
var edits = new ImagePipeline8().Exposure(-0.5).Temperature(15)
    .Levels(2, 249, 1.1).AlterChannels(8, -17, 3).Invert();
ImageStreaming.TransformJpeg8(input, output, edits.Apply, quality: 87);
```

The builder evaluates each operation on a channel ramp. This preserves intermediate
rounding, saturation and order. Configure the chain once, then reuse it on complete
images, spans or separate blocks. Calls to the builder change the chain, so finish
configuration before sharing it between threads. Curves, channel-specific levels
and sampled white balance are also available. Automatic white balance needs a
global estimate. Neighbourhood filters need overlapping input rows.

## Format boundaries

- JPEG reads 8-bit sequential scans in frame component order. It retains up to
  three MCU rows for chroma interpolation and emits 8 or 16 rows per callback,
  with a shorter final band. Progressive and multi-scan files require the document
  decoder. The encoder ignores alpha and clamps quality to 1–100.
- WebP accepts the core VP8L profile, including subtraction of green, prediction
  from above and distances up to one row. The default writer emits fixed literals
  in one pass. Its file size is roughly four bytes per pixel, even for flat images.
  Pass a separate seekable read/write `scratch` stream for the adaptive Dnet.Image encoder.
  It writes four residual bytes per pixel starting at the current position, then
  rereads those bytes. Callbacks run exactly once. Use external temporary storage
  when RAM is limited. A `MemoryStream` retains that scratch image in memory.
  Animated, lossy and extended WebP containers require other decoders.
- Classic TIFF reads either byte order, unsigned chunky strips, orientation 1,
  at most 4,096 directory entries and at most 32,768 strips. Input starts at the
  current stream position and ends at the stream length. The reader seeks to the
  directory and individual strips. Output is little-endian, uncompressed RGBA with
  one strip. Compressed, tiled, associated-alpha and multi-page layouts are rejected.
- JPEG, WebP and TIFF do not transfer metadata or apply EXIF orientation or ICC
  conversion. Give each buffered JPEG or WebP reader a stream limited to one file.
  A read may advance past the final marker. Use the document API for metadata.

## Limits and failure handling

- Raw, TIFF and PNG dimensions range from 1 to 32,768. JPEG allows 65,535 and
  WebP allows 16,384 per side. Except for JPEG, blocks hold up to `blockRows` rows
  (default 8), capped at 16 MiB. For fixed width and block size, working storage stays
  independent of height apart from the bounded TIFF strip index and caller storage. PNG adds four scanline buffers, a 32 KiB DEFLATE window,
  a 16 KiB input buffer, a 32 KiB output buffer and reusable Huffman tables.
- Encoded formats accept optional `ImageDecodeLimits`. Defaults allow 128 MiB of encoded input,
  67,108,864 pixels and, for PNG, 4 MiB of ancillary payload. The streaming metadata limit counts
  **encoded** ancillary bytes, including any compressed profiles. The streaming path
  never inflates metadata. Use the document API to inspect or validate profiles.
- PNG checks chunk CRCs, the zlib Adler-32 checksum, the exact decompressed length and
  the filter on each row. It accepts all five PNG filters and stored, fixed and dynamic
  DEFLATE blocks. The writer samples the first block to select stored or compressed
  DEFLATE. Encoded size can vary with the image and block size.
- The writer copies PNG chunks marked safe to copy and retains iCCP, sRGB, cICP,
  gAMA, cHRM, eXIf and pHYs. It drops a suggested palette and other unsafe-to-copy chunks.
  For animations, Adam7, different color types or a change of bit depth, use a document
  decoder. The streaming reader rejects these inputs.
- The input cursor stops just after IEND or the final raw pixel. Errors can occur after
  writing earlier blocks. Discard partial output on any failure. For atomic file updates,
  write to a temporary file and replace the destination only after successful completion.

## Reproducible desktop comparison

Run from the repository root with .NET 10 installed.

```sh
dotnet run -c Release --project tools/e2e/image-memory
```

The benchmark builds a 3840 × 2160 RGBA16 gradient with varying alpha, including
fully transparent stripes, and encodes it once. It verifies all 33,177,600 decoded
samples before timing. Each case warms up once. Five timed rounds rotate the case
order and force garbage collection outside each measurement. The tool prints individual
samples and medians for elapsed time and managed bytes allocated on the calling thread.

`Document to byte[]` uses `ImageDocument16.Load` and `Encode`.
`Stream to byte[]` uses eight-row blocks and includes a growing `MemoryStream` and
its final `ToArray()` copy. `Stream to null` runs the same encoder and discards the
output to isolate working allocations. Input bytes already reside in memory for all
cases. This measures a desktop transcode on one fixture. Browser performance, peak
resident memory, disk I/O, metadata conversion and callback work are outside its scope.
