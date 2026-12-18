using System.Buffers.Binary;
using Dnet.Docling;

namespace Dnet.Pdf;

public sealed partial class PdfDocument
{
    // One CID per glyph and Unicode sequence keeps Unicode extraction unambiguous when two characters share a glyph.
    private sealed class EmbeddedFace
    {
        private readonly byte[] data;
        private readonly PdfTrueType font;
        private readonly Dictionary<(int Glyph,string Text,double Width),int> codes = [];
        private readonly List<int> glyphs = [0];
        private readonly string name;
        private readonly List<double>? sourceWidths;

        private static int U(ReadOnlySpan<byte> bytes,int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);

        internal EmbeddedFace(ReadOnlySpan<byte> input,bool recovered=false)
        {
            if (input.Length is <12 or >8388608 || (BinaryPrimitives.ReadUInt32BigEndian(input)!=0x00010000 &&
                !(recovered && input.StartsWith("true"u8))))
                throw new InvalidDataException("Expected a single TrueType font.");
            data = input.ToArray();
            // Source subsets can omit cmap. Their glyph IDs and widths come directly from the page.
            font = new PdfTrueType(data,recovered,default,new PdfTrueType.Budget());
            if (recovered)
            {
                if (PdfTrueType.SfntTable(data,"hhea"u8).Length<8 || PdfTrueType.SfntTable(data,"head"u8).Length<44)
                    throw Invalid();
                sourceWidths=[0];
            }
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
                if (!value.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' || recovered && c=='+')) continue;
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
                hex.Append(Code(font.FieldId(rune.Value),rune.ToString()));
            }
            return hex.ToString();
        }

        // Match the rounded PDF widths used by Finish for an unshaped CID text run.
        internal double EncodedWidth(string text)
        {
            double total=0;
            foreach (var rune in text.EnumerateRunes())
            {
                int glyph=font.FieldId(rune.Value);
                if (glyph==0) throw new NotSupportedException("Missing glyph.");
                total+=Math.Round(1000*font.FieldAdvance(glyph,double.NaN));
            }
            return total/1000;
        }

        internal string Code(int glyph,string text,double width=0)
        {
            if (glyph==0 || text.Length is 0 or >32) throw new NotSupportedException("Missing glyph or invalid cluster.");
            if (!codes.TryGetValue((glyph,text,width),out int code))
            {
                if (glyphs.Count>=65536) throw new NotSupportedException("CID limit.");
                codes.Add((glyph,text,width),code=glyphs.Count);
                glyphs.Add(glyph);
                sourceWidths?.Add(width);
            }
            return code.ToString("X4",CultureInfo.InvariantCulture);
        }

        internal bool Covers(string cluster)
        {
            foreach (var rune in cluster.EnumerateRunes())
                if (rune==Rune.ReplacementChar || Rune.IsControl(rune) || font.FieldId(rune.Value)==0) return false;
            return true;
        }

        internal IPdfOutlines Outlines => font;

        internal List<PdfText.FieldGlyph> ShapeRun(string text,bool comb=false) => ShapeWith(text,font,comb);

        internal static List<PdfText.FieldGlyph> ShapeWith(string text,IPdfOutlines outlines,bool comb=false)
        {
            var glyphs=PdfText.ShapeLine(text,comb,outlines,_=>double.NaN);
            var result=new List<PdfText.FieldGlyph>(glyphs.Count);
            foreach (var glyph in glyphs)
            {
                if (glyph.Id==0 || !double.IsFinite(glyph.Advance)) throw new NotSupportedException("Missing glyph.");
                var font=glyph.Face ?? throw Invalid();
                int first=glyph.Code>0xffff ? 2 : glyph.Components;
                result.Add(glyph with { Text=glyph.Text[..first] });
                int previous=0;
                double dx=0,dy=0;
                foreach (var mark in glyph.Text.AsSpan(first).EnumerateRunes())
                {
                    int id=font.FieldId(mark.Value);
                    if (id==0 || Rune.GetUnicodeCategory(mark)!=UnicodeCategory.NonSpacingMark)
                        throw new NotSupportedException("Unsupported glyph cluster.");
                    (dx,dy)=PdfText.PlaceMark(glyph,previous,id,dx,dy);
                    result.Add(new(mark.ToString(),mark.Value,font,id,0,OffsetX:glyph.OffsetX+dx-glyph.Advance,
                        OffsetY:glyph.OffsetY+dy));
                    previous=id;
                }
            }
            return result;
        }

        internal List<PdfText.FieldGlyph> Shape(string text)
        {
            var glyphs=PdfText.ShapeLine(text,false,font,_=>double.NaN);
            if (glyphs.Any(g=>g.Id==0 || !double.IsFinite(g.Advance) ||
                g.Text.Length!=(g.Code>0xffff ? 2 : g.Components)))
                throw new NotSupportedException("Missing glyph, mark or unsupported cluster.");
            return glyphs;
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
                widths.Add(N(sourceWidths==null ? Math.Round(1000*font.FieldAdvance(glyphs[i],double.NaN)) : 1000*sourceWidths[i]));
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
                foreach (var (key,cid) in batch)
                {
                    var unicode = Encoding.BigEndianUnicode.GetBytes(key.Text);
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
