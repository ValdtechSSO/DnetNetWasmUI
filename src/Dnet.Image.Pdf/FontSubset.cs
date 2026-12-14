using System.IO.Compression;
using System.Text;
using Dnet.Image.Scene;
using Dnet.Image.Typography;

namespace Dnet.Image.Pdf;

public sealed partial class PdfDocument
{
    private sealed partial class Writer
    {
        // Type 3 glyph procedures contain only the outlines actually used. Codes are mapped
        // separately to Unicode so equal glyphs for different characters remain distinguishable.
        private sealed class Subset(FontFace face)
        {
            internal readonly FontFace Face = face;
            internal readonly List<(string Text, int Glyph)> Characters = [];
            internal int Id;
        }

        private readonly Dictionary<(FontFace, int, string), (Subset Font, int Code)> codes = [];

        public void PrepareFonts(List<Sheet> sheets)
        {
            var active = new Dictionary<FontFace, Subset>();
            var subsets = new List<Subset>();
            foreach (var sheet in sheets)
            {
                if (sheet.Scene == null) continue;
                foreach (var command in sheet.Scene.Commands)
                {
                    if (command.Label is not { } label) continue;
                    foreach (var p in label.Layout.Positions)
                    {
                        if (codes.ContainsKey((p.Face, p.Id, p.Unicode))) continue;
                        if (!active.TryGetValue(p.Face, out var font) || font.Characters.Count == 255)
                        {
                            font = new Subset(p.Face);
                            active[p.Face] = font;
                            subsets.Add(font);
                        }
                        font.Characters.Add((p.Unicode, p.Id));
                        codes[(p.Face, p.Id, p.Unicode)] = (font, font.Characters.Count);
                    }
                }
            }
            foreach (var font in subsets) font.Id = WriteFont(font);
        }

        private void WriteText(StringBuilder stream, Resources resources, SceneLabel label)
        {
            var positions = label.Layout.Positions;
            // Visual order may differ from the source string. Retain the logical label
            // for assistive readers and extraction, in addition to the per-code CMap.
            bool logical = false;
            int expected = 0;
            foreach (var p in positions)
            {
                if (p.Start != expected || p.Sequence != null) logical = true;
                expected += p.Length;
            }
            logical |= expected != label.Text.Length;
            if (logical)
                stream.Append("/Span << /ActualText <FEFF")
                    .Append(Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(label.Text))).Append("> >> BDC\n");
            stream.Append("BT\n");
            int start = 0;
            while (start < positions.Length)
            {
                var first = positions[start];
                var font = codes[(first.Face, first.Id, first.Unicode)].Font;
                resources.Fonts.Add(font.Id);
                double size = first.Style.FontSize;
                stream.Append($"/F{font.Id} {Number(size)} Tf\n1 0 0 -1 {Number(first.X)} {Number(first.Y)} Tm\n[<");
                double pen = first.X;
                while (start < positions.Length)
                {
                    var p = positions[start];
                    var (subset, code) = codes[(p.Face, p.Id, p.Unicode)];
                    if (subset != font || p.Y != first.Y || p.Style.FontSize != size) break;
                    double gap = (pen - p.X) * 1000 / size;
                    if (Math.Abs(gap) > .001) stream.Append('>').Append(Number(gap)).Append('<');
                    stream.Append(code.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
                    pen = p.X + p.Face.Advance(p.Id) * size / (p.Face.Ascender - p.Face.Descender);
                    start++;
                }
                stream.Append(">] TJ\n");
            }
            stream.Append("ET\n");
            if (logical) stream.Append("EMC\n");
        }

        private int WriteFont(Subset font)
        {
            var enc = new StringBuilder();
            var widths = new StringBuilder();
            var procedures = new StringBuilder();
            var cmap = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n" +
                "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n" +
                "/CMapName /DnetUnicode def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n");
            double factor = 1000d / (font.Face.Ascender - font.Face.Descender);
            double left = 0, bottom = 0, right = 0, top = 0;
            int count = font.Characters.Count;
            for (int i = 0; i < count; i++)
            {
                var (text, glyph) = font.Characters[i];
                string name = text == " " ? "space" : "g" + (i + 1);
                var shape = font.Face.SubsetOutline(glyph);
                double width = font.Face.Advance(glyph) * factor;
                string program = GlyphProgram(shape, factor, width, ref left, ref bottom, ref right, ref top);
                int id = GlyphStream(program);
                widths.Append(Number(width)).Append(' ');
                procedures.Append($"/{name} {id} 0 R ");
                enc.Append('/').Append(name).Append(' ');
                if (i % 100 == 0) cmap.Append($"{Math.Min(100, count-i)} beginbfchar\n");
                string unicode = Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text));
                cmap.Append($"<{i+1:X2}> <{unicode}>\n");
                if (i % 100 == 99 || i == count - 1) cmap.Append("endbfchar\n");
            }
            cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
            int unicodeMap = Data("", Encoding.ASCII.GetBytes(cmap.ToString()));
            return Dictionary($"/Type /Font /Subtype /Type3 /FontBBox [{Number(left)} {Number(bottom)} {Number(right)} {Number(top)}] " +
                $"/FontMatrix [0.001 0 0 0.001 0 0] /FirstChar 1 /LastChar {count} /Widths [{widths}] " +
                $"/Encoding << /Type /Encoding /Differences [1 {enc}] >> /CharProcs << {procedures}>> " +
                $"/Resources << >> /ToUnicode {unicodeMap} 0 R");
        }

        private int GlyphStream(string program)
        {
            var bytes = Encoding.ASCII.GetBytes(program);
            if (bytes.Length < 128) return Data("", bytes);
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(bytes);
            return Data("/Filter /FlateDecode ", compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        }

        private readonly record struct Point(double X, double Y)
        {
            internal Point Towards(Point p, double t) => new(X + (p.X-X)*t, Y + (p.Y-Y)*t);
            internal string Coordinates => $"{Number(X)} {Number(Y)}";
        }

        // TrueType quadratic segments become exact cubic PDF curves, including implied on-curve points.
        private static string GlyphProgram(TrueType.Outline outline, double scale, double width,
            ref double left, ref double bottom, ref double right, ref double top)
        {
            Point At(int index)
            {
                var (x, y) = outline.Coordinate(index);
                if (x is < -65536 or > 65536 || y is < -65536 or > 65536)
                    throw new InvalidDataException("Glyph exceeds coordinate limits.");
                return new(x * scale, y * scale);
            }
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            for (int i = 0; i < outline.OnCurve.Count; i++)
            {
                var p = At(i);
                x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y);
                x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y);
            }
            left = Math.Min(left, x0); bottom = Math.Min(bottom, y0);
            right = Math.Max(right, x1); top = Math.Max(top, y1);
            var program = new StringBuilder($"{Number(width)} 0 {Number(x0)} {Number(y0)} {Number(x1)} {Number(y1)} d1\n");
            int start = 0;
            foreach (int end in outline.Ends)
            {
                int i = start, last = end;
                var first = outline.OnCurve[start] ? At(i++) : outline.OnCurve[end] ? At(last--) : At(end).Towards(At(start), .5);
                var current = first;
                program.Append(first.Coordinates).Append(" m\n");
                while (i <= last)
                {
                    var p = At(i);
                    if (outline.OnCurve[i++])
                    {
                        program.Append(p.Coordinates).Append(" l\n");
                        current = p;
                    }
                    else
                    {
                        var next = i > last ? first : outline.OnCurve[i] ? At(i++) : p.Towards(At(i), .5);
                        var a = current.Towards(p, 2d / 3);
                        var b = next.Towards(p, 2d / 3);
                        program.Append($"{a.Coordinates} {b.Coordinates} {next.Coordinates} c\n");
                        current = next;
                    }
                }
                program.Append("h\n");
                start = end + 1;
            }
            if (start != 0) program.Append("f\n");
            return program.ToString();
        }
    }
}
