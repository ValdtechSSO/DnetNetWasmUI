using System.IO.Compression;
using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Sequential object index for non-incremental files. Skip binary streams by length,
// then walk /Kids in logical order and decompress only the streams needed for text.
internal sealed class PdfReader(byte[] bytes)
{
    private readonly Dictionary<int, object> objects = [];
    private readonly Dictionary<Dict, PdfFont> fonts = [];
    private readonly HashSet<Dict> visited = [];
    private readonly List<DocumentBlock> blocks = [];
    private int page, remaining = 32 * 1024 * 1024;

    public static DoclingDocument Read(byte[] bytes)
    {
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) throw new InvalidDataException("Missing PDF header.");
        var reader = new PdfReader(bytes);
        var catalog = reader.Index();
        reader.Visit(reader.Dictionary(catalog.Get("/Pages")), null, 0);
        if (reader.blocks.Count == 0) throw new NotSupportedException("No extractable PDF text. OCR is unavailable.");
        return new DoclingDocument(reader.blocks);
    }

    private Dict Index()
    {
        string source = Encoding.Latin1.GetString(bytes);
        var input = new PdfSyntax(source);
        var packed = new List<Dict>();
        object? root = null;
        string token;
        while ((token = input.Next()) != "")
        {
            if (token == "xref")
            {
                while ((token = input.Next()) != "" && token != "trailer") { }
            }
            if (token == "trailer")
            {
                var trailer = Dictionary(input.Value(input.Next()));
                CheckTrailer(trailer);
                root = trailer.Get("/Root");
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
        if (source.AsSpan(eof + 5).Trim().Length != 0) throw new NotSupportedException("Additional data after PDF revision.");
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
        return Dictionary(root);
    }

    private static void CheckTrailer(Dict trailer)
    {
        if (trailer.ContainsKey("/Encrypt")) throw new NotSupportedException("Encrypted PDF.");
        if (trailer.ContainsKey("/Prev")) throw new NotSupportedException("Incremental PDF revisions.");
    }

    private object? Resolve(object? value)
    {
        if (value is not Reference reference) return value;
        if (objects.TryGetValue(reference.Id, out var item)) return item;
        throw new InvalidDataException("Missing PDF object.");
    }

    private Dict Dictionary(object? value) => Resolve(value) as Dict ?? throw new InvalidDataException("Expected PDF dictionary.");

    private void Visit(Dict node, Dict? resources, int depth)
    {
        if (depth > 48 || !visited.Add(node)) throw new InvalidDataException("Invalid PDF page tree.");
        if (node.Get("/Resources") is { } own) resources = Dictionary(own);
        if (node.Get("/Type") is "/Pages" && Resolve(node.Get("/Kids")) is List<object> kids)
        {
            foreach (var child in kids) Visit(Dictionary(child), resources, depth + 1);
            return;
        }
        if (node.Get("/Type") is not "/Page") throw new InvalidDataException("Expected a PDF page.");
        page++;
        if (Resolve(node.Get("/Contents")) is not { } contents) return;
        var fontSet = Resolve(resources?.Get("/Font")) as Dict;
        var text = new PdfText(name => GetFont(fontSet, name));
        if (contents is List<object> streams)
        {
            foreach (var part in streams) text.Append(StreamText(Dictionary(part)));
        }
        else text.Append(StreamText(Dictionary(contents)));
        string value = text.Finish();
        if (value.Length != 0) blocks.Add(new DocumentBlock(BlockKind.Paragraph, value, PageNumber: page));
    }

    private PdfFont GetFont(Dict? set, string name)
    {
        if (set?.Get(name) is not { } item) return PdfFont.Default;
        var dict = Dictionary(item);
        if (fonts.TryGetValue(dict, out var cached)) return cached;
        if (dict.Get("/ToUnicode") is { } map)
            return fonts[dict] = new PdfFont(StreamText(Dictionary(map)));
        if (dict.Get("/Subtype") is "/Type0") throw new NotSupportedException("Composite PDF font without ToUnicode.");
        return PdfFont.Default;
    }

    private string StreamText(Dict dict)
    {
        if (dict.Offset == 0) throw new InvalidDataException("Missing PDF stream.");
        object? filter = Resolve(dict.Get("/Filter"));
        if (filter is List<object> filters && filters.Count == 1) filter = filters[0];
        if (filter == null)
        {
            if ((remaining -= dict.Length) < 0) throw new InvalidDataException("PDF content exceeds 32 MiB.");
            return Encoding.Latin1.GetString(bytes, dict.Offset, dict.Length);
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
        return Encoding.Latin1.GetString(output.GetBuffer(), 0, (int)output.Length);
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
