using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Dnet.Docling;

// Bounded local-name tree for XML package parts. No DTD resolution, reflection or file access.
internal sealed class Part(string name)
{
    internal string Name => name;
    internal string Value = "";
    internal List<Part> Children { get; } = [];
    internal Dictionary<string, string>? Attributes;
    internal string Attr(string key) => Attributes?.GetValueOrDefault(key) ?? "";
    internal Part? Child(string key) => Children.Find(n => n.Name == key);
    internal IEnumerable<Part> All(string key)
    {
        foreach (var child in Children)
        {
            if (child.Name == key) yield return child;
            if (child.Children.Count > 0)
                foreach (var item in child.All(key)) yield return item;
        }
    }

    internal string Text()
    {
        if (Children.Count == 0) return Value;
        var result = new StringBuilder();
        Append(result);
        return result.ToString();
    }

    private void Append(StringBuilder output)
    {
        if (name is "br" or "line-break") output.Append('\n');
        else if (name == "tab") output.Append('\t');
        else if (name == "s" && Children.Count == 0) output.Append(' ');
        else output.Append(Value);
        foreach (var child in Children) child.Append(output);
    }

    internal static Part Parse(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes,false);
        return Parse(stream);
    }

    internal static Part Parse(Stream stream)
    {
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                MaxCharactersInDocument = 16 * 1024 * 1024
            });
            var stack = new Stack<Part>();
            var root = new Part("");
            stack.Push(root);
            int nodes = 0, attributes = 0;
            while (reader.Read())
            {
                // Attribute-rich Office files can approach the node limit independently.
                attributes += reader.AttributeCount;
                if (++nodes > 750000 || reader.Depth > 80 || reader.AttributeCount > 1024 || attributes > 750000)
                    throw new InvalidDataException("XML part too complex.");
                if (reader.NodeType == XmlNodeType.EndElement) stack.Pop();
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    var item = new Part(reader.LocalName);
                    stack.Peek().Children.Add(item);
                    if (reader.HasAttributes)
                    {
                        item.Attributes = [];
                        while (reader.MoveToNextAttribute())
                        {
                            item.Attributes[reader.LocalName] = reader.Value;
                            if (reader.Prefix.Length > 0) item.Attributes[reader.Name] = reader.Value;
                        }
                        reader.MoveToElement();
                    }
                    if (!reader.IsEmptyElement) stack.Push(item);
                }
                else if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace
                    || reader.NodeType == XmlNodeType.Whitespace && stack.Peek().Name == "t")
                    stack.Peek().Children.Add(new Part("#") { Value = reader.Value });
            }
            return root;
        }
        catch (XmlException ex) { throw new InvalidDataException("Invalid package XML.", ex); }
    }
}

internal sealed class Package : IDisposable
{
    private readonly ZipArchive archive;
    private int remaining = 48 * 1024 * 1024;
    private readonly Dictionary<string, int> media = [];
    internal readonly List<DocumentImage> Images = [];
    internal readonly List<DocumentBlock> Blocks = [];
    internal readonly List<DocumentPage> Pages = [];
    internal readonly Dictionary<string, string> Metadata = [];

    internal OfficeLayout Layout { get; }

    private Package(Stream input)
    {
        Layout = new OfficeLayout(Metadata);
        archive = new ZipArchive(input,ZipArchiveMode.Read,leaveOpen:true);
        try
        {
            if (archive.Entries.Count > 10000) throw new InvalidDataException("Too many archive members.");
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in archive.Entries)
            {
                string name = entry.FullName;
                if (!names.Add(name) || !ValidName(name))
                    throw new InvalidDataException("Duplicate or invalid package member.");
            }
        }
        catch { archive.Dispose(); throw; }
    }

    private static bool ValidName(ReadOnlySpan<char> name)
    {
        if (name.IndexOfAny('\\', ':', '\0') >= 0) return false;
        if (name.EndsWith("/")) name = name[..^1]; // Explicit directory entry.
        if (name.IsEmpty) return false;
        foreach (var range in name.Split('/'))
            if (name[range] is "" or "." or "..") return false;
        return true;
    }

    public void Dispose() => archive.Dispose();
    internal bool Has(string path) => archive.GetEntry(path) != null;
    internal IEnumerable<string> Names => archive.Entries.Select(e => e.FullName);
    internal DoclingDocument Finish() => new(Blocks, Pages, Images, Metadata);

    private ZipArchiveEntry Reserve(string path)
    {
        var entry = archive.GetEntry(path) ?? throw new InvalidDataException("Missing package part: " + path);
        if (entry.Length > 16 * 1024 * 1024 || entry.Length > remaining) throw new InvalidDataException("Package expansion limit.");
        remaining -= (int)entry.Length;
        return entry;
    }

    internal byte[] Bytes(string path)
    {
        var entry = Reserve(path);
        using var input = entry.Open();
        using var stream = new CheckedEntry(input,entry);
        var data = new byte[(int)entry.Length];
        stream.ReadExactly(data);
        stream.Verify();
        return data;
    }

    // XmlReader consumes the decompressor directly. Count actual bytes as
    // well as reserving the declared length against the package budget.
    internal Part Xml(string path)
    {
        var entry = Reserve(path);
        using var input = entry.Open();
        using var limited = new CheckedEntry(input,entry);
        var root = Part.Parse(limited);
        limited.Verify();
        return root;
    }

    private sealed class CheckedEntry(Stream input,ZipArchiveEntry entry) : Stream
    {
        private readonly int size = (int)entry.Length;
        private int consumed;
        private uint crc = uint.MaxValue;

        internal void Verify()
        {
            if (consumed != size || input.ReadByte() != -1 || ~crc != entry.Crc32)
                throw new InvalidDataException("Invalid package entry length or checksum.");
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => size;
        public override long Position { get => consumed; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer,int offset,int count) => Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer)
        {
            if (consumed == size || buffer.IsEmpty) return 0;
            int n = input.Read(buffer[..Math.Min(buffer.Length,size-consumed)]);
            if (n == 0) throw new InvalidDataException("Truncated package entry.");
            crc = Crc32.Update(crc,buffer[..n]);
            consumed += n;
            return n;
        }
        public override void Flush() { }
        public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count) => throw new NotSupportedException();
    }

    internal Part Optional(string path) => Has(path) ? Xml(path) : new Part("");

    internal static string Relative(string source, string target)
    {
        string path = target.StartsWith('/') ? target : source[..(source.LastIndexOf('/') + 1)] + target;
        var segments = new List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == "..")
            {
                if (segments.Count == 0) throw new InvalidDataException("Invalid resource path.");
                segments.RemoveAt(segments.Count - 1);
            }
            else segments.Add(part);
        }
        return string.Join("/", segments);
    }

    internal Dictionary<string, string> Relations(string source)
    {
        var result = new Dictionary<string, string>();
        string rel = "_rels/" + source[(source.LastIndexOf('/') + 1)..] + ".rels";
        foreach (var item in Optional(Relative(source, rel)).All("Relationship"))
        {
            string target = item.Attr("Target");
            if (item.Attr("TargetMode") == "External")
            {
                if (target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    result[item.Attr("Id")] = target;
            }
            else result[item.Attr("Id")] = Relative(source, target);
        }
        return result;
    }

    internal void Image(string? path, string alt, int? page = null)
    {
        if (path == null || !Has(path)) return;
        if (!media.TryGetValue(path, out int index))
        {
            var image = Media.Create(path, Bytes(path));
            if (image == null) return;
            media[path] = index = Images.Count;
            Images.Add(image);
        }
        Blocks.Add(Media.Block(Images[index], index, alt, page));
    }

    internal static DoclingDocument Read(byte[] bytes, string ext)
    {
        using var input = new MemoryStream(bytes,false);
        return Read(input,ext);
    }

    internal static DoclingDocument Read(Stream input,string ext,IReadOnlyDictionary<string,byte[]>? fonts = null)
    {
        using var package = new Package(input);
        if (fonts != null) package.Layout.UseFonts(fonts);
        var core = package.Optional("docProps/core.xml");
        foreach (var name in new[] { "title", "subject", "creator", "description", "created", "modified", "keywords" })
            if (core.All(name).FirstOrDefault() is { } node) package.Metadata[name] = node.Text();
        switch (ext)
        {
            case "docx":
                package.Layout.ReadWordFonts(package);
                WordReader.Read(package);
                break;
            case "xlsx": Office.Sheets(package); break;
            case "pptx": Office.Slides(package); break;
            case "epub": Office.Book(package); break;
            default: Office.OpenDocument(package); break;
        }
        return package.Finish();
    }
}

internal static class Media
{
    internal static DocumentImage? Create(string path, byte[] bytes)
    {
        var data = bytes.AsSpan();
        string? mime = data.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]) ? "image/png"
            : data.StartsWith((ReadOnlySpan<byte>)[255, 216, 255]) ? "image/jpeg"
            : data.StartsWith((ReadOnlySpan<byte>)[0,0,0,12,106,80,32,32,13,10,135,10]) ? "image/jp2"
            : data.StartsWith((ReadOnlySpan<byte>)[255,79,255,81]) ? "image/j2c"
            : data.StartsWith("GIF8"u8) ? "image/gif"
            : data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8) ? "image/webp" : null;
        return mime == null ? null : new DocumentImage(path[(path.LastIndexOf('/') + 1)..], mime, bytes);
    }

    internal static DocumentBlock Block(DocumentImage image, int index, string alt, int? page = null) =>
        new DocumentBlock(BlockKind.Picture, "![" + alt.Replace("]", "\\]") + "](" + image.Name.Replace(")", "%29") + ")", PageNumber: page)
        { ImageIndex = index, AlternativeText = alt };
}
