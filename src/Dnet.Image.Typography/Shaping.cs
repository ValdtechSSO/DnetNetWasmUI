using System.Globalization;
using System.Text;

namespace Dnet.Image.Typography;

public static partial class Paragraph
{
    private sealed partial class Composer
    {
        private static int Script(int c) => c switch
        {
            >= 0x590 and <= 0x5FF or >= 0xFB1D and <= 0xFB4F => TrueType.Hebrew,
            >= 0x600 and <= 0x6FF or >= 0x750 and <= 0x77F or >= 0x870 and <= 0x8FF or
                >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF => TrueType.Arabic,
            <= 0x024F or >= 0x1E00 and <= 0x1EFF => TrueType.Latin,
            _ => TrueType.Default
        };

        // Joining capability in logical order. Transparent marks do not break a connection.
        private const byte Before = 1, After = 2, Both = 3, Transparent = 4;
        private static byte Joining(int c) => c switch
        {
            0x200D or 0x640 => Both,
            0x621 or 0x674 or 0x6DD or 0x8AD => 0,
            >= 0x622 and <= 0x625 or 0x627 or 0x629 or >= 0x62F and <= 0x632 or 0x648 or
                0x671 or 0x672 or 0x673 or 0x675 or 0x676 or 0x677 or >= 0x688 and <= 0x699 or
                0x6C0 or >= 0x6C3 and <= 0x6CB or 0x6CD or 0x6CF or 0x6D2 or 0x6D3 or 0x6D5 or
                0x6EE or 0x6EF or 0x759 or 0x75A or 0x75B or 0x76B or 0x76C or 0x771 or
                0x776 or 0x777 or 0x778 or 0x779 or 0x8AA or 0x8AB or 0x8AC or 0x8AE => Before,
            _ when Script(c) != TrueType.Arabic => 0,
            _ when Rune.GetUnicodeCategory(new Rune(c)) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark => Transparent,
            _ when Rune.IsLetter(new Rune(c)) => Both,
            _ => 0
        };

        private int Form(Glyph glyph)
        {
            byte type = Joining(glyph.Scalar);
            if (type is 0 or Transparent || glyph.Scalar == 0x640) return 0;
            int left = glyph.Start - 1, right = glyph.Start + glyph.Length;
            while (left >= 0 && Joining(text[left]) == Transparent) left--;
            while (right < text.Length && Joining(text[right]) == Transparent) right++;
            bool before = (type & Before) != 0 && left >= 0 && (Joining(text[left]) & After) != 0;
            bool after = (type & After) != 0 && right < text.Length && (Joining(text[right]) & Before) != 0;
            return before ? after ? TrueType.Medial : TrueType.Final : after ? TrueType.Initial : TrueType.Isolated;
        }

        private static Glyph Replace(Glyph g, int id) => g.Id == id ? g : g with
        {
            Id = id, Advance = g.Face.Advance(id) * g.Face.Scale(g.Style.FontSize)
        };

        private void Shape()
        {
            bool supplied = false;
            for (int i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var g = glyphs[e.First];
                if (g.Start < 0) continue;
                if ((e.Level & 1) != 0 && Mirror(g.Scalar) != g.Scalar)
                {
                    int mirror = g.Face.Lookup(Mirror(g.Scalar));
                    if (mirror != 0) g = Replace(g, mirror);
                }
                if (g.Face.OpenType is { } font && g.Id != 0)
                {
                    supplied = true;
                    int script = Script(g.Scalar);
                    g = Replace(g, font.Substitute(script, TrueType.Composition, g.Id));
                    int form = script == TrueType.Arabic ? Form(g) : 0;
                    if (form != 0)
                        g = Replace(g, font.Substitute(script, form, g.Id));
                    if (g.Style.SmallCaps) g = Replace(g, font.Substitute(script, TrueType.SmallCaps, g.Id));
                    if (g.Style.TabularFigures) g = Replace(g, font.Substitute(script, TrueType.Tabular, g.Id));
                    float pen = g.Advance;
                    for (int j = e.First + 1; j < e.First + e.Count; j++)
                    {
                        var mark = glyphs[j];
                        var previous = glyphs[j-1];
                        if (j > e.First+1 && previous.Face == g.Face && mark.Face == g.Face && mark.Id != 0 &&
                            font.MarkOffset(script, previous.Id, mark.Id, -2) is { } stacked)
                        {
                            float scale = g.Face.Scale(g.Style.FontSize);
                            glyphs[j] = mark = mark with { Dx = previous.Dx-previous.Advance+stacked.X*scale,
                                Dy = previous.Dy-stacked.Y*scale, Advance = 0 };
                        }
                        else if (mark.Face == g.Face && mark.Id != 0 &&
                            font.MarkOffset(script, g.Id, mark.Id) is { } at)
                        {
                            float scale = g.Face.Scale(g.Style.FontSize);
                            glyphs[j] = mark = mark with { Dx = at.X * scale - pen, Dy = -at.Y * scale, Advance = 0 };
                        }
                        pen += mark.Advance;
                    }
                    elements[i] = e with { Advance = pen };
                }
                else if (g.Id != glyphs[e.First].Id) elements[i] = e with { Advance = e.Advance - glyphs[e.First].Advance + g.Advance };
                glyphs[e.First] = g;
            }
            if (!supplied) return;
            Ligatures(TrueType.Composition);
            Ligatures(TrueType.Required);
            Ligatures(TrueType.Standard);
            Ligatures(TrueType.Contextual);
        }

        // Only transparent Arabic marks may be skipped by an IgnoreMarks lookup.
        private bool Candidate(Element e, Glyph g, int feature)
        {
            if (e.Count == 1) return e.Length == g.Length;
            if (feature is not (TrueType.Required or TrueType.Standard) ||
                g.Sequence != null || Script(g.Scalar) != TrueType.Arabic) return false;
            int length = g.Length;
            for (int j = 1; j < e.Count; j++)
            {
                var mark = glyphs[e.First + j];
                if (mark.Face != g.Face || Joining(mark.Scalar) != Transparent) return false;
                length += mark.Length;
            }
            return e.Length == length;
        }

        // Compact the logical element list in place. A ligature is
        // indivisible during wrapping and maps back to all its original UTF-16 code units.
        private void Ligatures(int feature)
        {
            Span<int> ids = stackalloc int[16];
            int write = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var g = glyphs[e.First];
                if (g.Id != 0 && g.Face.OpenType is { } font && font.HasLigatures(Script(g.Scalar), feature) &&
                    Candidate(e, g, feature) &&
                    (feature is TrueType.Required or TrueType.Composition || g.Style.StandardLigatures))
                {
                    int script = Script(g.Scalar);
                    ids[0] = g.Id;
                    int n = 1, marked = e.Count > 1 ? 0 : ids.Length;
                    while (n < ids.Length && i + n < elements.Count)
                    {
                        var other = elements[i + n];
                        var next = glyphs[other.First];
                        if (other.Level != e.Level || !Candidate(other, next, feature) ||
                            next.Id == 0 || next.Face != g.Face || next.Style != g.Style || Script(next.Scalar) != script) break;
                        if (other.Count > 1) marked = Math.Min(marked, n);
                        ids[n++] = next.Id;
                    }
                    if (n > 1)
                    {
                        int id = font.Ligature(script, feature, ids[..n], marked, out int consumed);
                        if (consumed > 1)
                        {
                            int last = i + consumed - 1;
                            int length = elements[last].Start + elements[last].Length - e.Start;
                            g = Replace(g, id);
                            int count = 1;
                            string sequence;
                            if (marked >= consumed) sequence = text.Substring(e.Start, length);
                            else
                            {
                                var bases = new StringBuilder();
                                float scale = g.Face.Scale(g.Style.FontSize);
                                for (int k = i; k <= last; k++)
                                {
                                    var part = elements[k];
                                    var basis = glyphs[part.First];
                                    bases.Append(text, basis.Start, basis.Length);
                                    for (int j = 1; j < part.Count; j++)
                                    {
                                        var mark = glyphs[part.First + j];
                                        if (font.MarkOffset(script, id, mark.Id, k - i) is { } at)
                                            mark = mark with { Dx = at.X * scale - g.Advance, Dy = -at.Y * scale };
                                        glyphs[e.First + count++] = mark with { Advance = 0 };
                                    }
                                }
                                sequence = bases.ToString();
                            }
                            glyphs[e.First] = g with { Length = length, Sequence = sequence };
                            e = e with { Length = length, Advance = g.Advance, Count = count };
                            i = last;
                        }
                    }
                }
                elements[write++] = e;
            }
            elements.RemoveRange(write, elements.Count - write);
        }
    }
}
