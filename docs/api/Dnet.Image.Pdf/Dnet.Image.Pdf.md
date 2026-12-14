# Dnet.Image.Pdf

Assembly `Dnet.Image.Pdf`. [Index](../README.md)

## PdfDocument

```csharp
public sealed class PdfDocument
```

Build a PDF 1.4 document from RGBA8 images and immutable vector scenes.

- `public PdfDocument()`
- `public string Author { get; set; }`: Optional author name.
- `public string Keywords { get; set; }`: Optional keywords.
- `public int PageCount { get; }`: Number of pages added so far.
- `public string Subject { get; set; }`: Optional subject.
- `public string Title { get; set; }`: Optional document title, encoded as Unicode.
- `public void AddBookmark(string title, int pageIndex, int level = 0)`: Append a Unicode outline destination. Start at level zero and increase by at most one per item.
- `public void AddLink(int pageIndex, double x, double y, double width, double height, string url)`: Add an HTTP or HTTPS link. Page indices start at zero. Coordinates are points from the page's top left.
- `public void AddPage(ImageScene scene)`: Add a vector page with one point per logical scene unit.
- `public void AddPage(ImageScene scene, PdfPageSize size)`: Centre a vector scene inside the page margins. Geometry, gradients and text remain scalable.
- `public void AddPage(RgbaImage image, PdfPageSize size)`: Centre a snapshot on a custom page while preserving its aspect ratio and alpha.
- `public void AddPage(RgbaImage image, double dpi = 72)`: Add a page at the specified pixel density, defaulting to one point per pixel.
- `public void AddPageLink(int pageIndex, double x, double y, double width, double height, int destinationPage)`: Add an internal link between existing pages. The link rectangle uses top-left page coordinates in points.
- `public byte[] Encode()`: Return the entire document as an independent PDF byte array.
- `public void Save(Stream output)`: Write a complete PDF to an empty writable stream without seeking or closing it.
- `public void SetRgbProfile(ReadOnlySpan<byte> bytes)`: Assign an RGB ICC v2 or v4 profile to all RGB samples without converting them. Empty input clears it.

## PdfPageSize

```csharp
public struct PdfPageSize : IEquatable<PdfPageSize>
```

A PDF page measured in points (72 points per inch). Images fit inside the margin without cropping.

- `public PdfPageSize(double Width, double Height, double Margin = 0)`: A PDF page measured in points (72 points per inch). Images fit inside the margin without cropping.
- `public static PdfPageSize A4 { get; }`: Portrait A4.
- `public double Height { get; init; }`
- `public static PdfPageSize Letter { get; }`: Portrait US Letter.
- `public double Margin { get; init; }`
- `public double Width { get; init; }`
