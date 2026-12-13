using System.Buffers.Binary;

namespace Dnet.Docling;

// UTF-8 literals keep font payloads in the AOT data section without a UTF-16 copy.
internal static class FontData
{
    internal static byte[] Decode(ReadOnlySpan<byte> encoded)
    {
        var bytes = new byte[encoded.Length/4*3-(encoded.EndsWith("=="u8) ? 2 : encoded[^1] == '=' ? 1 : 0)];
        if (System.Buffers.Text.Base64.DecodeFromUtf8(encoded,bytes,out _,out int count) !=
            System.Buffers.OperationStatus.Done || count != bytes.Length) throw new InvalidDataException();
        return bytes;
    }
}

// Use the same scan converter as embedded outlines. A per-render cache shares
// contours across words, and no intermediate text bitmap needs resampling.
internal sealed class FallbackText
{
    private readonly PdfTrueType face = new(FallbackFace.Data,false,default,new());
    private readonly ReadOnlyMemory<byte> map = PdfTrueType.UnicodeMap(PdfTrueType.SfntTable(FallbackFace.Data,"cmap"u8));
    private readonly ReadOnlyMemory<byte> metrics = PdfTrueType.SfntTable(FallbackFace.Data,"hmtx"u8);
    private readonly int units = BinaryPrimitives.ReadUInt16BigEndian(PdfTrueType.SfntTable(FallbackFace.Data,"head"u8).Span[18..]);
    private readonly int count = BinaryPrimitives.ReadUInt16BigEndian(PdfTrueType.SfntTable(FallbackFace.Data,"hhea"u8).Span[34..]);

    private readonly IPdfOutlines?[] standard = new IPdfOutlines?[14];

    private IPdfOutlines? StandardFace(string family,bool bold,bool italic)
    {
        int style = (bold ? 1 : 0) | (italic ? 2 : 0);
        int index = family switch
        {
            "courier" => style, "times" => 4+style, "helvetica" => 8+style,
            "symbol" => 12, "zapfdingbats" => 13, _ => -1
        };
        if (index < 0) return null;
        if (standard[index] != null) return standard[index];
        byte[] bytes = index switch
        {
            0 => FoxitFixed.Data, 1 => FoxitFixedBold.Data,
            2 => FoxitFixedItalic.Data, 3 => FoxitFixedBoldItalic.Data,
            4 => FoxitSerif.Data, 5 => FoxitSerifBold.Data,
            6 => FoxitSerifItalic.Data, 7 => FoxitSerifBoldItalic.Data,
            8 => LiberationSansRegular.Data, 9 => LiberationSansBold.Data,
            10 => LiberationSansItalic.Data, 11 => LiberationSansBoldItalic.Data,
            12 => FoxitSymbol.Data, _ => FoxitDingbats.Data
        };
        return standard[index] = index is >= 8 and <= 11
            ? new PdfTrueType(bytes,false,default,new())
            : new PdfCff(bytes,false,new(),family,null);
    }

    private double Width(ReadOnlySpan<char> code)
    {
        int id = Math.Min(PdfTrueType.UnicodeGlyph(map.Span,code),count-1);
        return (double)BinaryPrimitives.ReadUInt16BigEndian(metrics.Span[(4*id)..])/units;
    }

    internal void Draw(OutlineRaster raster,string text,DocumentTextTransform cell,DocumentTextStyle? style)
    {
        var (a,b,c,d,e,f) = cell;
        if (a*d == b*c || !double.IsFinite(a+b+c+d+e+f)) return;
        var (family,bold,italic) = PdfMetrics.Face(style?.Font ?? "");
        var selected = StandardFace(family,bold,italic);
        ushort[]? codes = family switch
        {
            "symbol" => PdfMetrics.SymbolCodes, "zapfdingbats" => PdfMetrics.ZapfDingbatsCodes, _ => null
        };
        ushort[]? widths = family switch
        {
            "symbol" => PdfMetrics.Symbol, "zapfdingbats" => PdfMetrics.ZapfDingbats,
            "times" => bold ? italic ? PdfMetrics.TimesBoldItalic : PdfMetrics.TimesBold
                : italic ? PdfMetrics.TimesItalic : PdfMetrics.TimesRoman,
            "helvetica" => bold ? PdfMetrics.HelveticaBold : PdfMetrics.Helvetica, _ => null
        };
        int ByteAt(int i) => codes == null ? text[i] : Array.IndexOf(codes,(ushort)text[i]);
        int Length(int i) => char.IsSurrogatePair(text,i) ? 2 : 1;
        double Advance(int i)
        {
            if (family == "courier") return .6;
            int id = ByteAt(i);
            return widths != null && (uint)id < widths.Length && widths[id] != 0
                ? widths[id]*.001 : Width(text.AsSpan(i,Length(i)));
        }
        double total = 0;
        for (int i = 0; i < text.Length; i += Length(i)) total += Advance(i);
        if (total <= 0) return;
        // Cell top is 0.85 em above the original baseline. The axes already
        // include horizontal scaling, text rise, rotation and the page crop.
        double x = a/total, y = b/total, shear = italic ? .2 : 0;
        var basis = new PdfMatrix(x,-y,x*shear-c,d-y*shear,e+.85*c,-f-.85*d);
        var upright = new PdfMatrix(x,-y,-c,d,e+.85*c,-f-.85*d);
        double cursor = 0;
        for (int i = 0; i < text.Length; i += Length(i))
        {
            var code = text.AsSpan(i,Length(i));
            double advance = Advance(i);
            if (!char.IsWhiteSpace(code[0]))
            {
                if (selected?.Place(ByteAt(i),codes == null ? code : default,upright.Shift(cursor,0),0,1,1,style?.Rgb ?? 0) is { } mono)
                {
                    raster.Draw(mono);
                    cursor += advance;
                    continue;
                }
                double offset = cursor+(advance-Width(code))/2;
                for (int j = 0; j < (bold ? 2 : 1); j++)
                {
                    var origin = basis.Shift(offset+.025*j,0);
                    var glyph = face.Place(0,code,origin,0,1,1,style?.Rgb ?? 0)
                        ?? face.Place(0,"?",origin,0,1,1,style?.Rgb ?? 0);
                    if (glyph is { } placed) raster.Draw(placed);
                }
            }
            cursor += advance;
        }
    }
}
