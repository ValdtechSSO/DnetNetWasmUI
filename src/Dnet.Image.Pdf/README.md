# Dnet.Image.Pdf

Create PDF 1.4 documents from RGBA8 images on .NET 10 and NetWasm. The only package dependency is Dnet.Image.

```csharp
using Dnet.Image.Pdf;

var document = new PdfDocument();
document.AddPage(photo, dpi: 144);
document.AddPage(preview, PdfPageSize.A4 with { Margin = 24 });
byte[] pdf = document.Encode();
```

Each page stores an independent snapshot. Dimensions and margins are in points (72 per inch), with dimensions from 1 to 14,400 points. A custom page centres the image inside the margin without cropping. The writer compresses RGB losslessly with Flate and stores non-opaque alpha in a separate soft mask. It uses DeviceRGB without embedded ICC profiles.

Use `document.Save(output)` with an empty writable stream to avoid buffering the complete output. It leaves the stream open and writes sequentially, buffering one compressed plane at a time. Page snapshots remain in memory. The classic cross-reference table supports offsets of up to ten decimal digits.

This is an image-based PDF writer. It does not open existing PDFs, embed searchable text or preserve vector paths.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
