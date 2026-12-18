global using static Dnet.Docling.PdfSyntax;
global using System.Globalization;
global using System.Text;
using Dnet.Docling;

namespace Dnet.Pdf;

/// <summary>A rectangle in unrotated PDF user units, measured from the bottom left.</summary>
public readonly record struct PdfBox(double X, double Y, double Width, double Height)
{
    internal List<object> Array()
    {
        if (Width < .001 || Height < .001) throw new ArgumentOutOfRangeException(nameof(Width));
        return [PdfDocument.N(X), PdfDocument.N(Y), PdfDocument.N(X+Width), PdfDocument.N(Y+Height)];
    }
}

/// <summary>Effective geometry after inheriting page tree attributes.</summary>
public readonly record struct PdfPageInfo(int ObjectId, PdfBox MediaBox, PdfBox CropBox, int Rotation);

/// <summary>Single-owner editable PDF object graph. Page indices start at zero.</summary>
public sealed partial class PdfDocument
{
    private readonly Dictionary<int,object> objects;
    private readonly Dictionary<Dict,ReadOnlyMemory<byte>> data = [];
    private readonly List<Reference> pages = [];
    private readonly HashSet<int> dirty = [];
    private readonly byte[] original = [];
    private readonly Reference root, tree;
    private readonly Dict catalog;
    private object? fileId;
    private object? info;
    private int next = 1;
    private const int MaxBytes = 128 * 1024 * 1024;
    // Leave headroom for offset arithmetic in the 32-bit syntax reader.
    private const int LargeLimit = 1792 * 1024 * 1024;
    private int saveLimit=MaxBytes;
    private const int MaxPages = 10000;
    private const int MaxObjects = 99999;
    private long addedBytes;
    private bool flat;
    private readonly Dictionary<int,int>? generations;

    internal static DoclingDocument PreviewModel(byte[] bytes,bool captureFonts=false)
    {
        if (bytes.Length>MaxBytes) throw Invalid();
        return PdfReader.Read(new PdfInput(bytes),allowBlank:true,captureFonts:captureFonts);
    }

    internal DoclingDocument ReadPreviewPage(int index,Action<string,int> report,CancellationToken cancellation) =>
        PdfReader.ReadDisplay(new PdfInput(original),index,cancellation,report);

    internal static int CountDisplayPages(byte[] pdf) => PdfReader.CountDisplayPages(pdf);

    // The collaboration owner never mutates its current revision in place.
    internal static PdfDocument OpenRevision(byte[] pdf)
    {
        if (pdf.Length>MaxBytes || !pdf.AsSpan().StartsWith("%PDF-"u8)) throw Invalid();
        return new(pdf);
    }

    internal Stream OpenOriginal() => new MemoryStream(original,false);

    internal static IEnumerable<(DocumentPage Page,IReadOnlyList<DocumentBlock> Blocks)> SearchRange(
        Stream source,int firstPage,int count,CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek) throw new ArgumentException("Expected a readable seekable stream.",nameof(source));
        cancellation.ThrowIfCancellationRequested();
        long origin=source.Position,length=source.Length-origin;
        if (length is <5 or >LargeLimit) throw Invalid();
        try
        {
            var input=new PdfInput(source,origin,(int)length,cancellation) { ReadBudget=MaxBytes };
            foreach (var (page,blocks,_) in PdfReader.ReadPages(input,cancellation,firstPage))
            {
                yield return (page,blocks);
                if (--count==0) yield break;
            }
        }
        finally { source.Position=origin; }
    }

    internal static DoclingDocument DisplayPage(Stream source,int index,CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek) throw new ArgumentException("Expected a readable seekable stream.",nameof(source));
        cancellation.ThrowIfCancellationRequested();
        long origin=source.Position,length=source.Length-origin;
        if (length is <5 or >LargeLimit) throw Invalid();
        try
        {
            var input=new PdfInput(source,origin,(int)length,cancellation) { ReadBudget=MaxBytes };
            return PdfReader.ReadDisplay(input,index,cancellation);
        }
        finally { source.Position=origin; }
    }

    /// <summary>Starts an empty document. Add at least one page before writing.</summary>
    public PdfDocument()
    {
        objects = [];
        tree = Add(new Dict { ["/Type"] = "/Pages" });
        catalog = new Dict { ["/Type"] = "/Catalog", ["/Pages"] = tree };
        root = Add(catalog);
        flat = true;
    }

    /// <summary>Parses an owned copy of a PDF, up to 128 MiB. Use OpenEncrypted for password-protected input.</summary>
    public static PdfDocument Open(ReadOnlySpan<byte> pdf) => Open(pdf,MaxBytes);

    /// <summary>Parses an owned copy with an explicit input budget up to 1792 MiB.
    /// A budget above 128 MiB applies to ordinary Save too. Use EditLarge to avoid the input copy.</summary>
    public static PdfDocument Open(ReadOnlySpan<byte> pdf,int maxBytes)
    {
        if (maxBytes is <5 or >LargeLimit) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        if (pdf.Length>maxBytes || !pdf.StartsWith("%PDF-"u8)) throw Invalid();
        return new PdfDocument(pdf.ToArray()){saveLimit=Math.Max(MaxBytes,maxBytes)};
    }

    /// <summary>Rebuilds a classic cross-reference table from a single unsigned revision with intact objects and
    /// trailer. Accepts a missing final EOF marker. Refuses ambiguous revisions and preserves object numbers.</summary>
    public static byte[] RebuildIndex(ReadOnlySpan<byte> pdf)
    {
        if (pdf.Length>MaxBytes || !pdf.StartsWith("%PDF-"u8)) throw Invalid();
        int at = pdf.LastIndexOf("trailer"u8);
        if (at<0 || at!=pdf.IndexOf("trailer"u8) || pdf[..at].IndexOf("%%EOF"u8)>=0 ||
            pdf.Length-at>1048576) throw new NotSupportedException("Expected a single classic trailer.");
        var tail = pdf[(at+7)..];
        var syntax = new PdfSyntax(Encoding.Latin1.GetString(tail)) { Editing=true };
        if (syntax.Value(syntax.Next()) is not Dict trailer || trailer.Get("/Root") is not Reference ||
            trailer.ContainsKey("/Prev") || trailer.ContainsKey("/XRefStm")) throw Invalid();
        var remaining = tail[syntax.Position..].Trim(" \t\r\n"u8);
        if (remaining.EndsWith("%%EOF"u8)) remaining = remaining[..^5].TrimEnd(" \t\r\n"u8);
        if (!remaining.IsEmpty && (!remaining.StartsWith("startxref"u8) ||
            !remaining[9..].Trim(" \t\r\n"u8).IsEmpty &&
            !int.TryParse(remaining[9..],NumberStyles.Integer,CultureInfo.InvariantCulture,out _))) throw Invalid();
        int end = at+7+syntax.Position;
        if (end>MaxBytes-7) throw Invalid();
        var repaired = new byte[end+7];
        pdf[..end].CopyTo(repaired);
        "\n%%EOF\n"u8.CopyTo(repaired.AsSpan(end));
        var doc = new PdfDocument(repaired);
        if (doc.RevisionCount!=1) throw Invalid();
        return doc.Save(PdfSaveMode.PreserveNumbers);
    }

    /// <summary>Reads a seekable input from the current position through its end into one owned buffer.
    /// Leaves the stream open. Defaults to 128 MiB. Explicit limits up to 1792 MiB also raise the
    /// output limit for ordinary Save. Prefer EditLarge for bounded memory.</summary>
    public static PdfDocument Open(Stream source,int maxBytes = MaxBytes,CancellationToken cancellation = default)
    {
        if (!source.CanRead || !source.CanSeek) throw new ArgumentException("Expected a readable seekable stream.",nameof(source));
        if (maxBytes is < 5 or > LargeLimit) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        cancellation.ThrowIfCancellationRequested();
        long length = source.Length-source.Position;
        if (length < 5 || length > maxBytes) throw Invalid();
        var owned = new byte[(int)length];
        int position = 0;
        while (position < owned.Length)
        {
            cancellation.ThrowIfCancellationRequested();
            int n = source.Read(owned,position,Math.Min(65536,owned.Length-position));
            if (n == 0) throw new EndOfStreamException();
            position += n;
        }
        if (!owned.AsSpan().StartsWith("%PDF-"u8)) throw Invalid();
        return new PdfDocument(owned){saveLimit=Math.Max(MaxBytes,maxBytes)};
    }

    /// <summary>Extracts distinct pages from a seekable PDF of up to 1792 MiB starting at its current position.
    /// Indexes objects through a 32 KiB window. Index reads and selected streams each have a 128 MiB budget.
    /// Leaves the stream open and restores its position. The result is independent of the source.</summary>
    public static PdfDocument ExtractPages(Stream source,int[] indices,CancellationToken cancellation=default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(indices);
        if (!source.CanRead || !source.CanSeek) throw new ArgumentException("Expected a readable seekable stream.",nameof(source));
        cancellation.ThrowIfCancellationRequested();
        long origin=source.Position,length=source.Length-origin;
        if (length is <5 or >LargeLimit) throw Invalid();
        try
        {
            var input=new PdfInput(source,origin,(int)length,cancellation){ ReadBudget=MaxBytes };
            if (!input.AsSpan(0,5).SequenceEqual("%PDF-"u8)) throw Invalid();
            var result=new PdfDocument();
            var indexed=new PdfDocument(input);
            input.ReadBudget=MaxBytes;
            result.Import(indexed,indices,cancellation:cancellation);
            return result;
        }
        finally { source.Position=origin; }
    }

    private readonly PdfInput? windowed;
    private bool expiredEditor;

    private PdfDocument(byte[] owned,Func<Dict,Dict,IPdfDecryption>? unlock=null) : this(new PdfInput(owned),unlock) { }

    private PdfDocument(PdfInput input,Func<Dict,Dict,IPdfDecryption>? unlock=null)
    {
        if (input.Buffer is { } owned) original=owned;
        else windowed=input;
        var index = PdfReader.EditingIndex(input,unlock);
        generations = index.Generations;
        objects = index.Objects;
        catalog = index.Catalog;
        info = index.Info;
        fileId = index.Id;
        RevisionCount = index.Updates + 1;
        if (objects.Count==0 || index.Size>MaxObjects+1 || objects.Keys.Any(k => k < 1 || k > MaxObjects)) throw Invalid();
        next = Math.Max(index.Size,objects.Keys.Max()+1);
        root = new Reference(objects.FirstOrDefault(p => p.Value == catalog).Key);
        if (root.Id == 0) throw Invalid();
        tree = catalog.Get("/Pages") is Reference r ? r : throw Invalid();
        var seen = new HashSet<int>();
        Visit(tree,0);
        if (pages.Count == 0) throw Invalid();
        foreach (var value in objects.Values)
            Inspect(value,0);
        RepairFormReferences();

        void Visit(Reference id,int depth)
        {
            if (depth > 64 || !seen.Add(id.Id)) throw Invalid();
            var node = Dictionary(id);
            if (node.Get("/Type") is "/Page")
            {
                if (pages.Count >= MaxPages) throw Invalid();
                pages.Add(id);
                return;
            }
            if (Resolve(node.Get("/Kids")) is not List<object> kids) throw Invalid();
            foreach (var child in kids) Visit(child is Reference kid ? kid : throw Invalid(),depth+1);
        }

        void Inspect(object value,int depth)
        {
            if (depth > 64) throw Invalid();
            if (value is List<object> list) foreach (var item in list) Inspect(item,depth+1);
            if (value is not Dict d) return;
            if (d.ContainsKey("/ByteRange") || d.Get("/Type") is "/Sig" or "/DocTimeStamp" ||
                d.Get("/FT") is "/Sig" && d.Get("/V") is not (null or "null")) HasSignatures = true;
            foreach (var item in d.Values) Inspect(item,depth+1);
        }
    }

    /// <summary>Number of pages in the working copy.</summary>
    public int PageCount => pages.Count;
    /// <summary>Source revisions, including the base revision. Zero for new documents.</summary>
    public int RevisionCount { get; }
    /// <summary>Whether the input contains recognized signatures. Signed inputs are read-only.</summary>
    public bool HasSignatures { get; private set; }
    /// <summary>Root catalog object number.</summary>
    public int CatalogId => root.Id;
    /// <summary>Lists the raw PDF keys of an indirect dictionary.</summary>
    public string[] Keys(int objectId) => Dictionary(new Reference(objectId)).Keys.ToArray();
    /// <summary>Returns the target object number of an indirect dictionary entry, or null.</summary>
    public int? ReferenceId(int objectId,string key) =>
        Dictionary(new Reference(objectId)).Get(key) is Reference r ? r.Id : null;
    /// <summary>Returns the original encoded stream bytes as an independent copy.</summary>
    public byte[] ReadStream(int objectId) => Bytes(Dictionary(new Reference(objectId))).ToArray();

    private ReadOnlyMemory<byte> Bytes(Dict d,long budget=MaxBytes)
    {
        if (data.TryGetValue(d,out var bytes)) return bytes;
        int length=SourceLength(d,budget);
        return windowed?.AsMemory(d.Offset,length) ?? original.AsMemory(d.Offset,length);
    }

    private int SourceLength(Dict d,long budget)
    {
        if (d.Offset == 0 || !int.TryParse(Resolve(d.Get("/Length")) as string,out int length) ||
            length < 0 || length > budget || length > d.Length || d.Length-length > 2) throw Invalid();
        return length;
    }

    private static InvalidDataException Invalid() => new("Invalid or oversized PDF structure.");
    private static string I(int n) => n.ToString(CultureInfo.InvariantCulture);
    internal static string N(double n) => double.IsFinite(n) && Math.Abs(n) <= 10000000
        ? n.ToString("0.######",CultureInfo.InvariantCulture) : throw new ArgumentOutOfRangeException(nameof(n));
    private static string Text(string s) => s.Length <= 32766
        ? "(\u00fe\u00ff"+Encoding.Latin1.GetString(Encoding.BigEndianUnicode.GetBytes(s))
        : throw new ArgumentOutOfRangeException(nameof(s));

    private void Writable()
    {
        ObjectDisposedException.ThrowIf(expiredEditor,this);
        if ((HasSignatures && !appendingSignature) || catalog.ContainsKey("/Perms"))
            throw new NotSupportedException("Editing a signed or certified document is disabled.");
    }

    private object? Resolve(object? value)
    {
        for (int i=0; value is Reference r; i++)
        {
            if (i > 32 || r.Generation != 0 || !objects.TryGetValue(r.Id,out value)) throw Invalid();
        }
        return value;
    }
    private Dict Dictionary(object? value) => Resolve(value) as Dict ?? throw Invalid();
    private Reference Add(object value)
    {
        if (next > MaxObjects) throw Invalid();
        objects.Add(next,value);
        dirty.Add(next);
        return new(next++);
    }
    private Reference StreamObject(Dict d,ReadOnlyMemory<byte> buffer)
    {
        if (addedBytes + buffer.Length > MaxBytes) throw Invalid();
        addedBytes += buffer.Length;
        data[d] = buffer;
        d["/Length"] = I(buffer.Length);
        return Add(d);
    }
    private Dict Edit(Reference r)
    {
        Writable();
        dirty.Add(r.Id);
        return Dictionary(r);
    }
    private object? Inherited(Dict d,string key)
    {
        for (int depth=0; depth<=64; depth++)
        {
            if (d.Get(key) is object item) return item;
            if (d.Get("/Parent") is not Reference r) return null;
            d = Dictionary(r);
        }
        throw Invalid();
    }
    private PdfBox Box(object value)
    {
        if (Resolve(value) is not List<object> { Count:4 } a) throw Invalid();
        double Coordinate(int i) => double.TryParse(Resolve(a[i]) as string,NumberStyles.Float,
            CultureInfo.InvariantCulture,out double n) && double.IsFinite(n) ? n : throw Invalid();
        double x = Coordinate(0), y = Coordinate(1), w = Coordinate(2)-x, h = Coordinate(3)-y;
        return w > 0 && h > 0 ? new PdfBox(x,y,w,h) : throw Invalid();
    }
    /// <summary>Reads unrotated page boxes and clockwise rotation in degrees.</summary>
    public PdfPageInfo Page(int index)
    {
        var id = pages[index];
        var d = Dictionary(id);
        var media = Box(Inherited(d,"/MediaBox") ?? throw Invalid());
        var crop = Inherited(d,"/CropBox") is object box ? Box(box) : media;
        if (!int.TryParse(Resolve(Inherited(d,"/Rotate")) as string ?? "0",out int angle) || angle%90 != 0)
            throw Invalid();
        return new(id.Id,media,crop,(angle%360+360)%360);
    }
    /// <summary>Updates the document information dictionary without discarding other properties.</summary>
    public void SetTitle(string title)
    {
        Writable();
        string value = Text(title);
        if (info == null) info = Add(new Dict());
        if (info is not Reference r) throw Invalid();
        Edit(r)["/Title"] = value;
    }
}
