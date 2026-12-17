# Dnet.Pdf.Rendering

Optional managed rendering and raster export for Dnet.Pdf, backed by Dnet.Docling.Rendering and Dnet.Image.

```csharp
using Dnet.Pdf.Rendering;

var preview = new PdfPreview(File.ReadAllBytes("input.pdf"));
var page = preview.Render(0, scale: 2);
File.WriteAllBytes("page.png", page.ToPng());
File.WriteAllBytes("masked.pdf", preview.MaskedCopy(0, [new PixelBox(40, 80, 320, 52)], scale: 2));
```

- Render indices start at zero. Region rendering uses the underlying renderer's unrotated pixel coordinates. The cache and its scratch space each have a separate limit equal to the constructor capacity. Create a fresh preview for a changed PDF.
- MaskedCopy writes one new page from RGB pixels, without the input objects or a text layer. PixelBox uses top-left coordinates on the displayed rotated raster at the requested scale. Use the same scale for preview and export. Verify all regions visually in an independent reader. The original and the preview remain unchanged.
- Flatten writes image-only pages from the supported visual appearances. Selectable text, links, forms, bookmarks, tags and signatures do not survive rasterization. Unsupported content can disappear. Review the rendered result before distribution.
- SearchableCopy supplies borrowed gray8 or binary pixels to a synchronous provider and places its printable Latin-1 lines as an invisible overlay on a new raster page. The caller supplies recognition, line order and bounding boxes. No OCR model is bundled. Do not combine sensitive source pixels with an untrusted provider.
- The input model, rendering limits, font substitution and supported PDF constructs are inherited from Dnet.Docling. Large exports may require lowering the scale. Maximum output size is 128 MiB.
