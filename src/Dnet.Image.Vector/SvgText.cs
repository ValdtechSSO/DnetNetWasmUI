using System.Text;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Affine = Dnet.Image.Scene.SceneTransform;

namespace Dnet.Image.Vector;

public sealed partial class SvgDocument
{
    private sealed partial class Compiler
    {
        private readonly record struct Fragment(string Text, string Family, TextStyle Style, TextLine Line,
            double X, double Y, bool Visible);

        // A new absolute x or y starts a separate anchored text chunk. Keep character
        // data after a child in the parent's style, including nested tspan elements.
        private void Text(SceneRecorder target, Node root, Style style, Affine m)
        {
            double scale = Math.Clamp(Math.Sqrt(m.A * m.A + m.B * m.B), .125, 16);
            double x = 0, y = 0, origin = 0;
            int length = 0;
            bool pendingSpace = false, started = false, rtl = false;
            string anchor = style.Anchor;
            var parts = new List<Fragment>();

            void Flush()
            {
                if (parts.Count == 0) return;
                double advance = x - origin;
                double shift = anchor switch
                {
                    "start" => 0, "middle" => advance / 2, "end" => advance,
                    _ => throw new NotSupportedException("Text anchor.")
                };
                foreach (var part in parts)
                {
                    if (!part.Visible) continue;
                    target.Save();
                    target.Translate(part.X - shift, part.Y - part.Line.Baseline / scale);
                    target.Scale(1 / scale, 1 / scale);
                    target.DrawText(part.Text, 0, part.Line.Baseline, part.Style.FontSize, part.Style.Colour,
                        part.Style.Font, part.Family, part.Line.Direction);
                    target.Restore();
                }
                parts.Clear();
            }

            void Add(string raw, Style s, double opacity)
            {
                if (raw.Length == 0) return;
                length += raw.Length;
                if (length > 8192) throw new InvalidDataException("Text exceeds the layout limits.");
                var normalized = new StringBuilder();
                foreach (char c in raw)
                {
                    if (c is ' ' or '\n' or '\t' or '\r') { pendingSpace = started; continue; }
                    if (pendingSpace) normalized.Append(' ');
                    normalized.Append(c);
                    started = true;
                    pendingSpace = false;
                }
                if (normalized.Length == 0) return;
                if (s.Stroke != "none") throw new NotSupportedException("Text strokes are unsupported.");
                float size = (float)(s.Size * scale);
                if (size > 1024 || !(size > 0)) throw new InvalidDataException("Invalid SVG font size.");
                string family = s.Font.Split(',')[0].Trim(' ', '\'', '"');
                var font = doc.fonts.TryGetValue(family, out var face) ? face : FontFace.Default;
                var colour = Colour(s.Fill == "currentColor" ? s.Colour : s.Fill);
                var ink = new TextStyle(size, Fade(colour ?? default, s.FillAlpha * opacity)) { Font = font, OpenTypeKerning = true };
                var direction = s.Direction switch
                {
                    "ltr" => TextDirection.LeftToRight, "rtl" => TextDirection.RightToLeft, "auto" => TextDirection.Auto,
                    _ => throw new NotSupportedException("Text direction.")
                };
                string text = normalized.ToString();
                var layout = Paragraph.Layout(text, 1048576, ink,
                    new ParagraphOptions { Direction = direction, Wrap = TextWrap.None, MaxLines = 1 });
                var line = layout.Lines[0];
                Reserve(checked((int)Math.Ceiling(line.Width + size)), layout.Height);
                if (parts.Count == 0) rtl = line.Direction == TextDirection.RightToLeft;
                if (rtl) x -= line.Width / scale;
                parts.Add(new(text, family, ink, line, x, y, colour != null && s.Visibility != "hidden"));
                if (!rtl) x += line.Width / scale;
            }

            void Walk(Node n, Style s, double opacity)
            {
                if (n.Get("display") == "none") return;
                if (n != root && (++visits > 20000 || n.A.ContainsKey("transform")))
                    throw new InvalidDataException("Excessive or transformed text spans.");
                if (n == root || n.A.ContainsKey("x") || n.A.ContainsKey("y"))
                {
                    Flush();
                    x = n.Value("x", x);
                    y = n.Value("y", y);
                    anchor = s.Anchor;
                    origin = x + n.Value("dx");
                }
                x += n.Value("dx");
                y += n.Value("dy");
                Add(n.Text, s, opacity);
                foreach (var child in n.Children)
                {
                    Walk(child, s.Child(child), opacity * Alpha(child, "opacity"));
                    Add(child.Tail, s, opacity);
                }
            }

            Walk(root, style, 1);
            Flush();
        }
    }
}
