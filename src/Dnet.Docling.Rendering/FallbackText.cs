using System.Buffers.Binary;

namespace Dnet.Docling;

// Use the same scan converter as embedded outlines. A per-render cache shares
// contours across words, and no intermediate text bitmap needs resampling.
internal sealed class FallbackText
{
    private readonly PdfTrueType face = new(FallbackFace.Data,false,default,new());
    private readonly ReadOnlyMemory<byte> map = PdfTrueType.UnicodeMap(PdfTrueType.SfntTable(FallbackFace.Data,"cmap"u8));
    private readonly ReadOnlyMemory<byte> metrics = PdfTrueType.SfntTable(FallbackFace.Data,"hmtx"u8);
    private readonly int units = BinaryPrimitives.ReadUInt16BigEndian(PdfTrueType.SfntTable(FallbackFace.Data,"head"u8).Span[18..]);
    private readonly int count = BinaryPrimitives.ReadUInt16BigEndian(PdfTrueType.SfntTable(FallbackFace.Data,"hhea"u8).Span[34..]);

    private readonly PdfCff?[] fixedFaces = new PdfCff?[4];

    private PdfCff FixedFace(bool bold,bool italic)
    {
        int index = (bold ? 1 : 0) | (italic ? 2 : 0);
        return fixedFaces[index] ??= new PdfCff(index switch
        {
            0 => FoxitFixed.Data,
            1 => FoxitFixedBold.Data,
            2 => FoxitFixedItalic.Data,
            _ => FoxitFixedBoldItalic.Data
        },false,new(),"Courier",null);
    }

    private double Width(ReadOnlySpan<char> code)
    {
        int id = Math.Min(PdfTrueType.UnicodeGlyph(map.Span,code),count-1);
        return (double)BinaryPrimitives.ReadUInt16BigEndian(metrics.Span[(4*id)..])/units;
    }

    internal void Draw(OutlineRaster raster,string text,DocumentTextTransform cell,DocumentTextStyle? style,bool enhance)
    {
        var (a,b,c,d,e,f) = cell;
        if (a*d == b*c || !double.IsFinite(a+b+c+d+e+f)) return;
        var (family,bold,italic) = PdfMetrics.Face(style?.Font ?? "");
        var fixedFace = family == "courier" ? FixedFace(bold,italic) : null;
        int Length(int i) => char.IsSurrogatePair(text,i) ? 2 : 1;
        double Advance(int i) => family == "courier" ? .6 : Width(text.AsSpan(i,Length(i)));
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
                if (fixedFace?.Place(0,code,upright.Shift(cursor,0),0,1,1,style?.Rgb ?? 0) is { } mono)
                {
                    raster.Draw(mono,enhance);
                    cursor += advance;
                    continue;
                }
                double offset = cursor+(advance-Width(code))/2;
                for (int j = 0; j < (bold ? 2 : 1); j++)
                {
                    var origin = basis.Shift(offset+.025*j,0);
                    var glyph = face.Place(0,code,origin,0,1,1,style?.Rgb ?? 0)
                        ?? face.Place(0,"?",origin,0,1,1,style?.Rgb ?? 0);
                    if (glyph is { } placed) raster.Draw(placed,enhance);
                }
            }
            cursor += advance;
        }
    }
}
