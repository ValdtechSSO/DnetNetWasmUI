# Dnet.Docling.Rendering

Render positioned PDF page content to RGBA or PNG with managed C# on .NET 10 and NetWasm. Reference `src/Dnet.Docling.Rendering/Dnet.Docling.Rendering.csproj`. It brings in Dnet.Docling and Dnet.Image. The converter alone stays independent of the rendering package.

```csharp
using Dnet.Docling;

var document = DocumentConverter.Convert(bytes, "invoice.pdf");
var image = document.RenderPage(1, scale: 2);
byte[] png = image.ToPng();
```

Page numbers start at one. Scale is pixels per page unit. A PDF point at scale 2 corresponds to 144 dpi. The output is opaque RGBA8 on white paper, top row first. The page rotation is applied after drawing. The renderer does not require JavaScript, system fonts or a native PDF engine.

`ToPng()` sends RGBA rows directly to the zlib compressor. The encoder retains the compressed data and the final PNG, avoiding a second page-sized buffer for filtered rows. Compare decoded pixels when testing fidelity, since encoded bytes can change between versions. Public raster snapshots stay valid after cache eviction.

## Regions and repeated views

```csharp
var cache = new PageRenderCache(document, capacity: 24 * 1024 * 1024);
var tile = cache.RenderPage(1, scale: 4, region: new PageRegion(100, 50, 512, 512), samples: 16);
ReadOnlySpan<byte> pixels = tile.Pixels;
```

A cache also keeps the clip masks, group layers and soft masks of its latest render and hands them to the next render that needs the same sizes. These working buffers have their own limit, equal to `capacity`, so a cache can hold up to twice that many bytes. A capacity of 0 keeps nothing.

Regions are integer pixels measured from the upper left of the unrotated crop at the requested scale. They must fit entirely inside that page. A 90° or 270° page swaps the output dimensions. Use 4, 8 (default) or 16 vertical samples for glyphs and strokes. Horizontal coverage is integrated across each scan line. Glyph coverage directly determines opacity at the edges.

Fine vector rules, widget borders and stroked text use a minimum pen width of one output pixel. The renderer adjusts the pen at the requested scale, preserving the original page coordinates, dash lengths and widths for later zoom levels. For a transformed pen it widens only the axes that fall below a pixel. An antialiased line may share coverage between neighboring pixels.

Only the requested area receives a pixel buffer. Page marks are still traversed and intersecting images may need full decoding. Within a render, repeated images share up to 8 MiB of decoded pixel buffers across at most 128 resources. Interpolation still uses the size of each placement. A raster is limited to 16,777,216 pixels, with sides at most 16,384 pixels and an underlying page extent up to one million pixels. Work and transparency budgets may require a smaller region or lower scale. The single-consumer cache retains up to 128 results within the specified byte budget. Use a new cache after editing the document.

## Font coverage

```csharp
var fonts = new Dictionary<string, byte[]> { ["Arial"] = regular, ["Arial-Bold"] = bold };
var document = DocumentConverter.ConvertPdfWithFonts(bytes, "invoice.pdf", fonts);
```

Supply TrueType files with quadratic outlines. Embedded outlines take priority. A face name, family alias, style and Unicode coverage determine substitution. Supply an appropriate font for Arabic, Hebrew and CJK. The reader preserves positioned glyphs, vertical cells and explicit reversed-character runs. It cannot infer all missing character maps, joining forms or bidi order. If embedded and supplied outlines are missing, the renderer uses PDFium faces for Courier, Times, Symbol and ZapfDingbats and Liberation Sans for Helvetica. All four styles are available for the Latin families. Roboto Regular provides a last resort and missing glyphs may display as question marks. Original outlines are omitted from extended JSON.

Rendering covers static normal appearances of many annotations and widgets. For fields without a current appearance, the reader supports inherited styling, text wrapping, comb cells, choice labels and lists, checkboxes, radio buttons and push-button captions. Generated widget designs are approximate. Use DocumentConverter.ConvertPdfWithFields to render another snapshot. The reader supports positioned and flowing XFA fields, captions, checkboxes and single-choice controls. It can apply selected TrueType ligatures, Arabic contextual forms, GPOS placement and advance adjustments for both members of a pair and anchors for combining marks on letters, ligatures or other marks when creating appearances. Interactive actions, general XFA layout and print-grade color matching remain outside this renderer’s coverage.

Office previews include approximate Word justification, slide text alignment and small Excel grids. PDF gradients can use interleaved sampled color channels. The renderer reserves the page mark list up front, skips sorting for ordered marks and avoids scanning for masks on pages without groups.

Roboto Regular 2.137 is embedded unchanged. Copyright 2011 Google Inc. All Rights Reserved. Distributed under Apache-2.0, included in Apache-2.0.txt.

The FoxitFixed, FoxitSerif, FoxitSymbol and FoxitDingbats CFF fonts from pdfjs-dist 6.5.438 are embedded unchanged. Copyright 2014 PDFium Authors. Distributed under BSD-3-Clause, included in PDFium-LICENSE.txt.

Liberation Sans 2.1.5 is embedded unchanged in regular, italic, bold and bold italic styles. The package includes the SIL Open Font License 1.1 and notices in Liberation-LICENSE.txt.
