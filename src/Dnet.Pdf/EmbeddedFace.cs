using System.Buffers.Binary;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    // One CID per scalar keeps Unicode extraction unambiguous when two characters share a glyph.
    private sealed class EmbeddedFace
    {
        private readonly byte[] data;
        private readonly PdfTrueType font;
        private readonly Dictionary<int,int> codes = [];
        private readonly List<int> glyphs = [0];
        private readonly string name;

        private static int U(ReadOnlySpan<byte> bytes,int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);

        internal EmbeddedFace(ReadOnlySpan<byte> input)
        {
            if (input.Length is <12 or >8388608 || BinaryPrimitives.ReadUInt32BigEndian(input)!=0x00010000)
                throw new InvalidDataException("Expected a single TrueType font.");
            data = input.ToArray();
            font = new PdfTrueType(data,false,default,new PdfTrueType.Budget());
            var os = PdfTrueType.SfntTable(data,"OS/2"u8).Span;
            if ((U(os,8)&0x202)!=0 || !PdfTrueType.SfntTable(data,"fvar"u8,true).IsEmpty)
                throw new NotSupportedException("Restricted, bitmap-only or variable font.");
            var names = PdfTrueType.SfntTable(data,"name"u8).Span;
            for (int i=0;i<Math.Min(1024,U(names,2));i++)
            {
                int at=6+12*i;
                if (U(names,at+6)!=6 || U(names,at) is not (0 or 3)) continue;
                int length=U(names,at+8);
                if (length is 0 or >126 || length%2!=0) continue;
                var value=Encoding.BigEndianUnicode.GetString(names.Slice(U(names,4)+U(names,at+10),length));
                if (!value.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) continue;
                name="/"+value;
                return;
            }
            throw new InvalidDataException("Expected a PostScript name.");
        }

        internal string Encode(string text)
        {
            if (text.Length>16383) throw Invalid();
            var hex = new StringBuilder(text.Length*4);
            foreach (var rune in text.EnumerateRunes())
            {
                if (Rune.IsControl(rune) || rune==Rune.ReplacementChar) throw Invalid();
                if (!codes.TryGetValue(rune.Value,out int code))
                {
                    int glyph=font.FieldId(rune.Value);
                    if (glyph==0 || glyphs.Count>=65536) throw new NotSupportedException("Missing glyph or CID limit.");
                    codes.Add(rune.Value,code=glyphs.Count);
                    glyphs.Add(glyph);
                }
                hex.Append(code.ToString("X4",CultureInfo.InvariantCulture));
            }
            return hex.ToString();
        }

        internal void Finish(PdfDocument doc,Dict target)
        {
            var head = PdfTrueType.SfntTable(data,"head"u8).Span;
            var hhea = PdfTrueType.SfntTable(data,"hhea"u8).Span;
            double scale = 1000d/U(head,18);
            string Metric(ReadOnlySpan<byte> table,int at) => N(Math.Round((short)U(table,at)*scale));
            var descriptor = doc.Add(new Dict
            {
                ["/Type"]="/FontDescriptor", ["/FontName"]=name, ["/Flags"]="4", ["/ItalicAngle"]="0",
                ["/FontBBox"]=new List<object>{Metric(head,36),Metric(head,38),Metric(head,40),Metric(head,42)},
                ["/Ascent"]=Metric(hhea,4), ["/Descent"]=Metric(hhea,6), ["/CapHeight"]=Metric(hhea,4),
                ["/StemV"]="80", ["/FontFile2"]=doc.StreamObject(new Dict{["/Length1"]=I(data.Length)},data)
            });
            var mapping = new byte[2*glyphs.Count];
            var widths = new List<object>();
            for (int i=1;i<glyphs.Count;i++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(mapping.AsSpan(2*i),(ushort)glyphs[i]);
                widths.Add(N(Math.Round(1000*font.FieldAdvance(glyphs[i],double.NaN))));
            }
            var child = doc.Add(new Dict
            {
                ["/Type"]="/Font", ["/Subtype"]="/CIDFontType2", ["/BaseFont"]=name,
                ["/CIDSystemInfo"]=new Dict{["/Registry"]="(Adobe",["/Ordering"]="(Identity",["/Supplement"]="0"},
                ["/CIDToGIDMap"]=doc.StreamObject(new Dict(),mapping), ["/FontDescriptor"]=descriptor,
                ["/W"]=new List<object>{"1",widths}
            });
            var cmap = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"+
                "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"+
                "/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
            foreach (var batch in codes.Chunk(100))
            {
                cmap.Append(I(batch.Length)).Append(" beginbfchar\n");
                foreach (var (scalar,cid) in batch)
                {
                    var unicode = Encoding.BigEndianUnicode.GetBytes(char.ConvertFromUtf32(scalar));
                    cmap.Append(CultureInfo.InvariantCulture,$"<{cid:X4}> <{Convert.ToHexString(unicode)}>\n");
                }
                cmap.Append("endbfchar\n");
            }
            cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
            target["/Type"]="/Font";
            target["/Subtype"]="/Type0";
            target["/BaseFont"]=name;
            target["/Encoding"]="/Identity-H";
            target["/DescendantFonts"]=new List<object>{child};
            target["/ToUnicode"]=doc.StreamObject(new Dict(),Encoding.ASCII.GetBytes(cmap.ToString()));
        }
    }
}
