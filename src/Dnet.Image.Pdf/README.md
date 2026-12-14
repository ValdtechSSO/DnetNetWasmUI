# Dnet.Image.Pdf

Create PDF 1.4 documents on .NET 10 and NetWasm. Combine vector pages and photographs in a single document. This optional package uses Dnet.Image, Scene and Typography. Scene brings in Drawing.

```csharp
using Dnet.Image;
using Dnet.Image.Pdf;
using Dnet.Image.Scene;

var page = new SceneRecorder(320, 180);
page.FillRectangle(12, 12, 296, 50, new Rgba(21, 64, 88, 255));
page.DrawText("Café y edición", 24, 46, 22, new Rgba(255, 255, 255, 255));

var document = new PdfDocument { Title = "Edición gráfica", Author = "Example" };
document.AddPage(page.Finish());
document.AddLink(0, 12, 12, 296, 50, "https://example.org/");
byte[] pdf = document.Encode();
```

## Recording and page coordinates

- `AddPage(scene)` uses one point per logical unit. `AddPage(scene, PdfPageSize.A4 with { Margin = 24 })` fits the immutable scene inside a page. An SVG consumer can pass `SvgDocument.Parse(xml).ToScene()` directly.
- `AddPage(photo, dpi: 144)` takes an independent RGBA8 snapshot. An image or vector scene on a custom page is centred and fitted without cropping. Page dimensions range from 1 to 14,400 points (72 points per inch).
- Links accept absolute HTTP or HTTPS URIs. The rectangle is in physical page points from the top left, after page fitting. Indices start at zero. Title, Author, Subject and Keywords use Unicode document information entries.
- Save writes sequentially to an empty writable stream and leaves it open. It buffers individual image planes and page commands. Snapshots and recordings remain in memory. The classic cross-reference table supports offsets of up to ten decimal digits.

## Navigation and colour

```csharp
document.AddPage(photo, PdfPageSize.A4);
document.AddBookmark("Cover", 0);
document.AddBookmark("Photo", 1, level: 1);
document.AddPageLink(0, 20, 90, 100, 25, destinationPage: 1);
document.SetRgbProfile(profileBytes);
```

Create the pages before adding destinations. Bookmarks use Unicode titles in preorder, starting at level zero. Increase the nesting level by at most one at a time, up to 32. Internal links and bookmarks fit the destination page to the viewer. External links use AddLink.

Supply the RGB ICC v2 or v4 profile that describes your samples, for example `IccProfile.Srgb.Bytes` from the optional ColorManagement package. The writer copies the profile, checks the header and tag bounds, and shares one ICCBased stream across all pages. The profile applies to RGB images, vector colours and gradient shadings. Alpha masks stay in DeviceGray. Profile assignment preserves the input channel values. Convert mismatched input colours before adding pages. The limit is 16 MiB. Pass an empty span to clear the profile. The writer does not certify ICC conformance or produce a PDF/A or PDF/X file.

## What stays vector

Scene paths use PDF drawing operators, with even-odd or nonzero fills, round strokes, transformed clipping, axial and radial shading patterns, opacity and soft masks. Drawing flattens curves to line segments in user coordinates when recording. PDF gradients interpolate RGB and alpha separately. A transparent transition between different colours can differ from Drawing's premultiplied interpolation.

Text from `SceneRecorder.DrawText` retains glyph positions. Each PDF embeds the used glyph outlines as vector Type 3 font subsets, up to 255 codes per subset, with a ToUnicode map for searching and copying. The layout supports single-line bidirectional text and local TrueType fonts. Ligatures map to multiple Unicode characters. Reordered or substituted runs carry the original logical label in /ActualText. Readers differ in their use of this field and in the order of numbers and brackets copied from mixed-direction labels. Embedding fails for fonts marked as restricted, bitmap-only or disallowing subsets. Supply fonts suitable for your distribution. The built-in Roboto outlines come from the core font data.

Images, SVG filters and isolated raster layers remain bitmaps. Text flattened inside those layers is part of the image. RGB defaults to DeviceRGB until a profile is supplied. Images use lossless Flate compression and optional alpha soft masks. This writer creates new documents and does not edit existing PDFs.

## Validation

From the repository root run `tools/e2e/image-addons/run.sh` to generate browser fixtures. The optional independent check `python3 tools/e2e/image-addons/check-pdf.py` requires qpdf, pypdf, pypdfium2 and Pillow. It compares the two browser outputs and checks extracted text, geometry, image counts, links, metadata and rendered pixels.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
