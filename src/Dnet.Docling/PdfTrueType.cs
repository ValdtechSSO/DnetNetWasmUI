using System.Buffers.Binary;

namespace Dnet.Docling;

/// <summary>A positioned glyph from an embedded PDF font. Multiple placements share one outline.</summary>
public readonly partial struct DocumentGlyph
{
    internal readonly record struct Point(double X, double Y, bool OnCurve, bool End);
    internal readonly record struct Layer(int Start,int Count,int Ink,bool EvenOdd);
    private readonly ReadOnlyMemory<Point> points;
    // Retain original text metrics only for the authoring preview. Extraction need not
    // keep the decoded font data alive after the reader has finished.
    internal sealed record SourceGlyph(ReadOnlyMemory<byte> Font,int Id,string Text,double Advance,int Units);
    internal SourceGlyph? Source { get; init; }
    internal PdfMatrix Placement => transform;
    private readonly Layer[]? layers;
    private readonly int inherited;
    private readonly PdfMatrix transform;

    internal DocumentGlyph(ReadOnlyMemory<Point> points, PdfMatrix transform, int rgb, Layer[]? layers = null, bool evenOdd = false)
    {
        this.points = points;
        this.transform = transform;
        this.layers = layers;
        inherited = rgb;
        Rgb = layers is { Length: > 0 } && layers[0].Ink >= 0 ? layers[0].Ink : rgb;
        EvenOdd = layers is { Length: 1 } ? layers[0].EvenOdd : evenOdd;
    }

    /// <summary>Foreground color as packed RGB.</summary>
    public int Rgb { get; }

    /// <summary>Number of points across all closed contours.</summary>
    public int PointCount => points.Length;

    /// <summary>Number of fills in drawing order. A conventional outline has one fill.</summary>
    public int LayerCount => layers?.Length ?? (points.IsEmpty ? 0 : 1);

    /// <summary>Whether to use even-odd filling for this outline instead of nonzero winding.</summary>
    public bool EvenOdd { get; }

    /// <summary>Returns a single positioned fill, including its color and winding rule.</summary>
    public DocumentGlyph GetLayer(int index)
    {
        if ((uint)index >= LayerCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (layers == null) return this;
        var layer = layers[index];
        return new(points.Slice(layer.Start,layer.Count),transform,layer.Ink < 0 ? inherited : layer.Ink,null,layer.EvenOdd);
    }

    /// <summary>Returns a point in unrotated page coordinates. Consecutive quadratic controls
    /// imply an on-curve midpoint. Each contour closes back to its first point.</summary>
    public (double X, double Y, bool OnCurve, bool EndContour) GetPoint(int index)
    {
        if ((uint)index >= PointCount) throw new ArgumentOutOfRangeException(nameof(index));
        return TransformPoint(points.Span[index]);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private (double X,double Y,bool OnCurve,bool EndContour) TransformPoint(Point point)
    {
        return (transform.A * point.X + transform.C * point.Y + transform.E,
                transform.B * point.X + transform.D * point.Y + transform.F, point.OnCurve, point.End);
    }
}

internal interface IPdfOutlines
{
    DocumentGlyph? Place(int code, ReadOnlySpan<char> text, PdfMatrix origin, double height, double size, double scale, int rgb);
}

// Read only quadratic sfnt outlines. Never execute embedded hint programs, install fonts
// or expose the source stream through the public API.
internal sealed partial class PdfTrueType : IPdfOutlines
{
    internal sealed class Budget
    {
        public int Bytes = 8 * 1024 * 1024;
        // Word buffers freeze at their exact length. Bound the total retained
        // placements separately from the work allowed for a single page.
        private int remaining = 500000;
        internal bool CaptureFonts;
        // A reader decodes one glyph at a time. Only the exact-sized copies
        // enter face caches, so all faces can share the builder.
        private readonly List<DocumentGlyph.Point> scratch=[];
        // Simple glyphs finish reading these before the next component starts.
        internal byte[] Flags=[];
        internal int[] XPositions=[];
        internal List<DocumentGlyph.Point> BeginOutline()
        {
            scratch.Clear();
            return scratch;
        }
        private int pageRemaining = 200000;
        public void BeginPage() => pageRemaining = 200000;
        public bool Place(int count = 1) => (pageRemaining -= count) >= 0 && (remaining -= count) >= 0;
        public int Points = 250000, Components = 65536;
        public int CffWork = 2000000, VariationWork = 2000000;
    }

    private readonly Budget budget;
    private readonly bool cid, wide;
    private readonly int units, count;
    private readonly ReadOnlyMemory<byte> locations, outlines, codes;
    private readonly SimpleMap simple;
    private readonly ReadOnlyMemory<byte> fontFile;
    private readonly int faceIndex;
    private readonly Dictionary<int, DocumentGlyph.Point[]> cache = [];
    private Dictionary<int,DocumentGlyph.SourceGlyph>? captured;

    private static int U16(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadUInt16BigEndian(b.Slice(i, 2));
    private static int S16(ReadOnlySpan<byte> b, int i) => (short)U16(b, i);
    private static int I32(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadInt32BigEndian(b.Slice(i, 4));
    private static InvalidDataException Invalid() => new("Invalid or unsupported TrueType outline.");

    public PdfTrueType(ReadOnlyMemory<byte> data, bool cid, ReadOnlyMemory<byte> mapping, Budget budget,int faceIndex = 0)
    {
        this.budget = budget;
        fontFile = data;
        this.faceIndex = faceIndex;
        this.cid = cid;
        int directory = DirectoryOffset(data.Span,faceIndex);
        if (I32(data.Span,directory) is not (0x00010000 or 0x74727565) || U16(data.Span,directory+4) > 256) throw Invalid();
        ReadOnlyMemory<byte> Table(ReadOnlySpan<byte> name) => SfntTable(data,name,false,faceIndex);
        var head = Table("head"u8).Span;
        units = U16(head, 18);
        if (units is < 16 or > 16384 || U16(head, 50) > 1) throw Invalid();
        wide = U16(head, 50) != 0;
        count = U16(Table("maxp"u8).Span, 4);
        locations = Table("loca"u8);
        outlines = Table("glyf"u8);
        if (locations.Length < (count + 1) * (wide ? 4 : 2)) throw Invalid();
        if (cid) codes = mapping;
        else simple = ReadSimpleMap(Table("cmap"u8),SfntTable(data,"GSUB"u8,true,faceIndex));
    }

    // A TTC directory belongs to a face, but the table offsets are
    // absolute within the original collection. Keep shared tables in place.
    internal static int FaceCount(ReadOnlySpan<byte> bytes)
    {
        if (!bytes.StartsWith("ttcf"u8)) return 1;
        if (bytes.Length < 16 || I32(bytes,4) is not (0x00010000 or 0x00020000)) throw Invalid();
        int faces = I32(bytes,8);
        if (faces is < 1 or > 1024 || bytes.Length < 12+4*faces) throw Invalid();
        return faces;
    }

    private static int DirectoryOffset(ReadOnlySpan<byte> bytes,int index)
    {
        int count = FaceCount(bytes);
        if ((uint)index >= count) throw Invalid();
        if (!bytes.StartsWith("ttcf"u8)) return 0;
        int offset = I32(bytes,12+4*index);
        if (offset < 12+4*count || offset > bytes.Length-12) throw Invalid();
        return offset;
    }

    internal string? FamilyName()
    {
        try
        {
            var names = SfntTable(fontFile,"name"u8,true,faceIndex).Span;
            if (names.Length < 6) return null;
            int start = U16(names,4), best = 0;
            string? found = null;
            for (int i = 0; i < Math.Min(U16(names,2),512); i++)
            {
                int at = 6+12*i;
                if (at+12 > names.Length) break;
                int id = U16(names,at+6), length = U16(names,at+8), pos = start+U16(names,at+10);
                if (U16(names,at) is not (0 or 3) || id is not (1 or 4) || length is 0 or > 512 ||
                    length%2 != 0 || pos > names.Length-length) continue;
                int score = id+(U16(names,at+4) == 0x409 ? 8 : 0);
                if (score <= best) continue;
                string value = System.Text.Encoding.BigEndianUnicode.GetString(names.Slice(pos,length)).Trim();
                if (value.Length == 0) continue;
                found = value;
                best = score;
            }
            return found;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException) { return null; }
    }

    internal static ReadOnlyMemory<byte> SfntTable(ReadOnlyMemory<byte> data, ReadOnlySpan<byte> name, bool optional = false,int faceIndex = 0)
    {
        var bytes = data.Span;
        int directory = DirectoryOffset(bytes,faceIndex);
        int count = U16(bytes,directory+4);
        if (count > 256 || bytes.Length-directory < 12+count*16) throw Invalid();
        for (int i = 0; i < count; i++)
        {
            int at = directory+12+i*16;
            if (bytes.Slice(at, 4).SequenceEqual(name)) return data.Slice(I32(bytes, at+8), I32(bytes, at+12));
        }
        if (optional) return default;
        throw Invalid();
    }

    // A symbol cmap is indexed by the original PDF code. The text may have
    // been mapped to an unrelated Unicode scalar or expanded to a ligature.
    internal readonly record struct SimpleMap(ReadOnlyMemory<byte> Unicode,ReadOnlyMemory<byte> Symbol,
        ReadOnlyMemory<byte> Macintosh,ReadOnlyMemory<byte> Substitutions)
    {
        public bool IsEmpty => Unicode.IsEmpty && Symbol.IsEmpty && Macintosh.IsEmpty;

        internal int Lookup(int code,ReadOnlySpan<char> text)
        {
            if (!Unicode.IsEmpty && UnicodeGlyph(Unicode.Span,text) is > 0 and var id) return id;
            if (!Unicode.IsEmpty && text.Length is >= 2 and <= 8 && !char.IsSurrogate(text[0]) &&
                Ligature(Unicode.Span,Substitutions.Span,text) is > 0 and var combined) return combined;
            if ((uint)code > 255) return 0;
            if (!Symbol.IsEmpty)
            {
                int symbol = GlyphAt(Symbol.Span,0xf000+code);
                if (symbol == 0) symbol = GlyphAt(Symbol.Span,code);
                if (symbol != 0) return symbol;
            }
            return Macintosh.IsEmpty ? 0 : GlyphAt(Macintosh.Span,code);
        }
    }

    internal static ReadOnlyMemory<byte> UnicodeMap(ReadOnlyMemory<byte> table) => ReadSimpleMap(table).Unicode;

    internal static SimpleMap ReadSimpleMap(ReadOnlyMemory<byte> table,ReadOnlyMemory<byte> substitutions = default)
    {
        var cmap = table.Span;
        int n = U16(cmap,2);
        if (n > 256 || 4+8*n > cmap.Length) throw Invalid();
        ReadOnlyMemory<byte> unicode = default, symbol = default, mac = default;
        int best = 0;
        for (int i = 0; i < n; i++)
        {
            int at = 4+8*i;
            int platform = U16(cmap,at), encoding = U16(cmap,at+2);
            int offset = I32(cmap,at+4);
            if (offset < 4+8*n || offset > cmap.Length-6) continue;
            int format = U16(cmap,offset);
            if (format is not (0 or 4 or 6 or 12) || format == 12 && offset > cmap.Length-16) continue;
            int length = format == 12 ? I32(cmap,offset+4) : U16(cmap,offset+2);
            if (length > cmap.Length-offset || length < (format switch { 0 => 262, 6 => 10, _ => 16 })) continue;
            var part = table.Slice(offset,length);
            if (format == 6 && U16(part.Span,8) > (length-10)/2) continue;
            if (platform == 3 && encoding == 0) symbol = part;
            else if (platform == 1 && encoding == 0) mac = part;
            else if ((platform == 0 || platform == 3 && encoding is 1 or 10) &&
                (format == 12 || best == 0 || format == 4 && best != 12))
            {
                unicode = part;
                best = format;
            }
        }
        var result = new SimpleMap(unicode,symbol,mac,substitutions);
        return result.IsEmpty ? throw Invalid() : result;
    }

    private int Lookup(int code, ReadOnlySpan<char> text) =>
        cid ? codes.IsEmpty ? code : U16(codes.Span,code*2) : simple.Lookup(code,text);

    internal static int UnicodeGlyph(ReadOnlySpan<byte> map, ReadOnlySpan<char> text)
    {
        int scalar = text.Length == 1 ? text[0] :
            text.Length == 2 && char.IsSurrogatePair(text[0], text[1]) ? char.ConvertToUtf32(text[0], text[1]) : -1;
        if (scalar < 0 || scalar == 0xfffd) return 0;
        return GlyphAt(map,scalar);
    }

    private static int GlyphAt(ReadOnlySpan<byte> map,int scalar)
    {
        int format = U16(map,0);
        if (format == 0) return scalar <= 255 ? map[6+scalar] : 0;
        if (format == 6)
        {
            int index = scalar-U16(map,6);
            return (uint)index < U16(map,8) ? U16(map,10+2*index) : 0;
        }
        if (format == 12)
        {
            int lo = 0, hi = I32(map, 12);
            if ((uint)hi > (map.Length - 16) / 12) throw Invalid();
            while (lo < hi)
            {
                int m = (lo + hi) / 2, at = 16 + 12*m;
                int start = I32(map, at);
                if (scalar < start) hi = m;
                else if (scalar > I32(map, at+4)) lo = m + 1;
                else return I32(map, at+8) + scalar - start;
            }
            return 0;
        }

        int segments = U16(map, 6) / 2;
        if (16 + 8 * segments > map.Length) throw Invalid();
        int left = 0, right = segments;
        while (left < right)
        {
            int mid = (left + right) / 2;
            if (U16(map, 14 + 2*mid) < scalar) left = mid + 1;
            else right = mid;
        }
        if (left == segments) return 0;
        int p = 16 + 2 * (segments + left);
        int first = U16(map, p);
        if (scalar < first) return 0;
        int delta = S16(map, p + 2*segments);
        p += 4 * segments;
        int offset = U16(map, p);
        if (offset == 0) return (scalar + delta) & 65535;
        int id = U16(map, p + offset + 2*(scalar - first));
        return id == 0 ? 0 : (id + delta) & 65535;
    }

    public DocumentGlyph? Place(int code, ReadOnlySpan<char> text, PdfMatrix origin, double height, double size, double scale, int rgb) =>
        PlaceGlyph(0,code,text,origin,height,size,scale,rgb);

    internal DocumentGlyph? PlaceGlyph(int shaped,int code,ReadOnlySpan<char> text,PdfMatrix origin,
        double height,double size,double scale,int rgb,double advance=double.NaN)
    {
        if (!budget.Place()) return null;
        int id = 0;
        try
        {
            id = shaped > 0 ? shaped : Lookup(code, text);
            if (id <= 0 || id >= count) return null;
            if (!cache.TryGetValue(id, out var points))
            {
                var outline = budget.BeginOutline();
                ReadGlyph(id, PdfMatrix.Identity, outline, 0);
                cache[id] = points = outline.ToArray();
            }
            if (points.Length == 0) return null;
            double sy = size / units, sx = sy * scale;
            var t = new PdfMatrix(origin.A * sx, -origin.B * sx, origin.C * sy, -origin.D * sy, origin.E, height - origin.F);
            var glyph = new DocumentGlyph(points,t,rgb);
            if (budget.CaptureFonts && advance is >0 and <=10 && text.Length is >0 and <=32)
            {
                // Repeated letters share the source metadata as well as their outline.
                captured ??= [];
                if (!captured.TryGetValue(id,out var source) || source.Advance!=advance || !text.SequenceEqual(source.Text))
                    captured[id]=source=new(fontFile,id,text.ToString(),advance,units);
                glyph = glyph with { Source=source };
            }
            return glyph;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidDataException)
        {
            if (id > 0 && id < count) cache[id] = [];
            return null;
        }
    }

    private int Offset(int index) => wide ? I32(locations.Span, index * 4) : U16(locations.Span, index * 2) * 2;

    private void ReadGlyph(int id, PdfMatrix t, List<DocumentGlyph.Point> points, int depth)
    {
        if (id >= count || depth > 12 || --budget.Components < 0) throw Invalid();
        int offset = Offset(id), end = Offset(id+1);
        if (offset == end) return;
        var data = outlines.Span.Slice(offset, end - offset);
        int contours = S16(data, 0), pos = 10;
        if (contours < 0)
        {
            List<(int Child,PdfMatrix Matrix)>? components = gvar.IsEmpty ? null : [];
            int flags;
            do
            {
                flags = U16(data, pos);
                int child = U16(data, pos+2);
                pos += 4;
                // Components anchored to other points require a separate attachment pass.
                if ((flags & 2) == 0) throw Invalid();
                bool words = (flags & 1) != 0;
                double x = words ? S16(data, pos) : (sbyte)data.Slice(pos, 1)[0];
                double y = words ? S16(data, pos+2) : (sbyte)data.Slice(pos+1, 1)[0];
                pos += words ? 4 : 2;
                double a = 1, b = 0, c = 0, d = 1;
                if ((flags & 8) != 0)
                {
                    a = d = S16(data, pos) / 16384d;
                    pos += 2;
                }
                else if ((flags & 64) != 0)
                {
                    a = S16(data, pos) / 16384d;
                    d = S16(data, pos+2) / 16384d;
                    pos += 4;
                }
                else if ((flags & 128) != 0)
                {
                    a = S16(data, pos) / 16384d;
                    b = S16(data, pos+2) / 16384d;
                    c = S16(data, pos+4) / 16384d;
                    d = S16(data, pos+6) / 16384d;
                    pos += 8;
                }
                if ((flags & 2048) != 0) (x,y) = (a*x + c*y, b*x + d*y);
                var matrix = new PdfMatrix(a,b,c,d,x,y);
                if (components == null) ReadGlyph(child,t.Apply(matrix),points,depth+1);
                else if (components.Count >= 8192) throw Invalid();
                else components.Add((child,matrix));
            } while ((flags & 32) != 0);
            if (components != null)
            {
                var deltas = Variation(id,components.Count,default,default,default);
                for (int i = 0; i < components.Count; i++)
                {
                    var (child,matrix) = components[i];
                    if (deltas != null) matrix = matrix with { E = matrix.E+deltas[i].X, F = matrix.F+deltas[i].Y };
                    ReadGlyph(child,t.Apply(matrix),points,depth+1);
                }
            }
            return;
        }
        if (contours == 0) return;
        pos += contours*2;
        int n = U16(data, pos-2) + 1;
        if (n < contours || n + points.Count > 8192 || (budget.Points -= n) < 0) throw Invalid();
        pos += 2 + U16(data, pos);
        if (budget.Flags.Length<n)
        {
            int capacity=Math.Max(n,2*budget.Flags.Length);
            budget.Flags=new byte[capacity];
            budget.XPositions=new int[capacity];
        }
        var pointFlags=budget.Flags.AsSpan(0,n);
        for (int i = 0; i < n;)
        {
            byte flag = data.Slice(pos++, 1)[0];
            int repeat = (flag & 8) != 0 ? data.Slice(pos++, 1)[0] + 1 : 1;
            pointFlags.Slice(i, repeat).Fill(flag);
            i += repeat;
        }
        var xs = gvar.IsEmpty ? budget.XPositions : new int[n];
        int xPos = 0, yPos = 0;
        for (int i = 0; i < n; i++) xs[i] = xPos += Delta(data, ref pos, pointFlags[i], 2);
        int[]? ys = null;
        (double X,double Y)[]? shifts = null;
        if (!gvar.IsEmpty)
        {
            ys = new int[n];
            for (int i = 0; i < n; i++) ys[i] = yPos += Delta(data,ref pos,pointFlags[i],4);
            shifts = Variation(id,n,xs,ys,data.Slice(10,contours*2));
        }
        int contour = 0;
        for (int i = 0; i < n; i++)
        {
            if (ys == null) yPos += Delta(data, ref pos, pointFlags[i], 4);
            else yPos = ys[i];
            int last = U16(data, 10 + contour*2);
            if (last < i) throw Invalid();
            double x = xs[i] + (shifts?[i].X ?? 0), y = yPos + (shifts?[i].Y ?? 0);
            points.Add(new(t.A*x + t.C*y + t.E, t.B*x + t.D*y + t.F, (pointFlags[i] & 1) != 0, i == last));
            if (i == last) contour++;
        }
        if (contour != contours) throw Invalid();
    }

    private static int Delta(ReadOnlySpan<byte> data, ref int pos, byte flags, int mask)
    {
        bool positive = (flags & (mask << 3)) != 0;
        if ((flags & mask) != 0)
        {
            int value = data.Slice(pos++, 1)[0];
            return positive ? value : -value;
        }
        if (positive) return 0;
        pos += 2;
        return S16(data, pos-2);
    }
}
