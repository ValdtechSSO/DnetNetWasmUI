using System.IO.Compression;

namespace Dnet.Pdf;

/// <summary>Full copies omit unreachable objects. Incremental copies retain previous values.</summary>
public enum PdfSaveMode
{
    /// <summary>Serialize reachable objects to a new file.</summary>
    Full,
    /// <summary>Append a revision to the original bytes. Never use to remove sensitive data.</summary>
    Incremental,
    /// <summary>Full save with lossless compression of unfiltered streams where it saves space.</summary>
    Compact,
    /// <summary>Rewrite with source object numbers, free entries for gaps and normalized generation zero.</summary>
    PreserveNumbers,
    /// <summary>Rewrite with source object numbers and the generations of retained objects.</summary>
    PreserveReferences
}

public sealed partial class PdfDocument
{
    /// <summary>Returns a complete PDF, leaving this working copy unchanged.</summary>
    public byte[] Save(PdfSaveMode mode = PdfSaveMode.Full)
    {
        using var buffer = new MemoryStream();
        Save(buffer,mode);
        return buffer.ToArray();
    }

    /// <summary>Writes sequentially to a fresh destination and leaves it open. Discard partial output on failure.</summary>
    public void Save(Stream destination,PdfSaveMode mode = PdfSaveMode.Full) =>
        Write(destination,mode,null,saveLimit);

    /// <summary>Edits a complete seekable document and writes a full copy, up to 1792 MiB each.
    /// Keep the source stable and do not retain the borrowed editor after the callback.
    /// Use a distinct empty destination and discard partial output on failure. Restores the input position.
    /// The normal limits on decoded streams, added data, pages and object counts still apply.</summary>
    public static void EditLarge(Stream source,Stream destination,Action<PdfDocument> edit,
        CancellationToken cancellation=default) =>
        EditLarge(source,destination,edit,PdfSaveMode.Full,cancellation);

    /// <summary>Streams a full, number-preserving, reference-preserving or incremental copy.
    /// Incremental mode retains the source including older values and requires a final startxref.
    /// Source and destination must be distinct. Discard partial output on any failure.</summary>
    public static void EditLarge(Stream source,Stream destination,Action<PdfDocument> edit,
        PdfSaveMode mode,CancellationToken cancellation=default)
    {
        if (mode is not (PdfSaveMode.Full or PdfSaveMode.PreserveNumbers or PdfSaveMode.PreserveReferences or PdfSaveMode.Incremental))
            throw new ArgumentOutOfRangeException(nameof(mode));
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(edit);
        if (!source.CanRead || !source.CanSeek || source==destination || !destination.CanWrite ||
            destination.CanSeek && (destination.Position!=0 || destination.Length!=0))
            throw new ArgumentException("Expected a stable seekable input and distinct empty output.");
        cancellation.ThrowIfCancellationRequested();
        long origin=source.Position,length=source.Length-origin;
        if (length is <8 or >LargeLimit) throw Invalid();
        var input=new Dnet.Docling.PdfInput(source,origin,(int)length,cancellation) { ReadBudget=MaxBytes };
        PdfDocument? doc=null;
        try
        {
            if (!input.AsSpan(0,5).SequenceEqual("%PDF-"u8)) throw Invalid();
            doc=new PdfDocument(input);
            doc.Writable();
            input.ReadBudget=MaxBytes;
            edit(doc);
            cancellation.ThrowIfCancellationRequested();
            input.ReadBudget=LargeLimit+65536L;
            doc.Write(destination,mode,null,LargeLimit,cancellation);
        }
        finally
        {
            if (doc!=null) doc.expiredEditor=true;
            input.ReadBudget=0;
            source.Position=origin;
        }
    }

    private interface IProtection
    {
        Dict Parameters { get; }
        byte[] Encrypt(ReadOnlySpan<byte> plain);
        string Identifier { get; }
    }

    private void Write(Stream destination,PdfSaveMode mode,IProtection? security,int limit=MaxBytes,
        CancellationToken cancellation=default)
    {
        Writable();
        if (mode is not (PdfSaveMode.Full or PdfSaveMode.Incremental or PdfSaveMode.Compact or PdfSaveMode.PreserveNumbers or PdfSaveMode.PreserveReferences))
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (!destination.CanWrite || destination.CanSeek && (destination.Position != 0 || destination.Length != 0))
            throw new ArgumentException("Expected an empty writable stream.",nameof(destination));
        if (pages.Count == 0) throw new InvalidOperationException("Add a page before writing.");
        if (flat) UpdateTree();
        bool append = mode == PdfSaveMode.Incremental;
        bool keepNumbers = append || mode is PdfSaveMode.PreserveNumbers or PdfSaveMode.PreserveReferences;
        int previous = 0;
        if (append)
        {
            int start=windowed==null ? 0 : Math.Max(0,windowed.Length-65536);
            ReadOnlySpan<byte> tail=windowed==null ? original : windowed.AsSpan(start,windowed.Length-start);
            int end = tail.LastIndexOf("%%EOF"u8);
            int marker = end < 0 ? -1 : tail[..end].LastIndexOf("startxref"u8);
            if (marker < 0 || RevisionCount >= 65 || !int.TryParse(Encoding.ASCII.GetString(tail[(marker+9)..end]),out previous)
                || previous <= 0 || previous >= start+marker || objects.Values.Any(v => v is Dict d && d.ContainsKey("/Linearized")))
                throw new NotSupportedException("No appendable base revision.");
        }
        var reachable = Reachable();
        var aliases = mode == PdfSaveMode.Compact ? RepeatedStreams(reachable) : null;
        var ids = reachable.Where(id => (!append || dirty.Contains(id)) && aliases?.ContainsKey(id)!=true).Order().ToArray();
        var numbers = new int[next];
        for (int i=0; i<ids.Length; i++) numbers[ids[i]] = i+1;
        if (aliases != null)
            foreach (var (id,target) in aliases) numbers[id] = numbers[target];
        int size = keepNumbers ? next : ids.Length+1;
        int encryptionId = security == null ? 0 : size++;
        var offsets = new int[size];
        var output = new Output(destination,keepNumbers ? null : numbers,append || mode==PdfSaveMode.PreserveReferences ? generations : null,limit);
        byte[]? transfer=null;
        void CopyRange(int offset,int length)
        {
            using var slice=windowed!.Open(offset,length);
            transfer ??= new byte[32768];
            while (length>0)
            {
                cancellation.ThrowIfCancellationRequested();
                int n=Math.Min(length,transfer.Length);
                slice.ReadExactly(transfer.AsSpan(0,n));
                output.Raw(transfer.AsSpan(0,n));
                length-=n;
            }
        }
        if (append)
        {
            if (windowed==null) output.Raw(original);
            else CopyRange(0,windowed.Length);
            if (dirty.Count==0) return;
            output.Raw("\n"u8);
        }
        else if (printExchange) output.Raw("%PDF-1.6\n%\u00e2\u00e3\u00cf\u00d3\n"u8);
        else output.Raw(catalog.Get("/Version") is "/2.0" || original.AsSpan().StartsWith("%PDF-2.0"u8) || windowed?.AsSpan(0,8).SequenceEqual("%PDF-2.0"u8)==true || security != null
            ? "%PDF-2.0\n%\u00e2\u00e3\u00cf\u00d3\n"u8 : "%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n"u8);
        output.Security = security;
        using var scratch = new MemoryStream();
        foreach (int id in ids)
        {
            cancellation.ThrowIfCancellationRequested();
            object obj = objects[id];
            int number = keepNumbers ? id : numbers[id];
            Header(number);
            if (obj is Dict d && (d.Offset != 0 || data.ContainsKey(d)))
            {
                if (windowed!=null && limit>MaxBytes && !data.ContainsKey(d))
                {
                    int length=SourceLength(d,limit);
                    output.Dictionary(d,length,false);
                    output.Raw("\nstream\n"u8);
                    CopyRange(d.Offset,length);
                    output.Raw("\nendstream\nendobj\n"u8);
                    continue;
                }
                var bytes = Bytes(d,limit);
                bool compressed = false;
                if (mode == PdfSaveMode.Compact && bytes.Length > 64 && !d.ContainsKey("/Filter") &&
                    !d.ContainsKey("/DecodeParms") && !d.ContainsKey("/F") && bytes.Length <= 16*1024*1024)
                {
                    scratch.SetLength(0);
                    using (var z = new ZLibStream(scratch,CompressionLevel.Optimal,true)) z.Write(bytes.Span);
                    if (scratch.Length+24 < bytes.Length)
                    {
                        compressed = true;
                        bytes = scratch.GetBuffer().AsMemory(0,(int)scratch.Length);
                    }
                }
                if (security != null) bytes = security.Encrypt(bytes.Span);
                output.Dictionary(d,bytes.Length,compressed);
                output.Raw("\nstream\n"u8);
                output.Raw(bytes.Span);
                output.Raw("\nendstream"u8);
            }
            else output.Value(obj);
            output.Raw("\nendobj\n"u8);
        }
        output.Security = null;
        if (security != null)
        {
            Header(encryptionId);
            output.Value(security.Parameters);
            output.Raw("\nendobj\n"u8);
        }
        int xref = output.Count;
        output.Raw("xref\n"u8);
        if (!append)
        {
            output.Raw("0 "u8);
            output.Number(size);
            output.Raw("\n"u8);
            int free = 0;
            for (int i=size-1;i>0;i--)
                if (offsets[i]==0) { offsets[i] = -free; free = i; }
            output.Number(free,true);
            output.Raw(" 65535 f \n"u8);
        }
        for (int i=1; i<size; i++)
        {
            if (offsets[i] <= 0)
            {
                if (!append) { output.Number(-offsets[i],true); output.Raw(" 00000 f \n"u8); }
                continue;
            }
            if (append) { output.Number(i); output.Raw(" 1\n"u8); }
            output.Number(offsets[i],true);
            output.Generation(i,true);
            output.Raw(" n \n"u8);
        }
        output.Raw("trailer\n<< /Size "u8);
        output.Number(size);
        output.Raw(" /Root "u8);
        output.Value(root);
        if (append) { output.Raw(" /Prev "u8); output.Number(previous); }
        if (info != null) { output.Raw(" /Info "u8); output.Value(info); }
        if (security != null)
        {
            output.Raw(" /Encrypt "u8);
            output.Number(encryptionId);
            output.Raw(" 0 R /ID "u8);
            output.Value(new List<object> {security.Identifier,security.Identifier});
        }
        else if (fileId is List<object> { Count:2 } identifiers && identifiers.All(s=>s is string t && t.StartsWith('(')))
        {
            output.Raw(" /ID "u8);
            output.Value(identifiers);
        }
        output.Raw(" >>\nstartxref\n"u8);
        output.Number(xref);
        output.Raw("\n%%EOF\n"u8);

        void Header(int number)
        {
            offsets[number] = output.Count;
            output.Number(number);
            output.Generation(number);
            output.Raw(" obj\n"u8);
        }
    }

    // Share plain page commands and simple images with identical decoding parameters.
    // A fingerprint only finds candidates. Exact comparison decides, with a work limit.
    private Dictionary<int,int> RepeatedStreams(HashSet<int> reachable)
    {
        var result = new Dictionary<int,int>();
        var candidates = new Dictionary<(int Length,byte Start,byte Middle,byte End,bool Image),int>();
        var imageBySize = new Dictionary<(string Space,int Width,int Height),int>();
        long work = MaxBytes, decoded = 32*1024*1024;
        foreach (var id in pages)
        {
            object? contents = Dictionary(id).Get("/Contents");
            if (Resolve(contents) is List<object> array)
            {
                foreach (var part in array) Consider(part);
            }
            else Consider(contents);
            if (work <= 0) break;
        }
        foreach (int id in reachable)
        {
            if (work<=0) break;
            // Only reuse encoded samples when every interpretation parameter is identical.
            // Never merge distinct resource identities such as tagged image objects.
            if (objects[id] is Dict encoded && encoded.Get("/Subtype") is "/Image" &&
                (encoded.Get("/Filter") is "/DCTDecode" or "/JPXDecode" || encoded.ContainsKey("/SMask") ||
                 encoded.ContainsKey("/Mask") || encoded.Get("/ImageMask") is "true") &&
                encoded.Keys.All(k=>k is "/Type" or "/Subtype" or "/Width" or "/Height" or "/ColorSpace" or
                    "/BitsPerComponent" or "/Length" or "/Filter" or "/Mask" or "/SMask" or "/ImageMask" or
                    "/Interpolate" or "/Intent" or "/SMaskInData") && (encoded.Offset!=0 || data.ContainsKey(encoded)))
            {
                Consider(new Reference(id),true);
                continue;
            }
            if (objects[id] is Dict image && image.Get("/Subtype") is "/Image" && image.Get("/Type") is "/XObject" &&
                image.Get("/ColorSpace") is "/DeviceRGB" or "/DeviceGray" && image.Get("/BitsPerComponent") is "8" &&
                image.Get("/Filter") is "/FlateDecode" && image.Get("/Width") is string && image.Get("/Height") is string &&
                image.Get("/Length") is string && image.Count==8 && (image.Offset!=0 || data.ContainsKey(image)))
            {
                Consider(new Reference(id),true);
                if (result.ContainsKey(id) || decoded<=0 || !int.TryParse(image["/Width"] as string,out int w) ||
                    !int.TryParse(image["/Height"] as string,out int h) || w<=0 || h<=0 || (long)w*h>16777216) continue;
                string space=(string)image["/ColorSpace"];
                var geometry=(space,w,h);
                if (imageBySize.TryGetValue(geometry,out int other))
                {
                    int length=w*h*(space=="/DeviceGray" ? 1 : 3);
                    if (2L*length<=decoded && SameSamples(Bytes(image),Bytes((Dict)objects[other]),length))
                    {
                        result[id]=other;
                        continue;
                    }
                }
                imageBySize[geometry]=id;
            }
        }
        return result;

        bool SameSamples(ReadOnlyMemory<byte> a,ReadOnlyMemory<byte> b,int length)
        {
            // Compare complete decoded rows, including exact decoded length, without
            // allocating a second frame. Corrupt or oversized streams stay separate.
            if (a.Length>4194304 || b.Length>4194304 || (work-=a.Length+b.Length)<0) return false;
            decoded-=2L*length;
            using var left=new MemoryStream(a.ToArray(),false);
            using var right=new MemoryStream(b.ToArray(),false);
            using var x=new ZLibStream(left,CompressionMode.Decompress);
            using var y=new ZLibStream(right,CompressionMode.Decompress);
            Span<byte> one=stackalloc byte[2048], two=stackalloc byte[2048];
            try
            {
                while (length>0)
                {
                    int n=Math.Min(length,one.Length);
                    x.ReadExactly(one[..n]);
                    y.ReadExactly(two[..n]);
                    if (!one[..n].SequenceEqual(two[..n])) return false;
                    length-=n;
                }
                return x.ReadByte()==-1 && y.ReadByte()==-1;
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return false; }
        }

        void Consider(object? item,bool image = false)
        {
            if (--work <= 0 || item is not Reference r || objects[r.Id] is not Dict d || !image && d.Count != 1 ||
                !d.ContainsKey("/Length") || result.ContainsKey(r.Id)) return;
            var bytes = Bytes(d).Span;
            if (bytes.IsEmpty || (work -= bytes.Length)<0) return;
            var key = (bytes.Length,bytes[0],bytes[bytes.Length/2],bytes[^1],image);
            if (candidates.TryGetValue(key,out int candidate) && candidate != r.Id &&
                objects[candidate] is Dict other && (!image || d.Count==other.Count && d.All(pair=>Equals(pair.Value,other.Get(pair.Key)))) &&
                bytes.SequenceEqual(Bytes(other).Span)) result.Add(r.Id,result.GetValueOrDefault(candidate,candidate));
            else candidates[key] = r.Id;
        }
    }

    private HashSet<int> Reachable()
    {
        var seen = new HashSet<int>();
        var pending = new Queue<int>();
        var active = pages.ToHashSet();
        Collect(root);
        if (info != null) Collect(info);
        while (pending.TryDequeue(out int id))
        {
            if (!objects.TryGetValue(id,out object? obj)) throw Invalid();
            if (obj is Dict d && d.Get("/Type") is "/Page" && !active.Contains(new Reference(id)))
                throw new NotSupportedException("A retained link or field references a removed page.");
            Collect(obj);
        }
        return seen;

        void Collect(object value)
        {
            if (value is Reference r)
            {
                if (r.Generation != 0 || r.Id <= 0 || r.Id >= next) throw Invalid();
                if (seen.Add(r.Id)) pending.Enqueue(r.Id);
            }
            else if (value is List<object> a) foreach (var item in a) Collect(item);
            else if (value is Dict dict)
                foreach (var (key,item) in dict)
                    if (key != "/Length" || dict.Offset == 0) Collect(item);
        }
    }

    private sealed class Output(Stream destination,int[]? numbers,Dictionary<int,int>? sourceGenerations = null,int limit=MaxBytes)
    {
        internal IProtection? Security;
        internal int Count;
        internal void Raw(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length > limit-Count) throw Invalid();
            destination.Write(bytes);
            Count += bytes.Length;
        }

        internal void Number(int n,bool pad = false)
        {
            Span<byte> digits = stackalloc byte[16];
            if (!n.TryFormat(digits,out int used,pad ? "D10" : "D",CultureInfo.InvariantCulture)) throw Invalid();
            Raw(digits[..used]);
        }
        internal void Generation(int id,bool pad = false)
        {
            int n=sourceGenerations?.GetValueOrDefault(id) ?? 0;
            if (n==0) { Raw(pad ? " 00000"u8 : " 0"u8); return; }
            Span<byte> digits = stackalloc byte[5];
            if (!n.TryFormat(digits,out int used,pad ? "D5" : "D",CultureInfo.InvariantCulture)) throw Invalid();
            Raw(" "u8);
            Raw(digits[..used]);
        }
        private void Token(string s)
        {
            Span<byte> chunk = stackalloc byte[256];
            var remaining = s.AsSpan();
            while (!remaining.IsEmpty)
            {
                int n = Math.Min(remaining.Length,chunk.Length);
                Encoding.Latin1.GetBytes(remaining[..n],chunk);
                Raw(chunk[..n]);
                remaining = remaining[n..];
            }
        }
        private void Name(string name)
        {
            if (!name.StartsWith('/') || name.AsSpan(1).IndexOfAny("()<>[]{}/%\0\t\n\f\r ") >= 0)
                throw Invalid();
            Token(name);
        }
        private void Hex(string token)
        {
            ReadOnlySpan<char> source = token.AsSpan(1);
            Raw("<"u8);
            if (Security != null)
            {
                byte[] plain = Encoding.Latin1.GetBytes(token[1..]);
                try { HexBytes(Security.Encrypt(plain)); }
                finally { Array.Clear(plain); }
            }
            else
            {
                Span<byte> buffer = stackalloc byte[256];
                while (!source.IsEmpty)
                {
                    int n = Math.Min(source.Length,buffer.Length);
                    Encoding.Latin1.GetBytes(source[..n],buffer);
                    HexBytes(buffer[..n]);
                    source = source[n..];
                }
            }
            Raw(">"u8);
        }
        private void HexBytes(ReadOnlySpan<byte> bytes)
        {
            ReadOnlySpan<byte> hex = "0123456789ABCDEF"u8;
            Span<byte> buffer = stackalloc byte[512];
            while (!bytes.IsEmpty)
            {
                int n = Math.Min(bytes.Length,256);
                for (int i=0;i<n;i++)
                {
                    buffer[2*i] = hex[bytes[i]>>4];
                    buffer[2*i+1] = hex[bytes[i]&15];
                }
                Raw(buffer[..(2*n)]);
                bytes = bytes[n..];
            }
        }

        internal void Dictionary(Dict dict,int length = -1,bool compressed = false)
        {
            Raw("<<"u8);
            foreach (var (key,item) in dict)
            {
                if (length >= 0 && key == "/Length") continue;
                Raw(" "u8);
                Name(key);
                Raw(" "u8);
                Value(item);
            }
            if (compressed) Raw(" /Filter /FlateDecode"u8);
            if (length >= 0) { Raw(" /Length "u8); Number(length); }
            Raw(" >>"u8);
        }
        internal void Value(object value)
        {
            switch (value)
            {
                case SignatureSlot slot: slot.Write(this); break;
                case Dict d: Dictionary(d); break;
                case Reference r:
                    Number(numbers == null ? r.Id : numbers[r.Id]);
                    Generation(r.Id);
                    Raw(" R"u8);
                    break;
                case List<object> list:
                    Raw("["u8);
                    foreach (var item in list) { Value(item); Raw(" "u8); }
                    Raw("]"u8);
                    break;
                case string s when s.StartsWith('('): Hex(s); break;
                case string s when s.StartsWith('/'): Name(s); break;
                case string s when s is "true" or "false" or "null" ||
                    s.Length <= 64 && s.AsSpan().IndexOfAnyExcept("0123456789+-.") < 0 &&
                    double.TryParse(s,NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out _):
                    Token(s);
                    break;
                default: throw Invalid();
            }
        }
    }
}
