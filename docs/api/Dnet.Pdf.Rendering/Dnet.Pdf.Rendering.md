# Dnet.Pdf.Rendering

Assembly `Dnet.Pdf.Rendering`. [Index](../README.md)

## PdfPreview

```csharp
public sealed class PdfPreview
```

A fixed preview of an input PDF. Create another instance after saving edits.

- `public PdfPreview(byte[] pdf, int capacity = 16777216)`: Reads an unencrypted snapshot. The raster cache and scratch space each have the given limit.
- `public byte[] Flatten(double scale = 1, CancellationToken cancellation = null)`: Exports visible pages to an image-only PDF. All fields, annotations and text become pixels. The output reflects the managed preview, which can differ from other viewers.
- `public byte[] MaskedCopy(int index, ReadOnlySpan<PixelBox> masks, double scale = 1)`: Exports just one page as a new image-only PDF. Rectangles refer to the displayed raster at the given scale. No source PDF objects, text layer, annotations, revisions or document metadata are copied.
- `public RenderedPage Render(int index, double scale = 1, PageRegion? region = null)`: Renders a zero-based page, optionally limited to a rectangle in unrotated pixels.
- `public byte[] SearchableCopy(int index, PdfRecognizer recognize, double scale = 1, byte? threshold = null)`: Creates a new one-page PDF from the raster and a provider-supplied invisible search layer. Set a threshold for binary recognition input. Original page objects are discarded.

## PdfRecognizer

```csharp
public delegate IReadOnlyList<RecognizedLine> PdfRecognizer(ReadOnlySpan<byte> pixels, int width, int height)
```

Optional local OCR provider. Pixels are top-down gray8 and are borrowed only during this call.

## PixelBox

```csharp
public struct PixelBox : IEquatable<PixelBox>
```

Top-left pixel rectangle on the rendered, rotated page.

- `public PixelBox(int X, int Y, int Width, int Height)`: Top-left pixel rectangle on the rendered, rotated page.
- `public int Height { get; init; }`
- `public int Width { get; init; }`
- `public int X { get; init; }`
- `public int Y { get; init; }`

## RecognizedLine

```csharp
public struct RecognizedLine : IEquatable<RecognizedLine>
```

Printable Latin-1 text at a top-left pixel rectangle.

- `public RecognizedLine(string Text, PixelBox Bounds)`: Printable Latin-1 text at a top-left pixel rectangle.
- `public PixelBox Bounds { get; init; }`
- `public string Text { get; init; }`
