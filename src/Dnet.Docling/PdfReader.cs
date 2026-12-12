using System.IO.Compression;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Index the base revision, then apply validated classic xref updates in order.
internal sealed class PdfReader(byte[] bytes)
{
    private readonly Dictionary<int, object> objects = [];
    private readonly Dictionary<Dict, PdfFont> fonts = [];
    private readonly HashSet<Dict> visited = [];
    private readonly List<DocumentBlock> blocks = [];
    private readonly List<DocumentPage> pages = [];
    private readonly List<DocumentImage> images = [];
    private readonly Dictionary<string, string> metadata = [];
    private readonly Dictionary<Dict, int> resourcesByImage = [];
    private int page, remaining = 32 * 1024 * 1024;

    public static DoclingDocument Read(byte[] bytes)
    {
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) throw new InvalidDataException("Missing PDF header.");
        var reader = new PdfReader(bytes);
        var catalog = reader.Index();
        reader.Bookmarks(catalog);
        reader.Visit(reader.Dictionary(catalog.Get("/Pages")), null, null, null, 0);
        PdfLayout.Margins(reader.blocks, reader.pages);
        if (reader.blocks.Count == 0) throw new NotSupportedException("No extractable PDF text. OCR is unavailable.");
        return new DoclingDocument(reader.blocks, reader.pages, reader.images, reader.metadata);
    }

    private Dict Index()
    {
        string source = Encoding.Latin1.GetString(bytes);
        var input = new PdfSyntax(source);
        var packed = new List<Dict>();
        object? root = null;
        int frontXref = -1, mainXref = -1;
        object? frontRoot = null;
        string token;
        while ((token = input.Next()) != "")
        {
            int xref = -1;
            if (token == "xref")
            {
                xref = input.Position - token.Length;
                while ((token = input.Next()) != "" && token != "trailer") { }
            }
            if (token == "trailer")
            {
                var trailer = Dictionary(input.Value(input.Next()));
                if (xref >= 0 && frontXref == -1 && objects.Count == 1 &&
                    objects.Values.First() is Dict header && header.ContainsKey("/Linearized"))
                {
                    // A linearized PDF puts the first-page xref before its objects.
                    // Its /Prev points forward, and startxref 0 is only a placeholder.
                    CheckTrailer(trailer, firstPage: true);
                    if (!int.TryParse(trailer.Get("/Prev") as string, out mainXref) ||
                        mainXref <= input.Position || mainXref >= source.Length ||
                        input.Next() != "startxref" || input.Next() != "0")
                        throw new InvalidDataException("Invalid first-page PDF index.");
                    frontXref = xref;
                    frontRoot = trailer.Get("/Root");
                    continue;
                }
                CheckTrailer(trailer);
                if (frontXref >= 0 && (xref != mainXref || input.Next() != "startxref" ||
                    !int.TryParse(input.Next(), out int start) || start != frontXref))
                    throw new InvalidDataException("Mismatched linearized PDF indexes.");
                root = frontRoot ?? trailer.Get("/Root");
                break;
            }
            if (!int.TryParse(token, out int id) || !int.TryParse(input.Next(), out _) || input.Next() != "obj")
                throw new InvalidDataException("Expected a PDF object.");
            var value = input.Value(input.Next());
            objects[id] = value;
            string marker = input.Next();
            if (value is Dict dict && marker == "stream")
            {
                input.SkipStream(dict);
                marker = input.Next();
                if (dict.Get("/Type") is "/ObjStm") packed.Add(dict);
                if (dict.Get("/Type") is "/XRef")
                {
                    CheckTrailer(dict);
                    root = dict.Get("/Root");
                }
            }
            if (marker != "endobj") throw new InvalidDataException("Missing endobj.");
            if (root != null) break;
        }
        // Never silently return the first (possibly redacted later) revision.
        int eof = source.IndexOf("%%EOF", input.Position, StringComparison.Ordinal);
        if (eof < 0) throw new InvalidDataException("Missing PDF end marker.");
        foreach (var group in packed)
        {
            var stream = StreamText(group);
            var index = new PdfSyntax(stream);
            if (!int.TryParse(group.Get("/First") as string, out int first) || first < 0 || first > stream.Length ||
                !int.TryParse(group.Get("/N") as string, out int count) || count is < 0 or > 100_000)
                throw new InvalidDataException("Invalid object stream header.");
            var data = new PdfSyntax(stream);
            for (int i = 0; i < count; i++)
            {
                if (!int.TryParse(index.Next(), out int id) || !int.TryParse(index.Next(), out int offset)
                    || offset < 0 || offset >= stream.Length - first || objects.Count >= 100_000)
                    throw new InvalidDataException("Invalid object stream offset.");
                data.Position = first + offset;
                objects[id] = data.Value(data.Next());
            }
        }
        if (!source.AsSpan(eof + 5).Trim().IsEmpty)
            root = ApplyUpdates(source, eof, root);
        return Dictionary(root);
    }

    private object? ApplyUpdates(string source, int baseEnd, object? root)
    {
        int marker = source.LastIndexOf("startxref", baseEnd, StringComparison.Ordinal);
        if (marker < 0 || !int.TryParse(source.AsSpan(marker + 9, baseEnd - marker - 9), out int previous) ||
            previous < 0 || previous >= baseEnd) throw Unsupported();
        int end = baseEnd;
        var input = new PdfSyntax(source);
        for (int revision = 0; revision < 64; revision++)
        {
            int eof = source.IndexOf("%%EOF", end + 5, StringComparison.Ordinal);
            if (eof < 0) throw Unsupported();
            marker = source.LastIndexOf("startxref", eof, StringComparison.Ordinal);
            if (marker < end + 5 || !int.TryParse(source.AsSpan(marker + 9, eof - marker - 9), out int xref) ||
                xref <= end || xref >= marker) throw Unsupported();
            input.Position = xref;
            if (input.Next() != "xref") throw Unsupported();
            var offsets = new Dictionary<int, int>();
            string token;
            while ((token = input.Next()) != "trailer")
            {
                if (!int.TryParse(token, out int first) || first < 0 || !int.TryParse(input.Next(), out int count) ||
                    count < 0 || (long)first + count > 100_000) throw Unsupported();
                for (int j = 0; j < count; j++)
                {
                    if (!int.TryParse(input.Next(), out int offset) || !int.TryParse(input.Next(), out int generation)) throw Unsupported();
                    string state = input.Next();
                    if (state == "f") objects.Remove(first + j);
                    else if (state != "n" || generation != 0 || offset <= end || offset >= xref || !offsets.TryAdd(first + j, offset))
                        throw Unsupported();
                }
            }
            if (input.Value(input.Next()) is not Dict trailer || trailer.ContainsKey("/Encrypt") || trailer.ContainsKey("/XRefStm") ||
                !int.TryParse(trailer.Get("/Prev") as string, out int prev) || prev != previous || input.Next() != "startxref")
                throw Unsupported();
            root = trailer.Get("/Root") ?? root;
            foreach (var (id, offset) in offsets)
            {
                input.Position = offset;
                if (!int.TryParse(input.Next(), out int number) || number != id || input.Next() != "0" || input.Next() != "obj")
                    throw Unsupported();
                var updated = input.Value(input.Next());
                string next = input.Next();
                if (updated is Dict stream && next == "stream")
                {
                    if (stream.Get("/Type") is "/ObjStm" or "/XRef") throw Unsupported();
                    input.SkipStream(stream);
                    next = input.Next();
                }
                if (next != "endobj" || input.Position > xref) throw Unsupported();
                objects[id] = updated;
            }
            previous = xref;
            end = eof;
            if (source.AsSpan(eof + 5).Trim().IsEmpty) return root;
        }
        throw Unsupported();
        static NotSupportedException Unsupported() => new("Unsupported incremental PDF revision.");
    }

    private void Bookmarks(Dict catalog)
    {
        if (Resolve(catalog.Get("/Outlines")) is not Dict outlines) return;
        var seen = new HashSet<Dict>();
        var stack = new Stack<object?>();
        stack.Push(outlines.Get("/First"));
        while (stack.TryPop(out var entry))
        {
            if (Resolve(entry) is not Dict node || !seen.Add(node)) continue;
            if (node.Get("/Title") is string title && title.StartsWith('('))
                metadata["bookmark." + seen.Count] = title.StartsWith("(\u00fe\u00ff", StringComparison.Ordinal)
                    ? Encoding.BigEndianUnicode.GetString(Encoding.Latin1.GetBytes(title[3..])) : title[1..];
            stack.Push(node.Get("/Next"));
            stack.Push(node.Get("/First"));
        }
    }

    private static void CheckTrailer(Dict trailer, bool firstPage = false)
    {
        if (trailer.ContainsKey("/Encrypt")) throw new NotSupportedException("Encrypted PDF.");
        if (!firstPage && trailer.ContainsKey("/Prev")) throw new NotSupportedException("Incremental PDF revisions.");
    }

    private object? Resolve(object? value)
    {
        if (value is not Reference reference) return value;
        if (objects.TryGetValue(reference.Id, out var item)) return item;
        throw new InvalidDataException("Missing PDF object.");
    }

    private Dict Dictionary(object? value) => Resolve(value) as Dict ?? throw new InvalidDataException("Expected PDF dictionary.");

    private readonly record struct PageBounds(double Left, double Bottom, double Right, double Top)
    {
        internal PageBounds Intersect(PageBounds crop)
        {
            var result = new PageBounds(Math.Max(Left, crop.Left), Math.Max(Bottom, crop.Bottom),
                Math.Min(Right, crop.Right), Math.Min(Top, crop.Top));
            return result.Right > result.Left && result.Top > result.Bottom ? result : this;
        }
    }

    private PageBounds? Bounds(object? value)
    {
        if (Resolve(value) is not List<object> { Count: 4 } coordinates) return null;
        double At(int i) => PdfText.Number(Resolve(coordinates[i]) as string);
        double x = At(0), y = At(1), x2 = At(2), y2 = At(3);
        if (x == x2 || y == y2) return null;
        return new PageBounds(Math.Min(x, x2), Math.Min(y, y2), Math.Max(x, x2), Math.Max(y, y2));
    }

    private void Visit(Dict node, Dict? resources, PageBounds? media, PageBounds? crop, int depth)
    {
        if (depth > 48 || !visited.Add(node)) throw new InvalidDataException("Invalid PDF page tree.");
        if (node.Get("/Resources") is { } own) resources = Dictionary(own);
        media = Bounds(node.Get("/MediaBox")) ?? media;
        crop = Bounds(node.Get("/CropBox")) ?? crop;
        if (node.Get("/Type") is "/Pages" && Resolve(node.Get("/Kids")) is List<object> kids)
        {
            foreach (var child in kids) Visit(Dictionary(child), resources, media, crop, depth + 1);
            return;
        }
        if (node.Get("/Type") is not "/Page") throw new InvalidDataException("Expected a PDF page.");
        page++;
        // All page-relative coordinates use the unrotated visible page. The viewer
        // applies display rotation when mapping them to its viewport.
        var visible = media != null && crop != null ? media.Value.Intersect(crop.Value) : media ?? crop ?? default;
        double width = visible.Right - visible.Left, height = visible.Top - visible.Bottom;
        pages.Add(new(page, width, height));
        if (Resolve(node.Get("/Annots")) is List<object> annotations)
        {
            foreach (var annot in annotations)
            {
                if (Resolve(annot) is not Dict a) continue;
                string key = "page." + page + ".annotation." + metadata.Count;
                if (Resolve(a.Get("/A")) is Dict action && action.Get("/URI") is string uri) metadata[key] = uri.TrimStart('(');
                else if (a.Get("/Contents") is string note) metadata[key] = note.TrimStart('(');
                else if (a.Get("/T") is string title) metadata[key] = title.TrimStart('(') + "=" + (a.Get("/V") as string)?.TrimStart('(');
            }
        }
        if (Resolve(node.Get("/Contents")) is not { } contents) return;
        var runs = new List<PdfRun>();
        var text = Interpreter(resources, PdfMatrix.Identity.Shift(-visible.Left, -visible.Bottom), 0);
        if (contents is List<object> streams)
        {
            foreach (var part in streams) text.Append(StreamText(Dictionary(part)));
        }
        else text.Append(StreamText(Dictionary(contents)));
        text.Finish();
        PdfLayout.Emit(runs, pages[^1], blocks);

        static double N(object token) => PdfText.Number(token as string);
        PdfText Interpreter(Dict? scope, PdfMatrix transform, int nesting)
        {
            if (nesting > 16) throw new InvalidDataException("PDF form recursion limit.");
            var fonts = Resolve(scope?.Get("/Font")) as Dict;
            var objects = Resolve(scope?.Get("/XObject")) as Dict;
            return new PdfText(transform, height, name => GetFont(fonts, name), (name, matrix) =>
            {
                if (Resolve(objects?.Get(name)) is not Dict obj) return;
                if (obj.Get("/Subtype") is "/Image")
                {
                    if (!resourcesByImage.TryGetValue(obj, out int index))
                    {
                        if (obj.Length <= 0) return;
                        DocumentImage? image;
                        if (obj.Get("/Filter") is "/DCTDecode")
                        {
                            if ((remaining -= obj.Length) < 0) throw new InvalidDataException("Image limit.");
                            image = Media.Create("image-" + images.Count + ".jpg", bytes.AsSpan(obj.Offset, obj.Length).ToArray());
                        }
                        else if (obj.Get("/Filter") is null or "/FlateDecode" or "/Fl")
                            image = PdfImage.Decode(obj, images.Count, StreamData, Resolve);
                        else return;
                        if (image == null) return;
                        resourcesByImage[obj] = index = images.Count;
                        images.Add(image);
                    }
                    var box = new DocumentBox(matrix.E + Math.Min(0, matrix.A) + Math.Min(0, matrix.C),
                        height - matrix.F - Math.Max(0, matrix.B) - Math.Max(0, matrix.D),
                        matrix.E + Math.Max(0, matrix.A) + Math.Max(0, matrix.C),
                        height - matrix.F - Math.Min(0, matrix.B) - Math.Min(0, matrix.D));
                    blocks.Add(Media.Block(images[index], index, "", page) with { Box = box });
                }
                else if (obj.Get("/Subtype") is "/Form")
                {
                    if (obj.Get("/Matrix") is List<object> m && m.Count == 6)
                        matrix = matrix.Apply(new(N(m[0]), N(m[1]), N(m[2]), N(m[3]), N(m[4]), N(m[5])));
                    var nested = Interpreter(Resolve(obj.Get("/Resources")) as Dict ?? scope, matrix, nesting + 1);
                    nested.Append(StreamText(obj));
                    nested.Finish();
                }
            }, runs);
        }
    }

    private PdfFont GetFont(Dict? set, string name)
    {
        if (set?.Get(name) is not { } item) return PdfFont.Default;
        var dict = Dictionary(item);
        if (fonts.TryGetValue(dict, out var cached)) return cached;
        string? cmap = dict.Get("/ToUnicode") is { } map ? StreamText(Dictionary(map)) : null;
        if (cmap == null && dict.Get("/Subtype") is "/Type0") throw new NotSupportedException("Composite PDF font without ToUnicode.");
        return fonts[dict] = new PdfFont(dict, cmap, Resolve);
    }

    private string StreamText(Dict dict) => Encoding.Latin1.GetString(StreamData(dict).Span);

    private ReadOnlyMemory<byte> StreamData(Dict dict)
    {
        if (dict.Offset == 0) throw new InvalidDataException("Missing PDF stream.");
        object? filter = Resolve(dict.Get("/Filter"));
        if (filter is List<object> filters && filters.Count == 1) filter = filters[0];
        if (filter == null)
        {
            if ((remaining -= dict.Length) < 0) throw new InvalidDataException("PDF content exceeds 32 MiB.");
            return bytes.AsMemory(dict.Offset, dict.Length);
        }
        using var buffer = filter switch
        {
            "/FlateDecode" or "/Fl" => new MemoryStream(bytes, dict.Offset, dict.Length, false),
            List<object> chain when chain is ["/ASCII85Decode", "/FlateDecode"] => DecodeAscii85(bytes.AsSpan(dict.Offset, dict.Length)),
            _ => throw new NotSupportedException("Unsupported PDF stream filter.")
        };
        using var zlib = new ZLibStream(buffer, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var chunk = new byte[8192];
        int count;
        while ((count = zlib.Read(chunk, 0, chunk.Length)) > 0)
        {
            if ((remaining -= count) < 0) throw new InvalidDataException("PDF content exceeds 32 MiB.");
            output.Write(chunk, 0, count);
        }
        return output.GetBuffer().AsMemory(0, (int)output.Length);
    }

    private static MemoryStream DecodeAscii85(ReadOnlySpan<byte> data)
    {
        var result = new MemoryStream();
        ulong group = 0;
        int digits = 0;
        for (int i = 0; i < data.Length; i++)
        {
            byte c = data[i];
            if (c is 0 or 9 or 10 or 12 or 13 or 32) continue;
            bool end = c == '~' && i + 1 < data.Length && data[i + 1] == '>';
            if (end)
            {
                if (digits == 1) throw new InvalidDataException("Short ASCII85 group.");
                for (int j = digits; j < 5; j++) group = group * 85 + 84;
            }
            else if (c == 'z' && digits == 0) digits = 5;
            else if (c is >= 33 and <= 117)
            {
                group = group * 85 + c - 33;
                if (++digits < 5) continue;
            }
            else throw new InvalidDataException("Invalid ASCII85 digit.");
            if (group > uint.MaxValue || result.Length > 32 * 1024 * 1024)
                throw new InvalidDataException("ASCII85 limit exceeded.");
            for (int j = 0; j < digits - 1; j++) result.WriteByte((byte)(group >> (24 - 8 * j)));
            if (end)
            {
                result.Position = 0;
                return result;
            }
            group = 0;
            digits = 0;
        }
        throw new InvalidDataException("Missing ASCII85 terminator.");
    }
}
