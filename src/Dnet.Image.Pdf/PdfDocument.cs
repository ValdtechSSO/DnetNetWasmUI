using System.Globalization;
using System.IO.Compression;
using System.Text;
using Dnet.Image.Scene;

namespace Dnet.Image.Pdf;

/// <summary>A PDF page measured in points (72 points per inch). Images fit inside the margin without cropping.</summary>
public readonly record struct PdfPageSize(double Width, double Height, double Margin = 0)
{
    /// <summary>Portrait A4.</summary>
    public static PdfPageSize A4 => new(595.276, 841.89);

    /// <summary>Portrait US Letter.</summary>
    public static PdfPageSize Letter => new(612, 792);

    internal void Validate()
    {
        if (!(Width is >= 1 and <= 14400 && Height is >= 1 and <= 14400
            && Margin >= 0 && Math.Min(Width, Height) - 2 * Margin >= 1))
            throw new ArgumentOutOfRangeException(nameof(PdfPageSize), "Invalid page dimensions or margin.");
    }
}

/// <summary>Build a PDF 1.4 document from RGBA8 images and immutable vector scenes.</summary>
public sealed partial class PdfDocument
{
    private sealed record Link(double X, double Y, double Width, double Height, string? Uri, int Destination = -1);
    private sealed record Sheet(RgbaImage? Image, ImageScene? Scene, PdfPageSize Size)
    {
        internal readonly List<Link> Links = [];
    }
    private readonly List<Sheet> pages = [];

    /// <summary>Optional document title, encoded as Unicode.</summary>
    public string? Title { get; set; }
    /// <summary>Optional author name.</summary>
    public string? Author { get; set; }
    /// <summary>Optional subject.</summary>
    public string? Subject { get; set; }
    /// <summary>Optional keywords.</summary>
    public string? Keywords { get; set; }

    /// <summary>Number of pages added so far.</summary>
    public int PageCount => pages.Count;

    /// <summary>Add a page at the specified pixel density, defaulting to one point per pixel.</summary>
    public void AddPage(RgbaImage image, double dpi = 72)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!double.IsFinite(dpi) || dpi <= 0) throw new ArgumentOutOfRangeException(nameof(dpi));
        AddPage(image, new PdfPageSize(image.Width * 72d / dpi, image.Height * 72d / dpi));
    }

    /// <summary>Centre a snapshot on a custom page while preserving its aspect ratio and alpha.</summary>
    public void AddPage(RgbaImage image, PdfPageSize size)
    {
        ArgumentNullException.ThrowIfNull(image);
        size.Validate();
        pages.Add(new(new RgbaImage(image.Pixels, image.Width, image.Height), null, size));
    }

    /// <summary>Add a vector page with one point per logical scene unit.</summary>
    public void AddPage(ImageScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        AddPage(scene, new PdfPageSize(scene.Width, scene.Height));
    }

    /// <summary>Centre a vector scene inside the page margins. Geometry, gradients and text remain scalable.</summary>
    public void AddPage(ImageScene scene, PdfPageSize size)
    {
        ArgumentNullException.ThrowIfNull(scene);
        size.Validate();
        pages.Add(new(null, scene, size));
    }

    /// <summary>Add an HTTP or HTTPS link. Page indices start at zero. Coordinates are points from the page's top left.</summary>
    public void AddLink(int pageIndex, double x, double y, double width, double height, string url)
    {
        var sheet = LinkArea(pageIndex, x, y, width, height);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            throw new ArgumentException("Expected an absolute HTTP or HTTPS link.", nameof(url));
        sheet.Links.Add(new(x, y, width, height, uri.AbsoluteUri));
    }

    private Sheet LinkArea(int pageIndex, double x, double y, double width, double height)
    {
        if ((uint)pageIndex >= pages.Count) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        var sheet = pages[pageIndex];
        if (!(x >= 0 && y >= 0 && width > 0 && height > 0 && x + width <= sheet.Size.Width && y + height <= sheet.Size.Height))
            throw new ArgumentOutOfRangeException(nameof(width), "Link rectangle must be inside the page.");
        return sheet;
    }

    /// <summary>Return the entire document as an independent PDF byte array.</summary>
    public byte[] Encode()
    {
        using var buffer = new MemoryStream();
        Save(buffer);
        return buffer.ToArray();
    }

    /// <summary>Write a complete PDF to an empty writable stream without seeking or closing it.</summary>
    public void Save(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite || (output.CanSeek && (output.Length != 0 || output.Position != 0)))
            throw new ArgumentException("Expected an empty writable stream.", nameof(output));
        if (pages.Count == 0) throw new InvalidOperationException("Add at least one page.");
        var writer = new Writer(output);
        writer.Begin(this);
        writer.PrepareFonts(pages);
        foreach (var sheet in pages) writer.Page(sheet);
        writer.Finish(this);
    }

    // Objects 1 and 2 are the catalog and page tree. Write the tree after the pages
    // so transparent pages can allocate one extra object without a pre-scan.
    private sealed partial class Writer(Stream output)
    {
        private readonly List<long> offsets = [0, 0, 0];
        private readonly List<int> pageIds = [];
        private long position;

        private static string Number(double n) => n.ToString("0.######", CultureInfo.InvariantCulture);

        private void Write(ReadOnlySpan<byte> bytes)
        {
            output.Write(bytes);
            position += bytes.Length;
        }

        private void Text(string text) => Write(Encoding.ASCII.GetBytes(text));

        private int Object()
        {
            int id = offsets.Count;
            offsets.Add(position);
            Text($"{id} 0 obj\n");
            return id;
        }

        public void Begin(PdfDocument doc)
        {
            Write("%PDF-1.4\n%"u8);
            Write([0xe2, 0xe3, 0xcf, 0xd3, 10]);
            for (int i = 0; i < doc.PageCount; i++) pageIds.Add(Reserve());
            Catalog(doc);
        }

        private int Data(string dictionary, ReadOnlySpan<byte> data)
        {
            int id = Object();
            Text($"<< {dictionary}/Length {data.Length} >>\nstream\n");
            Write(data);
            Text("\nendstream\nendobj\n");
            return id;
        }

        private int Plane(RgbaImage image, bool alpha, int mask = 0)
        {
            using var compressed = new MemoryStream();
            var row = new byte[image.Width * (alpha ? 1 : 3)];
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            {
                var pixels = image.Pixels;
                int i = 0;
                for (int y = 0; y < image.Height; y++)
                {
                    int j = 0;
                    for (int x = 0; x < image.Width; x++, i += 4)
                    {
                        if (alpha) row[j++] = pixels[i + 3];
                        else
                        {
                            row[j++] = pixels[i];
                            row[j++] = pixels[i + 1];
                            row[j++] = pixels[i + 2];
                        }
                    }
                    zlib.Write(row);
                }
            }
            string colour = alpha ? "/DeviceGray" : rgbSpace;
            string extra = mask == 0 ? "" : $"/SMask {mask} 0 R ";
            return Data($"/Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} " +
                $"/ColorSpace {colour} /BitsPerComponent 8 /Filter /FlateDecode {extra}",
                compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        }

        private int Image(RgbaImage image)
        {
            int mask = 0;
            for (int i = 3; i < image.Pixels.Length; i += 4)
                if (image.Pixels[i] != 255) { mask = Plane(image, true); break; }
            return Plane(image, false, mask);
        }

        public void Page(Sheet sheet)
        {
            var page = sheet.Size;
            if (sheet.Scene is { } scene)
            {
                VectorPage(scene, sheet);
                return;
            }
            var image = sheet.Image!;
            int rgb = Image(image);
            double scale = Math.Min((page.Width - 2 * page.Margin) / image.Width,
                (page.Height - 2 * page.Margin) / image.Height);
            double w = image.Width * scale, h = image.Height * scale;
            string matrix = $"{Number(w)} 0 0 {Number(h)} {Number((page.Width - w) / 2)} {Number((page.Height - h) / 2)}";
            int content = Data("", Encoding.ASCII.GetBytes($"q\n{matrix} cm\n/Im Do\nQ\n"));
            WritePage(sheet, content, $"/XObject << /Im {rgb} 0 R >>");
        }

        private int Dictionary(string entries)
        {
            int id = Object();
            Text($"<< {entries} >>\nendobj\n");
            return id;
        }

        private void WritePage(Sheet sheet, int content, string resources)
        {
            var page = sheet.Size;
            var annotations = new StringBuilder();
            if (sheet.Links.Count > 0)
            {
                annotations.Append("/Annots [");
                foreach (var link in sheet.Links)
                {
                    string box = $"{Number(link.X)} {Number(page.Height - link.Y - link.Height)} " +
                        $"{Number(link.X + link.Width)} {Number(page.Height - link.Y)}";
                    string action = link.Uri is string uri
                        ? $"/A << /S /URI /URI <{Convert.ToHexString(Encoding.ASCII.GetBytes(uri))}> >>"
                        : $"/Dest [{pageIds[link.Destination]} 0 R /Fit]";
                    int id = Dictionary($"/Type /Annot /Subtype /Link /Rect [{box}] /Border [0 0 0] " +
                        action);
                    annotations.Append($"{id} 0 R ");
                }
                annotations.Append("] ");
            }
            StartObject(pageIds[nextPage++]);
            if (rgbSpace != "/DeviceRGB") resources += $" /ColorSpace << /DefaultRGB {rgbSpace} >>";
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Number(page.Width)} {Number(page.Height)}] " +
                $"{annotations}/Resources << {resources} >> /Contents {content} 0 R >>\nendobj\n");
        }

        public void Finish(PdfDocument doc)
        {
            var metadata = new StringBuilder();
            void Property(string name, string? value)
            {
                if (string.IsNullOrEmpty(value)) return;
                metadata.Append($"/{name} <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value))}> ");
            }
            Property("Author", doc.Author);
            Property("Title", doc.Title);
            Property("Subject", doc.Subject);
            Property("Keywords", doc.Keywords);
            string info = metadata.Length == 0 ? "" : $"/Info {Dictionary(metadata.ToString())} 0 R ";
            offsets[2] = position;
            Text($"2 0 obj\n<< /Type /Pages /Count {pageIds.Count} /Kids [");
            foreach (int id in pageIds) Text($"{id} 0 R ");
            Text("] >>\nendobj\n");
            long xref = position;
            if (xref > 9999999999L) throw new IOException("PDF exceeds the classic cross-reference limit.");
            Text($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++)
                Text(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Text($"trailer\n<< /Size {offsets.Count} /Root 1 0 R {info}>>\nstartxref\n{xref}\n%%EOF\n");
        }
    }
}
