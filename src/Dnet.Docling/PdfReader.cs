using System.Text;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

/// <summary>Raised when a PDF needs a supplied password. Use ConvertProtectedPdf or ConvertProtectedPdfAsync
/// to retry the document after asking for its password.</summary>
public sealed class PdfPasswordRequiredException : UnauthorizedAccessException
{
    internal PdfPasswordRequiredException(int revision) : base("PDF password required.") => Revision = revision;

    /// <summary>Standard security handler revision. Revisions 2 to 4 use PDFDocEncoding and 5 to 6 use UTF-8.</summary>
    public int Revision { get; }
}

internal sealed class PdfRecipientRequiredException : NotSupportedException { }

// Keep cryptography out of AOT applications that only call Convert.
internal interface IPdfDecryption : IDisposable
{
    object Decode(object value,int id,int generation,byte[] buffer,Func<object?,object?> resolve);
}

// Index the base revision, then apply validated xref updates in order.
internal sealed partial class PdfReader(PdfInput bytes)
{
    private readonly Dictionary<int, object> objects = [];
    // Shared tokenizer retains the per-object-stream value budget. Entries are
    // replaced on first lookup, so dictionary identity and updates are preserved.
    private sealed record PackedValue(PdfSyntax Stream,int Position);
    private readonly Dictionary<Dict, PdfFont> fonts = [];
    private PdfSubstitution? substitutes;
    private readonly PdfTrueType.Budget fontBudget = new();
    private readonly PathBudget pathBudget = new();
    private readonly HashSet<Dict> visited = [];
    private readonly List<DocumentBlock> blocks = [];
    private readonly List<DocumentPage> pages = [];
    private readonly List<DocumentImage> images = [];
    private readonly Dictionary<string, string> metadata = [];
    private readonly Dictionary<(Dict Image, PdfColorSpace? Space, PdfIntent Intent, int Ink), int> resourcesByImage = [];
    private long imageBudget = 48000000;
    private int descriptionBudget = 4 * 1024 * 1024;

    private void ReserveImage(Dict image)
    {
        if (int.TryParse(image.Get("/Width") as string,out int w) && int.TryParse(image.Get("/Height") as string,out int h) &&
            w > 0 && h > 0 && (imageBudget -= (long)w*h) < 0) throw new InvalidDataException("PDF image pixel limit.");
    }
    private int page, remaining = 32 * 1024 * 1024;

    private readonly Dictionary<(string Font,string Tag),DocumentFontAxis> axes = [];
    private IReadOnlyDictionary<(string Font,string Tag),double>? variations;

    internal delegate (string Chain,string? Revocation) ChainCheck(ReadOnlyMemory<byte> signer,
        IReadOnlyList<ReadOnlyMemory<byte>> intermediates,DateTimeOffset? timestamp,IReadOnlyList<string>? requiredChain);
    private ChainCheck? checkChain;
    // Security handlers decode streams in place. ByteRange always refers to the original file.
    private PdfInput? signedInput;
    private int updateCount;

    public static DoclingDocument Read(byte[] bytes, IReadOnlyDictionary<(string Font,string Tag),double>? variations = null,
        Func<Dict,Dict,IPdfDecryption>? unlock = null, IReadOnlyDictionary<string,byte[]>? fonts = null,
        IReadOnlyDictionary<string,string>? fields = null, ChainCheck? checkChain = null,
        Action<string,ReadOnlyMemory<byte>>? addEvidence = null) =>
        Read(new PdfInput(bytes),variations,unlock,fonts,fields,checkChain,addEvidence);

    internal static DoclingDocument Read(PdfInput bytes,IReadOnlyDictionary<(string Font,string Tag),double>? variations = null,
        Func<Dict,Dict,IPdfDecryption>? unlock = null,IReadOnlyDictionary<string,byte[]>? fonts = null,
        IReadOnlyDictionary<string,string>? fields = null,ChainCheck? checkChain = null,
        Action<string,ReadOnlyMemory<byte>>? addEvidence = null,bool allowBlank = false,bool captureFonts = false,PdfInput? signatureInput=null)
    {
        if (bytes.Length < 5 || !bytes.AsSpan(0,5).SequenceEqual("%PDF-"u8)) throw new InvalidDataException("Missing PDF header.");
        var reader = new PdfReader(bytes) { variations = variations, checkChain = checkChain };
        reader.signedInput=signatureInput;
        reader.fontBudget.CaptureFonts = captureFonts;
        if (fonts is { Count: > 0 }) reader.substitutes = new(fonts,reader.fontBudget);
        var catalog = reader.Index(unlock);
        if (addEvidence != null) reader.ReadDss(catalog,addEvidence);
        reader.FindOutputProfile(catalog);
        reader.acroForm = reader.Optional(catalog.Get("/AcroForm")) as Dict;
        reader.ReadFields(catalog,fields);
        if (checkChain != null) reader.LinkTimestamps(bytes.Length);
        if (fields != null && reader.applied.Count != fields.Count)
            throw new ArgumentException("Unknown or noneditable PDF field.",nameof(fields));
        reader.ReadStructure(catalog);
        foreach (var _ in reader.Visit(reader.Dictionary(catalog.Get("/Pages")), null, null, null, 0, 0)) { }
        PdfLayout.Margins(reader.blocks, reader.pages);
        if ((!allowBlank || reader.pages.Count == 0) && reader.blocks.Count == 0 && reader.editable.Count == 0 &&
            !reader.pages.Any(p => p.Shapes.Count > 0 || p.ArtifactWords.Count > 0 || p.ArtifactPictures.Count > 0))
            throw new NotSupportedException("No extractable PDF text. OCR is unavailable.");
        var bookmarks = reader.ReadBookmarks(catalog);
        return new DoclingDocument(reader.blocks, reader.pages, reader.images, reader.metadata, bookmarks)
            { PdfUpdateCount = reader.updateCount, PdfFields = reader.editable.AsReadOnly(), FontAxes = reader.axes.Values.ToList().AsReadOnly(), Structure = reader.structure.AsReadOnly() };
    }

    private Dict Index(Func<Dict,Dict,IPdfDecryption>? unlock)
    {
        var input = new PdfSyntax(bytes) { Editing = editing, Tokens=displayTokens };
        var packed = new List<(int Id,int Offset,Dict Group)>();
        (int[] Offsets,int[] Slots)? baseIndex=null;
        List<(int Id,int Offset,int NextId,int NextOffset)>? embeddedIndexes=null;
        object? root = null;
        Dict? encrypted = null;
        Dictionary<int,int>? generations = null;
        int frontXref = -1, mainXref = -1;
        object? frontRoot = null;
        string token;
        while ((token = input.Next()) != "")
        {
            int xref = input.Position - token.Length;
            if (token == "xref")
            {
                while ((token = input.Next()) != "" && token != "trailer") { }
                if (token != "trailer") throw new InvalidDataException("Missing PDF trailer.");
                if (ReadIndexTrailer(Dictionary(input.Value(input.Next())), xref, objects.Count)) continue;
                break;
            }
            if (token == "trailer")
            {
                if (frontXref >= 0) throw new InvalidDataException("Missing main PDF index.");
                var trailer = Dictionary(input.Value(input.Next()));
                CheckTrailer(trailer);
                root = trailer.Get("/Root");
                break;
            }
            if (!int.TryParse(token, out int id) || !int.TryParse(input.Next(), out int generation) || input.Next() != "obj")
                throw new InvalidDataException("Expected a PDF object.");
            if (editing && (generation is < 0 or > 65534 || objects.ContainsKey(id)))
                throw new InvalidDataException("Invalid or duplicate PDF object.");
            if (generation != 0) (generations ??= [])[id] = generation;
            var value = input.Value(input.Next());
            objects[id] = value;
            string marker = input.Next();
            Dict? indexStream = null;
            if (value is Dict dict && marker == "stream")
            {
                input.SkipStream(dict);
                marker = input.Next();
                if (dict.Get("/Type") is "/ObjStm") packed.Add((id,xref,dict));
                if (dict.Get("/Type") is "/XRef") indexStream = dict;
            }
            if (indexStream!=null && frontXref<0 && generation==0 &&
                TryEmbeddedIndex(indexStream,marker,xref,out int nextId,out int offset))
            {
                (embeddedIndexes ??= []).Add((id,xref,nextId,offset));
                input.Position=offset;
                continue;
            }
            if (marker != "endobj") throw new InvalidDataException("Missing endobj.");
            if (indexStream != null &&
                !ReadIndexTrailer(indexStream, xref, objects.Count - 1))
            {
                if ((packed.Count!=0 || embeddedIndexes!=null) && frontXref<0 && encrypted==null && generations==null)
                {
                    int saved=input.Position;
                    if (input.Next()=="startxref" && input.NextInteger(out int pointer) && pointer==xref)
                    {
                        if (embeddedIndexes!=null)
                        {
                            int end=SkipWhitespace(input.Position);
                            if (bytes.Length-end<5 || !bytes.AsSpan(end,5).SequenceEqual("%%EOF"u8))
                                throw new InvalidDataException("Ambiguous PDF index pointer.");
                        }
                        baseIndex=CompleteStreamIndex(indexStream,id,xref);
                    }
                    input.Position=saved;
                }
                break;
            }
        }
        if (frontXref >= 0 && root == null) throw new InvalidDataException("Missing main PDF index.");
        if (embeddedIndexes!=null)
        {
            if (baseIndex is not { } current) throw new InvalidDataException("Missing complete PDF index.");
            foreach (var entry in embeddedIndexes)
                if (entry.Id<=0 || entry.Id==entry.NextId || entry.Id>=current.Offsets.Length || current.Offsets[entry.Id]!=entry.Offset ||
                    entry.NextId>=current.Offsets.Length || current.Offsets[entry.NextId]!=entry.NextOffset)
                    throw new InvalidDataException("Mismatched embedded PDF index boundary.");
        }
        // Never silently return the first (possibly redacted later) revision.
        int eof = bytes.Find("%%EOF"u8,input.Position);
        if (eof < 0) throw new InvalidDataException("Missing PDF end marker.");
        bool revisions = !bytes.WhiteSpace(eof+5);
        var security = encrypted == null ? null : Dictionary(encrypted.Get("/Encrypt"));
        if (security != null && unlock == null)
        {
            if (editing && security.Get("/Filter") is "/Adobe.PubSec" && security.Get("/SubFilter") is "/adbe.pkcs7.s5")
                throw new PdfRecipientRequiredException();
            if (security.Get("/Filter") is not "/Standard" || security.ContainsKey("/SubFilter") ||
                !int.TryParse(security.Get("/R") as string,out int revision) || revision is < 2 or > 6)
                throw new NotSupportedException("Unsupported PDF encryption.");
            throw new PdfPasswordRequiredException(revision);
        }
        using var handler = encrypted == null ? null : unlock!(security!,encrypted);
        if (handler != null)
        {
            foreach (int id in objects.Keys.ToArray())
                if (objects[id] != security)
                    objects[id] = handler.Decode(objects[id],id,generations?.GetValueOrDefault(id) ?? 0,bytes.Buffer!,Resolve);
        }
        // A full rewrite can leave older object streams in the file. The
        // index selects both the active container and the slot of each member.
        // Never let file order replace a selected value with a stale copy.
        int outstanding=0;
        var activeGroups=new HashSet<int>();
        if (baseIndex is { } map)
        {
            for (int id=1;id<map.Offsets.Length;id++)
            {
                if (map.Offsets[id]>=0) continue;
                activeGroups.Add(-map.Offsets[id]);
                outstanding++;
            }
        }
        foreach (var (groupId,location,group) in packed)
        {
            if (baseIndex is { } current)
            {
                if (!activeGroups.Contains(groupId)) continue;
                if (current.Offsets[groupId]!=location) throw new InvalidDataException("Invalid PDF object stream location.");
            }
            var stream = PdfInput.Packed(StreamData(group));
            var index = new PdfSyntax(stream);
            if (!int.TryParse(group.Get("/First") as string, out int first) || first < 0 || first > stream.Length ||
                !int.TryParse(group.Get("/N") as string, out int count) || count is < 0 or > 100_000)
                throw new InvalidDataException("Invalid object stream header.");
            var data = new PdfSyntax(stream) { Editing = editing, Tokens=displayTokens };
            for (int i = 0; i < count; i++)
            {
                if (!index.NextInteger(out int id) || !index.NextInteger(out int offset)
                    || offset < 0 || offset >= stream.Length - first || objects.Count >= 100_000)
                    throw new InvalidDataException("Invalid object stream offset.");
                if (baseIndex is { } entries)
                {
                    if (id<=0 || id>=entries.Offsets.Length || index.Position>first)
                        throw new InvalidDataException("Invalid packed PDF object.");
                    if (entries.Offsets[id]!=-groupId) continue;
                    if (entries.Slots[id]!=i || objects.ContainsKey(id))
                        throw new InvalidDataException("Invalid PDF object stream slot.");
                    outstanding--;
                }
                else if (editing && objects.ContainsKey(id)) throw new InvalidDataException("Duplicate packed PDF object.");
                // ApplyUpdates replaces or removes these slots before resolving
                // the catalog, including objects superseded by later revisions.
                if (displayOnly)
                    objects[id]=new PackedValue(data,first+offset);
                else
                {
                    data.Position = first + offset;
                    objects[id] = data.Value(data.Next());
                }
            }
        }
        if (outstanding!=0) throw new InvalidDataException("Missing packed PDF object.");
        hasGenerations = generations != null;
        editingGenerations = generations;
        if (revisions)
            root = ApplyUpdates(bytes,eof,root,encrypted,handler);
        if (editing && (root is not Reference r || (editingGenerations?.GetValueOrDefault(r.Id)??0)!=r.Generation))
            throw new InvalidDataException("Invalid catalog generation.");
        return Dictionary(root);

        // Some rewrites retain an obsolete trailer as an ordinary stream, even
        // joining endobj to the following ID. Only the complete base index can
        // authorize that split. Never scan across a comment or revision marker.
        bool TryEmbeddedIndex(Dict stream,string end,int start,out int nextId,out int offset)
        {
            nextId=offset=0;
            if (stream.Get("/Root") is not Reference || !int.TryParse(stream.Get("/Length") as string,out _) ||
                stream.ContainsKey("/Encrypt") || stream.ContainsKey("/XRefStm") ||
                !end.StartsWith("endobj",StringComparison.Ordinal)) return false;
            // A rewrite may retain an old incremental index too. Never follow
            // its stale /Prev or combine it with a missing token separator.
            if (stream.ContainsKey("/Prev") && (end!="endobj" ||
                !int.TryParse(stream.Get("/Prev") as string,out int previous) || previous<5 || previous>=start))
                return false;
            offset=SkipWhitespace(input.Position-end.Length+6);
            if (offset>=bytes.Length || bytes[offset] is < (byte)'0' or > (byte)'9') return false;
            var header=new PdfSyntax(bytes) { Position=offset };
            return header.NextInteger(out nextId) && nextId>0 && header.Next()=="0" && header.Next()=="obj";
        }

        int SkipWhitespace(int at)
        {
            while (at<bytes.Length && bytes[at] is 0 or 9 or 10 or 12 or 13 or 32) at++;
            return at;
        }

        // A linearized base can use tables or streams. Only the first index may point
        // forward. Consume its placeholder before looking for the real end of this revision.
        bool ReadIndexTrailer(Dict trailer, int offset, int precedingObjects)
        {
            if (frontXref == -1 && precedingObjects == 1 &&
                objects.Values.First() is Dict header && header.ContainsKey("/Linearized"))
            {
                CheckTrailer(trailer, firstPage: true);
                if (!int.TryParse(trailer.Get("/Prev") as string, out mainXref) ||
                    mainXref <= input.Position || mainXref >= bytes.Length)
                    throw new InvalidDataException("Invalid first-page PDF index.");
                int afterIndex = input.Position;
                string next = input.Next();
                if (next == "startxref")
                {
                    if (input.Next() != "0") throw new InvalidDataException("Invalid first-page placeholder.");
                }
                else if (trailer.Offset > 0 && int.TryParse(next, out _))
                    input.Position = afterIndex; // qpdf omits the placeholder after an xref stream.
                else throw new InvalidDataException("Missing first-page placeholder.");
                frontXref = offset;
                frontRoot = trailer.Get("/Root");
                return true;
            }
            CheckTrailer(trailer);
            if (frontXref >= 0 && (offset != mainXref || input.Next() != "startxref" ||
                !int.TryParse(input.Next(), out int start) || start != frontXref ||
                frontRoot != null && trailer.Get("/Root") is { } other && !Equals(frontRoot, other)))
                throw new InvalidDataException("Mismatched linearized PDF indexes.");
            root = frontRoot ?? trailer.Get("/Root");
            // A supplemental stream in a hybrid base can leave /Root to the following table.
            return frontXref < 0 && trailer.Offset > 0 && root == null;
        }

        void CheckTrailer(Dict trailer,bool firstPage = false)
        {
            RememberTrailer(trailer);
            if (trailer.ContainsKey("/Encrypt"))
            {
                if (encrypted != null && !Equals(encrypted.Get("/Encrypt"),trailer.Get("/Encrypt")))
                    throw new NotSupportedException("Conflicting PDF encryption dictionaries.");
                encrypted = trailer;
            }
            if (!firstPage && trailer.ContainsKey("/Prev")) throw new NotSupportedException("Incremental PDF revisions.");
        }
    }

    private object? ApplyUpdates(PdfInput source,int baseEnd,object? root,Dict? encrypted,IPdfDecryption? handler)
    {
        var security = encrypted == null ? null : Dictionary(encrypted.Get("/Encrypt"));
        int marker = source.PreviousIndex(baseEnd);
        if (marker < 0 || !int.TryParse(source.Text(marker + 9, baseEnd - marker - 9), out int previous) ||
            previous < 0 || previous >= baseEnd) throw Unsupported();
        int end = baseEnd;
        var input = new PdfSyntax(source) { Editing = editing, Tokens=displayTokens };
        for (int revision = 0; revision < 64; revision++)
        {
            int eof = source.Find("%%EOF"u8,end+5);
            if (eof < 0) throw Unsupported();
            marker = source.PreviousIndex(eof);
            if (marker < end + 5 || !int.TryParse(source.Text(marker + 9, eof - marker - 9), out int xref) ||
                xref <= end || xref >= marker) throw Unsupported();
            input.Position = xref;
            string kind = input.Next();
            var offsets = new Dictionary<int, int>();
            var packed = new Dictionary<int,(int Stream,int Slot)>();
            Dict trailer;
            if (kind == "xref")
            {
                string token;
                while ((token = input.Next()) != "trailer")
                {
                    if (!int.TryParse(token, out int first) || first < 0 || !int.TryParse(input.Next(), out int count) ||
                        count < 0 || (long)first + count > 100_000) throw Unsupported();
                    for (int j = 0; j < count; j++)
                    {
                        if (!int.TryParse(input.Next(), out int offset) || !int.TryParse(input.Next(), out int generation)) throw Unsupported();
                        string state = input.Next();
                        if (state == "f")
                        {
                            objects.Remove(first+j);
                            editingGenerations?.Remove(first+j);
                        }
                        else
                        {
                            if (state != "n" || offset <= end || offset >= xref || !offsets.TryAdd(first+j,offset))
                                throw Unsupported();
                            RevisionGeneration(first+j,generation);
                        }
                    }
                }
                trailer = input.Value(input.Next()) as Dict ?? throw Unsupported();
            }
            else
            {
                if (!int.TryParse(kind, out int id) || id < 1 || input.Next() != "0" || input.Next() != "obj" ||
                    input.Value(input.Next()) is not Dict stream || stream.Get("/Type") is not "/XRef" ||
                    input.Next() != "stream") throw Unsupported();
                input.SkipStream(stream);
                if (input.Next() != "endobj" || input.Position > marker) throw Unsupported();
                ReadRevisionIndex(stream, id, end, xref, offsets, packed);
                trailer = stream;
            }
            if (trailer.ContainsKey("/XRefStm"))
            {
                if (kind != "xref" || !int.TryParse(trailer.Get("/XRefStm") as string,out int pointer) ||
                    pointer <= end || pointer >= xref) throw Unsupported();
                var supplement = new PdfSyntax(source) { Position = pointer, Editing = editing };
                if (!int.TryParse(supplement.Next(),out int self) || self <= 0 ||
                    supplement.Next() != "0" || supplement.Next() != "obj" ||
                    supplement.Value(supplement.Next()) is not Dict index || index.Get("/Type") is not "/XRef" ||
                    index.ContainsKey("/XRefStm") || index.ContainsKey("/Prev") && !Equals(index.Get("/Prev"),trailer.Get("/Prev")) ||
                    index.ContainsKey("/Encrypt") && !Equals(index.Get("/Encrypt"),trailer.Get("/Encrypt")) ||
                    index.ContainsKey("/Root") && !Equals(index.Get("/Root"),trailer.Get("/Root")) ||
                    supplement.Next() != "stream") throw Unsupported();
                supplement.SkipStream(index);
                if (supplement.Next() != "endobj" || supplement.Position > xref ||
                    !offsets.Remove(self,out int location) || location != pointer) throw Unsupported();
                ReadRevisionIndex(index,self,end,pointer,offsets,packed,true);
            }
            if (!Equals(trailer.Get("/Encrypt"),encrypted?.Get("/Encrypt")) ||
                !int.TryParse(trailer.Get("/Prev") as string, out int prev) || prev != previous || input.Next() != "startxref")
                throw Unsupported();
            if (encrypted != null && (encrypted.Get("/Encrypt") is not Reference reference ||
                objects.GetValueOrDefault(reference.Id) != security || offsets.ContainsKey(reference.Id) || packed.ContainsKey(reference.Id) ||
                encrypted.Get("/ID") is not List<object> { Count: > 0 } ids || trailer.Get("/ID") is not List<object> { Count: > 0 } updatedIds ||
                ids[0] is not string original || updatedIds[0] is not string updatedId || original != updatedId)) throw Unsupported();
            RememberTrailer(trailer);
            root = trailer.Get("/Root") ?? root;
            foreach (var (id, offset) in offsets)
            {
                input.Position = offset;
                int generation = editingGenerations?.GetValueOrDefault(id) ?? 0;
                if (handler!=null && generation!=0 || !int.TryParse(input.Next(), out int number) || number != id ||
                    !int.TryParse(input.Next(),out int actual) || actual!=generation || input.Next() != "obj")
                    throw Unsupported();
                var updated = input.Value(input.Next());
                string next = input.Next();
                if (updated is Dict stream && next == "stream")
                {
                    if (stream.Get("/Type") is "/XRef") throw Unsupported();
                    input.SkipStream(stream);
                    next = input.Next();
                }
                if (next != "endobj" || input.Position > xref) throw Unsupported();
                objects[id] = updated;
            }
            // Cross-reference streams are cleartext. Decrypt each new direct
            // object before reading the members inside any object stream.
            if (handler != null)
                foreach (int id in offsets.Keys) objects[id] = handler.Decode(objects[id],id,0,bytes.Buffer!,Resolve);
            ReadPackedUpdates(packed,offsets);
            updateCount = revision+1;
            previous = xref;
            end = eof;
            if (source.WhiteSpace(eof+5)) return root;
        }
        throw Unsupported();
        static NotSupportedException Unsupported() => new("Unsupported incremental PDF revision.");
    }

    private void RevisionGeneration(int id,int generation)
    {
        if (generation is <0 or >65534 || objects.ContainsKey(id) && (editingGenerations?.GetValueOrDefault(id)??0)!=generation)
            throw new InvalidDataException("Mismatched PDF revision generation.");
        if (generation==0) return;
        hasGenerations=true;
        (editingGenerations ??= [])[id]=generation;
    }

    private void ReadRevisionIndex(Dict stream, int self, int previousEnd, int xref, Dictionary<int, int> offsets,
        Dictionary<int,(int Stream,int Slot)> packed,bool hybrid = false)
    {
        static NotSupportedException Unsupported() => new("Unsupported PDF cross-reference stream.");
        static int Number(object? value) => int.TryParse(value as string, out int n) && n >= 0 ? n : throw Unsupported();
        int size = Number(stream.Get("/Size"));
        if (size > 100000 || self >= size || stream.Get("/W") is not List<object> { Count: 3 } widths) throw Unsupported();
        int t = Number(widths[0]), p = Number(widths[1]), g = Number(widths[2]);
        if (t > 4 || p is 0 or > 8 || g > 4) throw Unsupported();
        var index = stream.Get("/Index") switch
        {
            null => new List<object> { "0", stream.Get("/Size")! },
            List<object> entries when entries.Count % 2 == 0 => entries,
            _ => throw Unsupported()
        };
        var data = StreamData(stream);
        int cursor = 0, last = 0;
        int Field(int width)
        {
            if (width > data.Length - cursor) throw Unsupported();
            ulong n = 0;
            while (width-- > 0) n = n * 256 + data.Span[cursor++];
            return n <= int.MaxValue ? (int)n : throw Unsupported();
        }
        bool indexed = false;
        for (int i = 0; i < index.Count; i += 2)
        {
            int first = Number(index[i]), count = Number(index[i + 1]);
            if (first < last || count > size - first) throw Unsupported();
            last = first + count;
            for (int id = first; id < last; id++)
            {
                int type = t == 0 ? 1 : Field(t), offset = Field(p), generation = Field(g);
                if (hybrid) offsets.Remove(id);
                if (type == 0) { objects.Remove(id); editingGenerations?.Remove(id); continue; }
                if (type == 2 && offset > 0 && offset < size && id != self && id != offset)
                {
                    RevisionGeneration(id,0);
                    packed.Add(id,(offset,generation));
                    continue;
                }
                if (type != 1 || id==self && generation!=0) throw Unsupported();
                RevisionGeneration(id,generation);
                if (id == self && offset == xref) { indexed = true; continue; }
                if (offset <= previousEnd || offset >= xref) throw Unsupported();
                offsets.Add(id, offset);
            }
        }
        if (!indexed && !hybrid || cursor != data.Length) throw Unsupported();
        objects[self] = stream;
    }

    private object? GetObject(int id)
    {
        if (!objects.TryGetValue(id,out var item)) return displayOffsets==null ? null : ReadDisplayObject(id);
        if (item is not PackedValue packed) return item;
        var stream=packed.Stream;
        stream.Position=packed.Position;
        return objects[id]=stream.Value(stream.Next());
    }

    private object? Resolve(object? value)
    {
        if (value is not Reference reference) return value;
        if (GetObject(reference.Id) is { } item) return item;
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

    // A one-shot raster needs the latest revision and inherited page resources, but
    // no search index, tagged reading order, bookmarks or other pages' display lists.
    private int skipPages;
    private bool displayOnly;
    private string?[]? displayTokens;

    // Only the isolated display path supplies a callback. Never retry a failed
    // resource indefinitely or refill any of the stream, image or path budgets.
    private Action<string,int>? report;
    private int failures;
    private bool CanIsolate(Exception error) => report!=null && failures<64 && remaining>=0 &&
        imageBudget>=0 && error is InvalidDataException or NotSupportedException;

    private void Omit(string code,object? token)
    {
        failures++;
        report!(code,token is Reference r ? r.Id : 0);
    }

    private object? PreviewResource(object? token,string code)
    {
        try { return Resolve(token); }
        catch (Exception e) when (CanIsolate(e)) { Omit(code,token); return null; }
    }

    private static PdfReader DisplayReader(PdfInput data,out Dict root,Action<string,int>? report=null)
    {
        if (data.Length<5 || !data.AsSpan(0,5).SequenceEqual("%PDF-"u8))
            throw new InvalidDataException("Missing PDF header.");
        var reader=new PdfReader(data) { displayOnly=true, displayTokens=new string?[1024],report=report };
        var catalog=reader.TryDisplayCatalog() ?? reader.Index(null);
        reader.FindOutputProfile(catalog);
        reader.acroForm=reader.Optional(catalog.Get("/AcroForm")) as Dict;
        // Ordinary widgets use /AP or inherited values directly. XFA can supply
        // missing values and synthesize the page tree before traversal.
        if (reader.acroForm?.ContainsKey("/XFA")==true) reader.ReadFields(catalog,null);
        root=reader.Dictionary(catalog.Get("/Pages"));
        return reader;
    }

    // Visit actual leaves instead of trusting a declared /Count. This never
    // opens unselected resources or constructs an editable document.
    internal static int CountDisplayPages(byte[] pdf)
    {
        var reader=DisplayReader(new PdfInput(pdf),out var root);
        int count=0;
        VisitNode(root,0);
        return count>0 ? count : throw new InvalidDataException("Empty PDF.");

        void VisitNode(Dict node,int depth)
        {
            if (depth>48 || !reader.visited.Add(node)) throw new InvalidDataException("Invalid PDF page tree.");
            if (node.Get("/Type") is "/Page")
            {
                if (++count>10000) throw new InvalidDataException("Too many PDF pages.");
                return;
            }
            if (node.Get("/Type") is not "/Pages" || reader.Resolve(node.Get("/Kids")) is not List<object> kids)
                throw new InvalidDataException("Invalid PDF page tree.");
            foreach (var child in kids) VisitNode(reader.Dictionary(child),depth+1);
        }
    }

    internal static DoclingDocument ReadDisplay(PdfInput data,int index,CancellationToken cancellation,Action<string,int>? report=null)
    {
        if (index<0) throw new ArgumentOutOfRangeException(nameof(index));
        var reader=DisplayReader(data,out var root,report);
        reader.skipPages=index;
        foreach (var _ in reader.Visit(root,null,null,null,0,0,cancellation))
            return new(reader.blocks,reader.pages,reader.images);
        throw new ArgumentOutOfRangeException(nameof(index));
    }

    internal static IEnumerable<(DocumentPage Page,IReadOnlyList<DocumentBlock> Blocks,IReadOnlyList<DocumentImage> Images)>
        ReadPages(PdfInput data,CancellationToken cancellationToken,int firstPage=0)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (data.Length < 5 || !data.AsSpan(0,5).SequenceEqual("%PDF-"u8)) throw new InvalidDataException("Missing PDF header.");
        var reader = new PdfReader(data){skipPages=firstPage,page=firstPage};
        var catalog = reader.Index(null);
        reader.acroForm = reader.Optional(catalog.Get("/AcroForm")) as Dict;
        reader.ReadFields(catalog,null);
        reader.FindOutputProfile(catalog);
        reader.ReadStructure(catalog);
        foreach (var page in reader.Visit(reader.Dictionary(catalog.Get("/Pages")),null,null,null,0,0,cancellationToken))
        {
            yield return (page,reader.blocks.ToArray(),reader.images.ToArray());
            cancellationToken.ThrowIfCancellationRequested();
            reader.pages.Clear();
            reader.blocks.Clear();
            reader.images.Clear();
            reader.resourcesByImage.Clear();
            reader.pageTargets.Clear();
            reader.metadata.Clear();
        }
    }

    private IEnumerable<DocumentPage> Visit(Dict node, Dict? resources, PageBounds? media, PageBounds? crop, int rotation, int depth,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (depth > 48 || !visited.Add(node)) throw new InvalidDataException("Invalid PDF page tree.");
        // Do not dereference a damaged sibling's boxes, rotation or resources.
        if (report!=null && skipPages>0 && node.Get("/Type") is "/Page") { skipPages--; yield break; }
        if (node.Get("/Resources") is { } own)
        {
            try { resources = Dictionary(own); }
            catch (Exception e) when (CanIsolate(e)) { Omit("resources.omitted",own); resources=null; }
        }
        media = Bounds(node.Get("/MediaBox")) ?? media;
        crop = Bounds(node.Get("/CropBox")) ?? crop;
        if (int.TryParse(Resolve(node.Get("/Rotate")) as string, out int degrees) && degrees % 90 == 0)
            rotation = (degrees % 360 + 360) % 360;
        if (node.Get("/Type") is "/Pages" && Resolve(node.Get("/Kids")) is List<object> kids)
        {
            foreach (var child in kids)
                foreach (var result in Visit(Dictionary(child),resources,media,crop,rotation,depth+1,cancellationToken))
                    yield return result;
            yield break;
        }
        if (node.Get("/Type") is not "/Page") throw new InvalidDataException("Expected a PDF page.");
        if (skipPages>0) { skipPages--; yield break; }
        page++;
        fontBudget.BeginPage();
        // All page-relative coordinates use the unrotated visible page. The viewer
        // applies display rotation when mapping them to its viewport.
        var visible = media != null && crop != null ? media.Value.Intersect(crop.Value) : media ?? crop ?? default;
        double unit = PdfText.Number(Resolve(node.Get("/UserUnit")) as string);
        if (!(unit > 0 && unit <= 75000)) unit = 1;
        double width = (visible.Right-visible.Left)*unit, height = (visible.Top-visible.Bottom)*unit;
        pages.Add(new(page, width, height) { Rotation = rotation });
        pageTargets.Add(node, (page, visible, unit));
        if (!displayOnly && Resolve(node.Get("/Annots")) is List<object> annotations)
        {
            foreach (var annot in annotations)
            {
                if (Resolve(annot) is not Dict a) continue;
                string key = "page." + page + ".annotation." + metadata.Count;
                if (Resolve(a.Get("/A")) is Dict action && action.Get("/URI") is string uri) metadata[key] = uri.TrimStart('(');
                else if (a.Get("/Contents") is string note) metadata[key] = note.TrimStart('(');
                else if (a.Get("/T") is string title && !PasswordField(a)) metadata[key] = title.TrimStart('(') + "=" + FieldText(Optional(a.Get("/V")));
            }
        }
        var contents = PreviewResource(node.Get("/Contents"),"content.omitted");
        if (contents != null || node.Get("/Annots") != null)
            Contents(node,resources,visible,width,height,unit,contents ?? new List<object>());
        yield return pages[^1];
    }

    private string? BlendMode(object? token)
    {
        if (Resolve(token) is not { } entry) return null;
        if (entry is List<object> modes)
        {
            foreach (var item in modes)
                if (Resolve(item) is string name)
                {
                    if (name=="/Compatible") return "Normal";
                    if (SupportedMode(name)) return name[1..];
                }
            return "Normal";
        }
        return entry is string value && SupportedMode(value) ? value[1..] : "Normal";
    }

    private static bool SupportedMode(string name) => name is "/Normal" or "/Multiply" or "/Screen" or "/Overlay"
        or "/Darken" or "/Lighten" or "/ColorDodge" or "/ColorBurn" or "/HardLight" or "/SoftLight"
        or "/Difference" or "/Exclusion" or "/Hue" or "/Saturation" or "/Color" or "/Luminosity";

    private void Contents(Dict node,Dict? resources,PageBounds visible,double width,double height,double unit,object contents)
    {
        int first = blocks.Count;
        var pictures = new List<(PdfTag Tag,DocumentBlock Block)>();
        var runs = new List<PdfRun>();
        var shapes = new List<DocumentShape>();
        var painting = new PagePaint { DisplayWords=displayOnly ? [] : null };
        var maskRuns = new List<PdfRun>();
        var maskPictures = new List<DocumentBlock>();
        var artifacts = new List<DocumentBlock>();
        var maskShapes = new List<DocumentShape>();
        var initial = new PdfMatrix(unit,0,0,unit,0,0).Shift(-visible.Left, -visible.Bottom);
        var text = Interpreter(resources,initial,0,new());
        if (contents is List<object> streams)
        {
            // A marked-content dictionary or string may span adjacent /Contents streams.
            // Decode each part under the existing document budget and tokenize the page once.
            var parts = new ReadOnlyMemory<byte>[streams.Count];
            var ends = new int[streams.Count];
            int length = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                try { parts[i] = StreamData(Dictionary(streams[i])); }
                catch (Exception e) when (CanIsolate(e))
                {
                    Omit("content.omitted",streams[i]);
                    parts[i]="\n"u8.ToArray();
                }
                ends[i] = length = checked(length + parts[i].Length);
            }
            text.Append(string.Create(length, parts, static (target, segments) =>
            {
                foreach (var segment in segments)
                    target = target[Encoding.Latin1.GetChars(segment.Span, target)..];
            }), ends);
        }
        else
        {
            string body;
            try { body=StreamText(Dictionary(contents)); }
            catch (Exception e) when (CanIsolate(e)) { Omit("content.omitted",node.Get("/Contents")); body=""; }
            text.Append(body);
        }
        text.Finish();
        int contentShapes = shapes.Count;
        if (PreviewResource(node.Get("/Annots"),"annotations.omitted") is List<object> annotations)
            PaintAnnotations(annotations,initial,height,painting,shapes,
                (obj,matrix,state) => DrawForm(resources,0,false,obj,matrix,state),
                state => Interpreter(resources,PdfMatrix.Identity,0,state));
        if (shapes.Count > 0) pages[^1] = pages[^1] with { Shapes = shapes.AsReadOnly() };
        if (painting.Clips.Count > 0) pages[^1] = pages[^1] with { Clips = painting.Clips.AsReadOnly() };
        if (painting.Groups.Count > 0) pages[^1] = pages[^1] with { Groups = painting.Groups.AsReadOnly() };
        if (displayOnly)
        {
            // Paint order is carried by each mark, independently of text grouping.
            pages[^1]=pages[^1] with { ArtifactWords=painting.DisplayWords!, ArtifactPictures=artifacts };
        }
        else if (artifacts.Count != 0 || runs.Any(r => r.Artifact))
        {
            pages[^1] = pages[^1] with { ArtifactPictures = artifacts.AsReadOnly(),
                ArtifactWords = runs.Where(r => r.Artifact).SelectMany(r => r.Words).ToList().AsReadOnly() };
            runs.RemoveAll(r => r.Artifact);
        }
        if (!displayOnly)
        {
            var layout = pages[^1];
            if (contentShapes != shapes.Count) layout = layout with { Shapes = shapes.GetRange(0,contentShapes).AsReadOnly() };
            PdfLayout.Emit(runs, layout, blocks, first, pictures);
        }
        // Only visible paths participate in table detection.
        if (maskShapes.Count != 0)
        {
            shapes.AddRange(maskShapes);
            shapes.Sort(static (a,b) => Nullable.Compare(a.Paint?.Order, b.Paint?.Order));
            pages[^1] = pages[^1] with { Shapes = shapes.AsReadOnly() };
        }
        if (maskRuns.Count != 0 || maskPictures.Count != 0)
            pages[^1] = pages[^1] with { MaskWords = maskRuns.SelectMany(r => r.Words).ToList().AsReadOnly(),
                MaskPictures = maskPictures.AsReadOnly() };

        static double N(object token) => PdfText.Number(token as string);
        int DrawForm(Dict? scope,int nesting,bool masking,Dict obj, PdfMatrix matrix, PdfText.TextState state, string? maskMode = null, int backdrop = 0,
            ReadOnlyMemory<byte> transfer = default)
        {
            if (report==null) return PaintForm(scope,nesting,masking,obj,matrix,state,maskMode,backdrop,transfer);
            // A failed form may have emitted marks, opened a group or set a
            // clip before failing. Roll back its display list, never the budgets.
            int words=painting.DisplayWords!.Count, paths=shapes.Count, photos=artifacts.Count;
            int clips=painting.Clips.Count, groups=painting.Groups.Count;
            int masks=maskShapes.Count, labels=maskRuns.Count, textures=maskPictures.Count;
            try { return PaintForm(scope,nesting,masking,obj,matrix,state,maskMode,backdrop,transfer); }
            catch
            {
                static void Trim<T>(List<T> list,int n) => list.RemoveRange(n,list.Count-n);
                Trim(painting.DisplayWords,words);
                Trim(shapes,paths);
                Trim(artifacts,photos);
                Trim(painting.Clips,clips);
                Trim(painting.Groups,groups);
                Trim(maskShapes,masks);
                Trim(maskRuns,labels);
                Trim(maskPictures,textures);
                throw;
            }

        }

        int PaintForm(Dict? scope,int nesting,bool masking,Dict obj,PdfMatrix matrix,PdfText.TextState state,
            string? maskMode,int backdrop,ReadOnlyMemory<byte> transfer)
        {
            if (Resolve(obj.Get("/Matrix")) is List<object> m && m.Count == 6)
                matrix = matrix.Apply(new(N(m[0]), N(m[1]), N(m[2]), N(m[3]), N(m[4]), N(m[5])));
            int groupIndex = -1;
            if (Resolve(obj.Get("/Group")) is Dict group && group.Get("/S") is "/Transparency")
            {
                if (painting.Groups.Count >= 10000) throw new InvalidDataException("Too many PDF groups.");
                groupIndex = painting.Groups.Count;
                painting.Groups.Add(new(painting.Next(state), 0, maskMode != null || Resolve(group.Get("/I")) is "true")
                { Knockout = Resolve(group.Get("/K")) is "true", MaskMode = maskMode, BackdropRgb = backdrop, MaskTransfer = transfer });
                state.SoftMask = 0;
                state.FillAlpha = state.StrokeAlpha = 1;
                state.Mode = "Normal";
                state.Clip = 0;
                state.Clips = [];
            }
            if (Bounds(obj.Get("/BBox")) is { } bounds)
            {
                var a = matrix.Shift(bounds.Left, bounds.Bottom);
                var b = matrix.Shift(bounds.Right, bounds.Bottom);
                var c = matrix.Shift(bounds.Right, bounds.Top);
                var d = matrix.Shift(bounds.Left, bounds.Top);
                painting.Intersect(ref state, new DocumentPath([
                    (a.E,height-a.F,b.E,height-b.F), (b.E,height-b.F,c.E,height-c.F),
                    (c.E,height-c.F,d.E,height-d.F), (d.E,height-d.F,a.E,height-a.F)], false));
            }
            var nested = Interpreter(Resolve(obj.Get("/Resources")) as Dict ?? scope, matrix, nesting + 1, state, masking || maskMode != null, obj);
            nested.Append(StreamText(obj));
            nested.Finish();
            if (groupIndex >= 0)
                painting.Groups[groupIndex] = painting.Groups[groupIndex] with { EndOrder = painting.Next(state).Order };
            return groupIndex < 0 ? 0 : painting.Groups[groupIndex].Paint.Order;
        }

        PdfText Interpreter(Dict? scope, PdfMatrix transform, int nesting, PdfText.TextState inherited, bool masking = false, Dict? stream = null)
        {
            if (nesting > 16) throw new InvalidDataException("PDF form recursion limit.");
            var fonts = PreviewResource(scope?.Get("/Font"),"fonts.omitted") as Dict;
            var objects = PreviewResource(scope?.Get("/XObject"),"objects.omitted") as Dict;
            var colorSpaces = PreviewResource(scope?.Get("/ColorSpace"),"colors.omitted") as Dict;
            PdfColorSpace? Color(object? value) => ColorSpace(value, colorSpaces);
            PdfText.TextState Graphics(string key, PdfMatrix matrix, PdfText.TextState state)
            {
                if (Resolve(scope?.Get("/ExtGState")) is not Dict settings || Resolve(settings.Get(key)) is not Dict gs) return state;
                if (Resolve(gs.Get("/ca")) is string fill) state.FillAlpha = Math.Clamp(N(fill), 0, 1);
                if (Resolve(gs.Get("/CA")) is string stroke) state.StrokeAlpha = Math.Clamp(N(stroke), 0, 1);
                if (Resolve(gs.Get("/LW")) is string pen) state.Pen = Math.Abs(N(pen));
                if (Resolve(gs.Get("/LC")) is string cap && N(cap) is 0 or 1 or 2) state.Cap = (int)N(cap);
                if (Resolve(gs.Get("/LJ")) is string join && N(join) is 0 or 1 or 2) state.Join = (int)N(join);
                if (Resolve(gs.Get("/ML")) is string limit && N(limit) >= 1) state.MiterLimit = N(limit);
                if (Resolve(gs.Get("/D")) is List<object> dash && dash is [List<object> { Count: <= 64 } pattern,string phase])
                {
                    state.Dashes = pattern.Select(N).ToArray();
                    state.Phase = N(phase);
                }
                state.SetIntent(Resolve(gs.Get("/RI")));
                if (Resolve(gs.Get("/AIS")) is string ais) state.AlphaIsShape = ais=="true";
                state.Mode=BlendMode(gs.Get("/BM")) ?? state.Mode;
                if (Resolve(gs.Get("/SMask")) is { } definition)
                {
                    state.SoftMask = 0;
                    if (definition is Dict mask && Resolve(mask.Get("/S")) is string type && type is "/Alpha" or "/Luminosity" &&
                        Resolve(mask.Get("/G")) is Dict form &&
                        Resolve(form.Get("/Group")) is Dict group && group.Get("/S") is "/Transparency")
                    {
                        int backdrop = 0;
                        if (Resolve(mask.Get("/BC")) is List<object> colors)
                        {
                            int Byte(int i) => (int)Math.Round(255 * Math.Clamp(N(colors[i]), 0, 1));
                            var space = Color(group.Get("/CS"));
                            if (space?.Components != colors.Count) space = null;
                            backdrop = colors.Count switch
                            {
                                1 => (space ?? PdfColorSpace.Gray).Pack(Byte(0)),
                                3 => (space ?? PdfColorSpace.Rgb).Pack(Byte(0),Byte(1),Byte(2)),
                                4 => (space ?? PdfColorSpace.Cmyk).Pack(Byte(0),Byte(1),Byte(2),Byte(3),state.Intent),
                                _ => 0
                            };
                        }
                        state.SoftMask = DrawForm(scope,nesting,masking,form, matrix, new() { Intent = state.Intent }, type[1..], backdrop, MaskTransfer(mask.Get("/TR")));
                    }
                }
                return state;

            }
            PdfFont Font(string name)
            {
                if (report==null) return GetFont(fonts,name);
                object? token=fonts?.Get(name);
                if (token==null) { report("font.substituted",0); return PdfFont.Default; }
                try { return GetFont(fonts,name); }
                catch (Exception e) when (CanIsolate(e))
                {
                    Omit("font.omitted",token);
                    if (token is Reference key && this.objects.GetValueOrDefault(key.Id) is Dict bad)
                        this.fonts[bad]=PdfFont.Unavailable;
                    return PdfFont.Unavailable;
                }
            }

            void Draw(string name,PdfMatrix matrix,PdfText.TextState state)
            {
                object? token=objects?.Get(name);
                if (PreviewResource(token,"object.omitted") is not Dict obj)
                {
                    if (token==null) report?.Invoke("object.omitted",0);
                    return;
                }
                try { Paint(obj,matrix,state,token); }
                catch (Exception e) when (CanIsolate(e))
                {
                    Omit(obj.Get("/Subtype") is "/Image" ? "image.omitted" : "form.omitted",token);
                }
            }

            void Paint(Dict obj,PdfMatrix matrix,PdfText.TextState state,object? token)
            {
                void MissingImage() => report?.Invoke("image.omitted",token is Reference r ? r.Id : 0);
                if (obj.Get("/Subtype") is "/Image")
                {
                    // A shared XObject may be drawn under different device defaults
                    // or rendering intents. JPEG data passes through unchanged.
                    var terminal = LastFilter(obj);
                    var space = terminal is "/DCTDecode" or "/DCT" ? null : PdfImage.Space(Resolve(obj.Get("/ColorSpace")),Color);
                    var intent = space is { Components: 4, Profiled: true }
                        ? PdfColorSpace.Intent(Resolve(obj.Get("/Intent")),state.Intent) : PdfIntent.Relative;
                    int ink = obj.Get("/ImageMask") is "true" ? state.Fill : 0;
                    var key = (obj,space,intent,ink);
                    if (!resourcesByImage.TryGetValue(key, out int index))
                    {
                        if (obj.Length <= 0) { MissingImage(); return; }
                        ReserveImage(obj);
                        DocumentImage? image;
                        if (terminal is "/DCTDecode" or "/DCT" or "/JPXDecode")
                        {
                            var encoded = ReadStream(obj,ref remaining,skipLast:true);
                            if (encoded.IsEmpty) { MissingImage(); return; }
                            string suffix = terminal is "/DCTDecode" or "/DCT" ? ".jpg" : encoded.Span[0] == 255 ? ".j2c" : ".jp2";
                            // Stream-backed input already returns an owned compressed range.
                            var payload=bytes.Buffer==null && System.Runtime.InteropServices.MemoryMarshal.TryGetArray(encoded,out var segment)
                                && segment.Array!.Length==encoded.Length ? segment.Array : encoded.ToArray();
                            image = Media.Create("image-" + images.Count + suffix,payload);
                            if (terminal == "/JPXDecode" && image != null)
                                image.JpxAlpha = Resolve(obj.Get("/SMaskInData")) switch { "1" => 1,"2" => 2,_ => 0 };
                            if (suffix == ".jpg" ? image?.MediaType != "image/jpeg" : image?.MediaType != "image/"+suffix[1..]) { MissingImage(); return; }
                        }
                        else if (PixelFilter(terminal))
                            image = PdfImage.Decode(obj, images.Count, item => ReadStream(item,ref remaining,image:item == obj), Resolve, space, intent, ink);
                        else if (terminal is "/CCITTFaxDecode" or "/CCF" or "/JBIG2Decode")
                            image = ReadFax(obj,space,ink);
                        else { MissingImage(); return; }
                        if (image == null) { MissingImage(); return; }
                        image.Interpolate = Resolve(obj.Get("/Interpolate")) is "true";
                        ReadImageMask(obj,image,space);
                        resourcesByImage[key] = index = images.Count;
                        images.Add(image);
                    }
                    Place(index, matrix, state, masking);
                }
                else if (obj.Get("/Subtype") is "/Form") DrawForm(scope,nesting,masking,obj, matrix, state);
            }
            return new PdfText(transform, height, Font, Draw, (input, matrix, state) =>
            {
                // A failed inline boundary is a page error. Only isolate decoding
                // after the tokenizer has located the next operator.
                var (dict, data) = input.InlineImage(remaining, Color);
                try
                {
                    ReserveImage(dict);
                    bool jpeg = LastFilter(dict) is "/DCTDecode" or "/DCT";
                    var pixels = ReadStream(dict,ref remaining,skipLast:jpeg,inline:data,image:true);
                    int index = images.Count;
                    var image = jpeg
                        ? Media.Create("image-" + index + ".jpg",pixels.ToArray())
                        : PdfImage.Decode(dict, index, item => item == dict ? pixels : StreamData(item), Resolve,
                            PdfImage.Space(Resolve(dict.Get("/ColorSpace")),Color),PdfColorSpace.Intent(dict.Get("/Intent"),state.Intent),state.Fill);
                    if (image == null) { report?.Invoke("image.inline",0); return; }
                    image.Interpolate = dict.Get("/Interpolate") is "true";
                    images.Add(image);
                    Place(index, matrix, state, masking);
                }
                catch (Exception e) when (CanIsolate(e)) { Omit("image.inline",null); }
            }, masking ? maskRuns : runs, masking ? maskShapes : shapes, inherited, pathBudget, painting, Graphics, Color,
                width, (name,pattern,ctm,intent,ink) => Gradient(scope,name,pattern,pattern ? transform : ctm,height,intent,ink),
                (property,attrs) => Mark(stream ?? node,scope,property,attrs),
                key => Resolve(colorSpaces?.Get(key)) is List<object> array && array is ["/Pattern",var basis]
                    ? Color(basis) : null) { DisplayOnly=displayOnly && !masking, Tokens=displayTokens };
        }

        void ReadImageMask(Dict obj,DocumentImage image,PdfColorSpace? space)
        {
            // A soft mask takes precedence over both forms of /Mask. An
            // explicit one-bit stencil paints zero by default, the opposite
            // convention to a grayscale opacity map.
            var soft = Resolve(obj.Get("/SMask")) as Dict;
            var mask = soft ?? Resolve(obj.Get("/Mask")) as Dict;
            if (mask == null || mask == obj) return;
            bool stencil = soft == null;
            if (stencil ? Resolve(mask.Get("/ImageMask")) is not "true" :
                Resolve(mask.Get("/ColorSpace")) is not ("/DeviceGray" or "/G")) return;
            var terminal = LastFilter(mask);
            if (!PixelFilter(terminal) && terminal is not ("/CCITTFaxDecode" or "/CCF" or "/JBIG2Decode" or "/DCTDecode" or "/DCT")) return;
            bool inverse = Resolve(mask.Get("/Decode")) is List<object> range && range is ["1","0"];
            var samples = new Dict { Offset = mask.Offset, Length = mask.Length };
            foreach (var pair in mask)
                if (pair.Key is not ("/Decode" or "/Mask" or "/SMask" or "/ImageMask")) samples[pair.Key] = pair.Value;
            samples["/ColorSpace"] = "/DeviceGray";
            if (stencil) samples["/BitsPerComponent"] = "1";
            ReserveImage(samples);
            image.SoftMask = terminal switch
            {
                "/CCITTFaxDecode" or "/CCF" or "/JBIG2Decode" => ReadFax(samples,PdfColorSpace.Gray,0),
                "/DCTDecode" or "/DCT" => Media.Create("mask.jpg",ReadStream(samples,ref remaining,skipLast:true).ToArray()),
                _ => PdfImage.Decode(samples,images.Count,item => ReadStream(item,ref remaining,image:item == samples),Resolve,PdfColorSpace.Gray)
            };
            if (image.SoftMask == null) return;
            image.InvertMask = inverse != stencil;
            image.SoftMask.Interpolate = Resolve(mask.Get("/Interpolate")) is "true";
            if (stencil || Resolve(mask.Get("/Matte")) is not List<object> matte) return;
            space ??= PdfColorSpace.Device(Resolve(obj.Get("/ColorSpace")) as string);
            if (space == null || space.Components != matte.Count || space.Components is not (1 or 3)) return;
            int Component(int i) => (int)Math.Round(255*Math.Clamp(N(matte[i]),0,1));
            image.MatteRgb = matte.Count == 1 ? space.Pack(Component(0)) : space.Pack(Component(0),Component(1),Component(2));
        }

        void Place(int index, PdfMatrix matrix, PdfText.TextState state, bool masking)
        {
            var box = new DocumentBox(matrix.E + Math.Min(0, matrix.A) + Math.Min(0, matrix.C),
                height - matrix.F - Math.Max(0, matrix.B) - Math.Max(0, matrix.D),
                matrix.E + Math.Max(0, matrix.A) + Math.Max(0, matrix.C),
                height - matrix.F - Math.Min(0, matrix.B) - Math.Min(0, matrix.D));
            if (!double.IsFinite(box.Left+box.Top+box.Right+box.Bottom)) throw new InvalidDataException("Invalid image transform.");
            // PDF image data starts at the top of a unit square whose origin
            // in user space is the lower left. Page coordinates increase down.
            string alt = state.Tag?.Owner.AlternativeText ?? "";
            if (alt.Length > descriptionBudget) alt = "";
            descriptionBudget -= alt.Length;
            var picture = Media.Block(images[index], index, alt, page) with
            {
                Structure = state.Tag?.Owner, Box = box, ImageClips = state.Clips, Paint = painting.Next(state),
                ImageTransform = (matrix.A,-matrix.B,-matrix.C,matrix.D,matrix.E+matrix.C,height-matrix.F-matrix.D)
            };
            if (masking) maskPictures.Add(picture);
            else if (displayOnly || state.Artifact) artifacts.Add(picture);
            else if (state.Tag != null) pictures.Add((state.Tag,picture));
            else blocks.Add(picture);
        }
    }

    private readonly PdfCMap.Cache cmaps = new();

    private PdfFont GetFont(Dict? set, string name)
    {
        if (set?.Get(name) is not { } item) return PdfFont.Default;
        var dict = Dictionary(item);
        if (fonts.TryGetValue(dict, out var cached)) return cached;
        string? cmap = dict.Get("/ToUnicode") is { } map ? StreamText(Dictionary(map)) : null;
        var encoding = dict.Get("/Subtype") is "/Type0"
            ? cmaps.Encoding(Resolve(dict.Get("/Encoding")),Resolve,StreamText) : null;
        var outlines = GetOutlines(dict,encoding != null);
        if (substitutes != null && outlines is not PdfType3)
            outlines = substitutes.Resolve(PdfFont.FontName(dict),outlines);
        return fonts[dict] = new PdfFont(dict,cmap,Resolve,encoding,cmaps)
            { Outlines = outlines, Report=report, ObjectId=item is Reference r ? r.Id : 0 };
    }

    // A broken or unsupported optional font must not prevent text extraction.
    private IPdfOutlines? GetOutlines(Dict font,bool hasEncoding)
    {
        if (fontBudget.Bytes <= 0) return null;
        try
        {
            bool cid = font.Get("/Subtype") is "/Type0";
            if (font.Get("/Subtype") is "/Type3") return Type3(font);
            string fontName = PdfFont.FontName(font);
            PdfTrueType? TrueType(ReadOnlyMemory<byte> fontData)
            {
                ReadOnlyMemory<byte> map = default;
                if (cid && Resolve(font.Get("/CIDToGIDMap")) is { } mapping && mapping is not "/Identity")
                {
                    if (mapping is not Dict stream) return null;
                    map = ReadStream(stream, ref fontBudget.Bytes);
                    if (map.IsEmpty || map.Length % 2 != 0) return null;
                }
                // An unfiltered stream may alias the caller's entire PDF. Capture only
                // the font bytes and keep the preview stable if that buffer is reused.
                if (fontBudget.CaptureFonts && fontData.Span.Overlaps(bytes.Buffer)) fontData=fontData.ToArray();
                var face = new PdfTrueType(fontData,cid,map,fontBudget);
                foreach (var axis in face.SetInstance(fontData,fontName,variations))
                    if (axes.Count < 256) axes.TryAdd((axis.Font,axis.Tag),axis);
                return face;
            }
            if (cid)
            {
                if (!hasEncoding ||
                    Resolve(font.Get("/DescendantFonts")) is not List<object> { Count: 1 } children ||
                    Resolve(children[0]) is not Dict child || child.Get("/Subtype") is not ("/CIDFontType2" or "/CIDFontType0")) return null;
                font = child;
            }
            else if (font.Get("/Subtype") is not ("/TrueType" or "/Type1")) return null;
            if (Resolve(font.Get("/FontDescriptor")) is not Dict descriptor) return null;
            if (Resolve(descriptor.Get("/FontFile3")) is Dict compact &&
                compact.Get("/Subtype") is "/Type1C" or "/CIDFontType0C" or "/OpenType")
            {
                var data = ReadStream(compact, ref fontBudget.Bytes);
                if (compact.Get("/Subtype") is "/OpenType" && data.Span.StartsWith(new byte[] { 0,1,0,0 }))
                    return TrueType(data);
                var cff = new PdfCff(data, cid, fontBudget, fontName, variations);
                foreach (var axis in cff.Axes)
                    if (axes.Count < 256) axes.TryAdd((axis.Font,axis.Tag),axis);
                return cff;
            }
            if (Resolve(descriptor.Get("/FontFile2")) is not Dict program) return null;
            return TrueType(ReadStream(program,ref fontBudget.Bytes));
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private string StreamText(Dict dict) => Encoding.Latin1.GetString(StreamData(dict).Span);

    private ReadOnlyMemory<byte> StreamData(Dict dict) => ReadStream(dict, ref remaining);
}
