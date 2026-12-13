using System.IO.Compression;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

#if DOCLING_EXTERNAL_MAPS
/// <summary>Lab-only companion data for named CMaps. The packaged library embeds these tables.</summary>
public static class DnetDocLabMaps
{
    private static List<byte[]>? tables;
    /// <summary>Installs the compressed tables from the local publish directory.</summary>
    public static void Load(byte[] data)
    {
        var next = new List<byte[]>();
        for (int i = 0; i < data.Length;)
        {
            if (data.Length-i < 4 || next.Count >= 512) throw new InvalidDataException();
            int size = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i));
            i += 4;
            if (size < 0 || size > data.Length-i) throw new InvalidDataException();
            next.Add(data[i..(i+size)]);
            i += size;
        }
        tables = next;
    }

    internal static byte[] Get(int index) => tables == null ? throw new FileNotFoundException("docling-cmaps.bin")
        : index < tables.Count ? tables[index] : throw new InvalidDataException();
}
#endif

// Source codes, character identifiers (CIDs) and Unicode values are separate
// namespaces. Only the CID is used for metrics and CIDToGIDMap lookup.
internal sealed partial class PdfCMap
{
    private enum Codec { Legacy, UTF8, UTF16, UTF32, UCS2 }
    private sealed record Table(string Collection,string? Parent,bool Vertical,Codec Codec,Space[] Spaces,int Data);
    private readonly record struct Range(long First,long Last,int Cid);
    internal readonly record struct Space(int Length,uint First,uint Last)
    {
        internal bool Matches(uint code)
        {
            // A code space constrains each byte separately. This matters for
            // GBK2K, whose two- and four-byte codes share their first byte.
            for (int i = 0; i < Length*8; i += 8)
            {
                uint b = (code>>i)&255;
                if (b < ((First>>i)&255) || b > ((Last>>i)&255)) return false;
            }
            return true;
        }
    }

    private readonly PdfCMap? parent;
    private readonly Codec codec;
    private readonly Space[] spaces;
    private readonly Range[] ranges;
    private readonly bool identity;
    internal bool Vertical { get; }
    internal string? Collection { get; }
    internal bool Unicode => codec != Codec.Legacy;

    private PdfCMap(string? collection,bool vertical,Codec encoding,Space[] codes,Range[] entries,
        PdfCMap? inherited = null,bool direct = false)
    {
        parent = inherited;
        Collection = collection ?? parent?.Collection;
        Vertical = vertical;
        codec = encoding;
        spaces = codes.Length == 0 ? parent?.spaces ?? [] : codes;
        ranges = entries;
        identity = direct;
    }

    internal static long Key(int length,uint code) => ((long)length<<32)|code;

    internal static long Code(string token)
    {
        if (token.Length is < 2 or > 5 || token[0] != '(') throw new InvalidDataException("Invalid PDF character code.");
        uint value = 0;
        for (int i = 1; i < token.Length; i++) value = (value<<8)|token[i];
        return Key(token.Length-1,value);
    }

    internal static Space CodeSpace(string left,string right)
    {
        long a = Code(left), b = Code(right);
        if (left.Length != right.Length || a > b) throw new InvalidDataException("Invalid PDF code space.");
        return new(left.Length-1,(uint)a,(uint)b);
    }

    internal static long ReadCode(string token,ref int at,int fixedSize,ReadOnlySpan<Space> codes)
    {
        uint code = 0;
        for (int length = 1; length <= 4 && at < token.Length; length++)
        {
            code = (code<<8)|token[at++];
            if (length == fixedSize) return Key(length,code);
            if (fixedSize > 0) continue;
            foreach (var space in codes)
                if (length == space.Length && space.Matches(code)) return Key(length,code);
        }
        throw new InvalidDataException("Invalid or incomplete PDF text code.");
    }

    internal long Next(string token,ref int at) => ReadCode(token,ref at,0,spaces);

    private int Scalar(long key)
    {
        uint code = (uint)key;
        if (codec == Codec.UTF8)
        {
            int length = (int)(key>>32);
            int shift = 8*(length-1);
            uint value = code>>shift & (uint)(length == 1 ? 127 : 127>>length);
            while (shift > 0)
            {
                shift -= 8;
                value = (value<<6)|((code>>shift)&63);
            }
            if (value < (length switch { 2 => 128, 3 => 2048, 4 => 65536, _ => 0 }))
                throw new InvalidDataException("Overlong PDF text code.");
            code = value;
        }
        else if (codec == Codec.UTF16 && code > 65535)
            code = 65536+((code>>16)-0xd800)*1024+(code&65535)-0xdc00;
        if (code > 0x10ffff || code is >= 0xd800 and <= 0xdfff) throw new InvalidDataException("Invalid Unicode scalar.");
        return (int)code;
    }

    internal int Lookup(long key,out int scalar)
    {
        scalar = Unicode ? Scalar(key) : -1;
        for (PdfCMap? map = this; map != null; map = map.parent)
        {
            if (map.identity) return (int)(key&65535);
            if (map.Unicode && scalar < 0) scalar = map.Scalar(key);
            long code = map.Unicode ? scalar : key;
            int lo = 0, hi = map.ranges.Length;
            while (lo < hi)
            {
                int i = (lo+hi)/2;
                var r = map.ranges[i];
                if (code < r.First) hi = i;
                else if (code > r.Last) lo = i+1;
                else return r.Cid+(int)(code-r.First);
            }
        }
        return 0;
    }

    // Only the generated data reaches this reader. The varints encode gaps
    // between sorted intervals and signed differences between successive IDs.
    private sealed class Packed
    {
        private readonly byte[] data;
        private int at;
        internal Packed(int index)
        {
#if DOCLING_EXTERNAL_MAPS
            using var compressed = new MemoryStream(DnetDocLabMaps.Get(index));
#else
            using var compressed = new MemoryStream(Data(index).ToArray());
#endif
            using var stream = new ZLibStream(compressed,CompressionMode.Decompress);
            using var decoded = new MemoryStream();
            stream.CopyTo(decoded);
            data = decoded.ToArray();
        }
        internal long Number()
        {
            long value = 0;
            for (int shift = 0; shift < 42; shift += 7)
            {
                byte part = data[at++];
                value |= (long)(part&127)<<shift;
                if (part < 128) return value;
            }
            throw new InvalidDataException();
        }
        internal int Delta()
        {
            int n = (int)Number();
            return (n>>1)^-(n&1);
        }
    }

    // Share tables between fonts in one conversion. Other documents and
    // non-CJK files do not retain decompressed dictionaries.
    internal sealed class Cache
    {
        private readonly Dictionary<string,PdfCMap> named = [];
        private readonly Dictionary<string,string?[]> unicode = [];
        private readonly Dictionary<Dict,PdfCMap> embedded = [];
        private int remaining = 131072;

        internal PdfCMap? Named(string name)
        {
            if (named.TryGetValue(name,out var cached)) return cached;
            if (name is "/Identity-H" or "/Identity-V")
                return named[name] = new(null,name == "/Identity-V",Codec.Legacy,[new(2,0,65535)],[],direct:true);
            if (Predefined(name) is not { } table) return null;
            var input = new Packed(table.Data);
            var entries = new Range[(int)input.Number()];
            long first = 0;
            int cid = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                long n = input.Number();
                first += n>>1;
                int length = (n&1) == 0 ? 1 : (int)input.Number()+1;
                cid += input.Delta();
                entries[i] = new(first,first+length-1,cid);
                first += length;
                cid += length;
            }
            var parent = table.Parent == null ? null : Named(table.Parent);
            return named[name] = new(table.Collection,table.Vertical,table.Codec,table.Spaces,entries,parent);
        }

        internal string?[]? ToUnicode(string? collection)
        {
            if (collection == null) return null;
            if (unicode.TryGetValue(collection,out var cached)) return cached;
            if (Reverse(collection) is not { } encoded) return null;
            var input = new Packed(encoded);
            var result = new string?[65536];
            int count = (int)input.Number(), cid = 0, unit = 0;
            var chars = new char[32];
            for (int i = 0; i < count; i++)
            {
                int n = (int)input.Number();
                cid += n>>5;
                int length = (n&31)+1;
                for (int j = 0; j < length; j++) chars[j] = (char)(unit += input.Delta());
                result[cid++] = new string(chars,0,length);
            }
            return unicode[collection] = result;
        }

        internal PdfCMap? Encoding(object? value,Func<object?,object?> resolve,Func<Dict,string> read,int depth = 0)
        {
            if (value is string name) return Named(name);
            if (value is not Dict dict) return null;
            if (embedded.TryGetValue(dict,out var cached)) return cached;
            if (depth >= 8) throw new InvalidDataException("Excessive CMap inheritance.");
            var inherited = Encoding(resolve(dict.Get("/UseCMap")),resolve,read,depth+1);
            var input = new PdfSyntax(read(dict));
            string? mode = resolve(dict.Get("/WMode")) as string;
            var codes = new List<Space>();
            var entries = new List<Range>();
            string token, previous = "";
            while ((token = input.Next()) != "")
            {
                if (token == "/WMode") mode = input.Next();
                if (token == "usecmap") inherited = Named(previous) ?? throw new NotSupportedException("Unknown base CMap.");
                previous = token;
                if (token is not ("begincidchar" or "begincidrange" or "begincodespacerange")) continue;
                bool space = token == "begincodespacerange", single = token == "begincidchar";
                string end = space ? "endcodespacerange" : single ? "endcidchar" : "endcidrange";
                while ((token = input.Next()) != end)
                {
                    if (--remaining < 0) throw new InvalidDataException("PDF CMap limit.");
                    if (space)
                    {
                        if (codes.Count >= 128) throw new InvalidDataException("Excessive PDF code spaces.");
                        codes.Add(CodeSpace(token,input.Next()));
                        continue;
                    }
                    long first = Code(token), last = single ? first : Code(input.Next());
                    if (first > last || first>>32 != last>>32 || !int.TryParse(input.Next(),out int cid) ||
                        cid < 0 || cid+last-first > 65535) throw new InvalidDataException("Invalid PDF CID range.");
                    entries.Add(new(first,last,cid));
                }
            }
            entries.Sort(static (a,b) => a.First.CompareTo(b.First));
            for (int i = 1; i < entries.Count; i++)
                if (entries[i].First <= entries[i-1].Last) throw new InvalidDataException("Overlapping PDF CID ranges.");
            if (codes.Count == 0 && inherited == null) throw new InvalidDataException("Missing CMap code spaces.");
            return embedded[dict] = new(null,mode == null ? inherited?.Vertical == true : mode == "1",
                Codec.Legacy,codes.ToArray(),entries.ToArray(),inherited);
        }
    }
}
