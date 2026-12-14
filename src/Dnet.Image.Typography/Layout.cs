using System.Globalization;
using System.Text;

namespace Dnet.Image.Typography;

public static partial class Paragraph
{
    /// <summary>Render a styled paragraph with automatic wrapping by default.</summary>
    public static RgbaImage Render(string text, int width, TextStyle style, ParagraphOptions? options = null) =>
        Layout(text, width, style, options).Render();

    /// <summary>Render a paragraph containing multiple styled spans.</summary>
    public static RgbaImage Render(ReadOnlySpan<TextRun> runs, int width, ParagraphOptions? options = null) =>
        Layout(runs, width, options).Render();

    /// <summary>Measure a styled paragraph without allocating a pixel buffer.</summary>
    public static TextLayout Layout(string text, int width, TextStyle style, ParagraphOptions? options = null) =>
        Layout([new TextRun(text, style)], width, options);

    /// <summary>Measure mixed styles on shared baselines, preserving text elements across line breaks.</summary>
    public static TextLayout Layout(ReadOnlySpan<TextRun> runs, int width, ParagraphOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        if (runs.IsEmpty) throw new ArgumentException("Supply at least one text run.", nameof(runs));
        options ??= new ParagraphOptions();
        options.Validate();
        var text = new StringBuilder();
        foreach (var run in runs)
        {
            ArgumentNullException.ThrowIfNull(run.Text);
            ArgumentNullException.ThrowIfNull(run.Style);
            run.Style.Validate();
            text.Append(run.Text);
        }
        var builder = new Composer(text.ToString(), width, options);
        return builder.Compose(runs);
    }

    private readonly record struct Glyph(FontFace Face, int Id, TextStyle Style, float Advance, int Scalar = 0,
        int Start = -1, int Length = 0, string? Sequence = null, float Dx = 0, float Dy = 0)
    {
        internal static Glyph Create(int scalar, TextStyle style)
        {
            var face = style.Font;
            int id = face.Lookup(scalar);
            if (id == 0 && style.Fallback is { } fallback && fallback.Supports(scalar))
            {
                face = fallback;
                id = face.Lookup(scalar);
            }
            float advance = face.Advance(id) * face.Scale(style.FontSize);
            if (scalar == ' ') advance += style.WordSpacing;
            return new Glyph(face, id, style, advance, scalar);
        }

        internal float Gap(Glyph next)
        {
            float gap = Style.LetterSpacing;
            if (Face == next.Face && Style.FontSize == next.Style.FontSize && Style.Kerning && next.Style.Kerning)
                gap += Face.Kern(Id, next.Id, Style.OpenTypeKerning && next.Style.OpenTypeKerning) * Face.Scale(Style.FontSize);
            return gap;
        }
    }

    private readonly record struct Element(int Start, int Length, int First, int Count, float Advance, char Kind,
        byte Base = 0, byte Level = 0);

    private sealed partial class Composer(string text, int width, ParagraphOptions options)
    {
        private readonly List<Element> elements = [];
        private readonly List<Glyph> glyphs = [];
        private readonly List<TextLine> lines = [];
        private readonly List<TextLayout.Position> positions = [];
        private bool truncated;
        private int height;

        internal TextLayout Compose(ReadOnlySpan<TextRun> runs)
        {
            int runIndex = 0, end = runs[0].Text.Length;
            for (int i = 0; i < text.Length;)
            {
                while (i >= end) end += runs[++runIndex].Text.Length;
                var style = runs[runIndex].Style;
                int length = StringInfo.GetNextTextElementLength(text.AsSpan(i));
                char kind = text[i] switch { '\r' or '\n' => '\n', '\t' => ' ', _ => text[i] };
                int first = glyphs.Count;
                float advance = 0;
                int offset = i;
                foreach (var rune in text.AsSpan(i, length).EnumerateRunes())
                {
                    int source = offset;
                    offset += rune.Utf16SequenceLength;
                    if (rune.Value is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF)
                    {
                        if (glyphs.Count > first)
                        {
                            var g = glyphs[^1];
                            int variant = g.Face.OpenType?.Variant(g.Scalar, rune.Value) ?? 0;
                            if (variant != 0)
                            {
                                float width = g.Face.Advance(variant)*g.Face.Scale(style.FontSize);
                                advance += width - g.Advance;
                                glyphs[^1] = g with { Id = variant, Advance = width, Length = offset-g.Start };
                            }
                        }
                        continue;
                    }
                    if (rune.Value is '\n' or '\r' || Hidden(rune.Value)) continue;
                    var glyph = Glyph.Create(rune.Value == '\t' ? ' ' : rune.Value, style);
                    if (rune.Value == '\t') glyph = glyph with { Advance = glyph.Advance * 4 };
                    glyphs.Add(glyph with { Start = source, Length = offset - source });
                    advance += glyph.Advance;
                }
                if (kind == '\n' || glyphs.Count == first) glyphs.Add(new Glyph(style.Font, 0, style, 0));
                elements.Add(new Element(i, length, first, glyphs.Count - first, advance, kind));
                i += length;
            }

            ResolveDirections();
            Shape();
            int start = 0;
            while (true)
            {
                int stop = start, breakAt = -1;
                float used = 0;
                while (stop < elements.Count && elements[stop].Kind != '\n')
                {
                    var item = elements[stop];
                    float next = used + (stop == start ? 0 : Gap(stop)) + item.Advance;
                    if (item.Kind == ' ' && stop > start) breakAt = stop;
                    if (stop > start && next > width && options.Wrap != TextWrap.None) break;
                    used = next;
                    stop++;
                    if (item.Kind == '-') breakAt = stop;
                }

                bool wrapped = stop < elements.Count && elements[stop].Kind != '\n';
                int nextStart = stop + 1;
                if (wrapped)
                {
                    if (options.Wrap == TextWrap.Word && breakAt > start) stop = breakAt;
                    nextStart = stop;
                    if (options.Wrap == TextWrap.Word)
                    {
                        while (stop > start && elements[stop - 1].Kind == ' ') stop--;
                        while (nextStart < elements.Count && elements[nextStart].Kind == ' ') nextStart++;
                        if (nextStart == elements.Count || elements[nextStart].Kind == '\n')
                        {
                            wrapped = false;
                            nextStart++;
                        }
                    }
                }
                bool more = nextStart <= elements.Count;
                bool limited = more && lines.Count + 1 == options.MaxLines;
                var emptyStyle = elements.Count == 0 ? runs[0].Style :
                    glyphs[elements[Math.Min(start, elements.Count - 1)].First].Style;
                Place(start, stop, emptyStyle, wrapped && !limited, limited);
                if (!more || limited) break;
                start = nextStart;
            }
            return new TextLayout(width, height, truncated, lines.ToArray(), positions.ToArray());
        }

        private Glyph Last(int i) => glyphs[elements[i].First + elements[i].Count - 1];
        private float Gap(int i)
        {
            if (Hidden(elements[i].Kind)) return 0;
            int previous = i - 1;
            while (previous >= 0 && Hidden(elements[previous].Kind)) previous--;
            if (previous < 0 || elements[previous].Kind == '\n') return 0;
            var left = glyphs[elements[previous].First];
            var right = glyphs[elements[i].First];
            return elements[previous].Level == elements[i].Level ? left.Gap(right) : left.Style.LetterSpacing;
        }

        private void Place(int start, int stop, TextStyle emptyStyle, bool justify, bool limited)
        {
            float used = 0;
            int spaces = 0;
            for (int i = start; i < stop; i++)
            {
                used = used + (i == start ? 0 : Gap(i)) + elements[i].Advance;
                if (elements[i].Kind == ' ') spaces++;
            }
            bool cut = limited || used > width;
            truncated |= cut;
            Glyph? marker = null;
            if (cut && options.Ellipsis)
            {
                justify = false;
                while (true)
                {
                    var candidate = Glyph.Create(0x2026, stop > start ? Last(stop - 1).Style : emptyStyle);
                    float total = used + candidate.Advance + (stop > start ? Last(stop - 1).Gap(candidate) : 0);
                    if (total <= width && (stop == start || elements[stop - 1].Kind != ' '))
                    {
                        marker = candidate;
                        used = total;
                        break;
                    }
                    if (stop == start) break;
                    stop--;
                    used = stop == start ? 0 : used - elements[stop].Advance - Gap(stop);
                }
            }

            float extra = 0;
            if (justify && options.Alignment == TextAlignment.Justify && spaces > 0 && used < width)
            {
                extra = (width - used) / spaces;
                used = width;
            }
            bool rtl = start < elements.Count ? elements[start].Base == 1 : options.Direction == TextDirection.RightToLeft;
            float left = options.Alignment switch
            {
                TextAlignment.Center => (width - used) / 2,
                TextAlignment.Right => width - used,
                TextAlignment.Start or TextAlignment.Justify when rtl => width - used,
                TextAlignment.End when !rtl => width - used,
                _ => 0
            };
            int top = checked(height + (lines.Count == 0 ? 0 : options.LineGap));
            float above = 0, below = 0;
            void Measure(FontFace face, TextStyle style)
            {
                float scale = face.Scale(style.FontSize);
                float pad = style.FontSize / 8;
                above = Math.Max(above, face.Ascender * scale + pad + style.BaselineShift);
                below = Math.Max(below, -face.Descender * scale + pad - style.BaselineShift);
            }
            if (start == stop) Measure(emptyStyle.Font, emptyStyle);
            for (int i = start; i < stop; i++)
            {
                var e = elements[i];
                for (int j = e.First; j < e.First + e.Count; j++) Measure(glyphs[j].Face, glyphs[j].Style);
            }
            if (marker is { } ellipsis) Measure(ellipsis.Face, ellipsis.Style);
            int baseline = checked(top + (int)MathF.Ceiling(above));
            height = checked(baseline + (int)MathF.Ceiling(below));
            float x = left;
            void Position(Glyph glyph, float space)
            {
                float advance = glyph.Advance + space;
                positions.Add(new TextLayout.Position(glyph.Face, glyph.Id, glyph.Style, x + glyph.Dx,
                    baseline - glyph.Style.BaselineShift + glyph.Dy, advance, glyph.Scalar,
                    glyph.Start, glyph.Length, glyph.Sequence));
                x += advance;
            }
            if (rtl && marker is { } leading)
            {
                Position(leading, 0);
                if (stop > start) x += Last(stop - 1).Gap(leading);
            }
            var order = VisualOrder(start, stop);
            int previous = -1;
            for (int n = start; n < stop; n++)
            {
                int i = order == null ? n : order[n - start];
                var e = elements[i];
                if (Hidden(e.Kind)) continue;
                if (previous >= 0)
                {
                    if (Math.Abs(previous - i) == 1) x += Gap(Math.Max(i, previous));
                    else x += glyphs[elements[previous].First].Style.LetterSpacing;
                }
                previous = i;
                int firstPosition = positions.Count;
                for (int j = e.First; j < e.First + e.Count; j++)
                    Position(glyphs[j], e.Kind == ' ' && j == e.First ? extra : 0);
                // RTL marks precede their base in the visual stream. Keep the anchored coordinates.
                if (e.Count > 1 && (e.Level & 1) != 0) positions.Reverse(firstPosition, e.Count);
            }
            string visible = start == stop ? "" : text[elements[start].Start..(elements[stop - 1].Start + elements[stop - 1].Length)];
            if (!rtl && marker is { } final)
            {
                if (stop > start) x += Last(stop - 1).Gap(final);
                Position(final, 0);
            }
            if (marker.HasValue) visible += "…";
            lines.Add(new TextLine(visible, left, top, used, height - top, baseline)
            {
                Direction = rtl ? TextDirection.RightToLeft : TextDirection.LeftToRight
            });
        }
    }
}
