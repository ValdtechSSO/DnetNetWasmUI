using System.Numerics;

namespace Dnet.Image.Typography;

/// <summary>One positioned glyph in visual order. Source indices and lengths count UTF-16 code units. A synthetic ellipsis has index -1.</summary>
public readonly record struct TextGlyph(int GlyphId, int SourceIndex, int SourceLength, float X, float Baseline, float Advance);

/// <summary>A measured paragraph. Repeated renders produce independent RGBA images.</summary>
public sealed class TextLayout
{
    internal readonly record struct Position(FontFace Face, int Id, TextStyle Style, float X, float Y, float Advance, int Scalar,
        int Start, int Length, string? Sequence)
    {
        internal string Unicode => Sequence ?? char.ConvertFromUtf32(Scalar);
    }
    internal ReadOnlySpan<Position> Positions => positions;
    private readonly Position[] positions;
    private readonly TextLine[] lines;

    internal TextLayout(int width, int height, bool truncated, TextLine[] lines, Position[] positions)
    {
        Width = width;
        Height = height;
        IsTruncated = truncated;
        this.lines = lines;
        this.positions = positions;
    }

    /// <summary>Number of positioned glyphs after substitution and bidirectional ordering.</summary>
    public int GlyphCount => positions.Length;

    /// <summary>Read a positioned glyph without exposing the internal storage.</summary>
    public TextGlyph GetGlyph(int index)
    {
        if ((uint)index >= positions.Length) throw new ArgumentOutOfRangeException(nameof(index));
        var p = positions[index];
        return new(p.Id, p.Start, p.Length, p.X, p.Y, p.Advance);
    }

    /// <summary>Requested image width in pixels.</summary>
    public int Width { get; }
    /// <summary>Height of all visible lines including gaps.</summary>
    public int Height { get; }
    /// <summary>Whether a line limit or horizontal overflow hides content.</summary>
    public bool IsTruncated { get; }
    /// <summary>Measured lines, in reading order.</summary>
    public ReadOnlySpan<TextLine> Lines => lines;

    /// <summary>Rasterize this layout on a new transparent surface, blending overlapping glyphs source-over.</summary>
    public RgbaImage Render()
    {
        var image = new RgbaImage(Width, Height);
        Draw(image.Buffer, default, Width, Height, 0, 0);
        return image;
    }

    /// <summary>Render into a new transparent interleaved RGBA16 buffer.</summary>
    public ushort[] Render16()
    {
        var pixels = new ushort[checked(Width * Height * 4)];
        Draw16(pixels, Width, Height);
        return pixels;
    }

    /// <summary>Composite this layout over an existing RGBA16 canvas with clipping and full-precision glyph coverage.</summary>
    public void Draw16(Span<ushort> pixels, int width, int height, int x = 0, int y = 0)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 != pixels.Length)
            throw new ArgumentException("Expected full-canvas RGBA16 pixels.", nameof(pixels));
        if (x >= width || y >= height || x <= -Width || y <= -Height) return;
        Draw([], pixels, width, height, x, y);
    }

    private void Draw(byte[] pixels, Span<ushort> wide, int width, int height, int offsetX, int offsetY)
    {
        int xmin = Math.Max(0, -offsetX), ymin = Math.Max(0, -offsetY);
        int xmax = Math.Min(Width, width - offsetX), ymax = Math.Min(Height, height - offsetY);
        var graphs = new Dictionary<(FontFace,int),TrueType.InkLayer[]?>();
        // The masks of each face are taken for the whole draw. Most paragraphs use one face,
        // so the list exists only once a fallback or a styled run brings a second one.
        FontFace? face = null;
        GlyphMasks? masks = null;
        List<(FontFace Face, GlyphMasks Masks)>? taken = null;
        try
        {
        foreach (var p in positions)
        {
            var colour = p.Style.Colour;
            var ink = !wide.IsEmpty && p.Style.Colour16 is Rgba64 full ? full : Rgba64.FromRgba(colour);
            if (ink.Alpha == 0 || p.X < -65536 || p.X > Width + 65536) continue;
            int x = Round(p.X), baseline = Round(p.Y);
            var (first, count) = p.Face.OpenType?.ColourRange(p.Id) ?? default;
            TrueType.InkLayer[]? graph = null;
            if (p.Face.OpenType is { HasPaintGraphs: true } && !graphs.TryGetValue((p.Face,p.Id),out graph))
            {
                graph = p.Face.OpenType.PaintGraph(p.Id);
                if (graphs.Count < 256) graphs[(p.Face,p.Id)] = graph;
            }
            for (int layer = 0; layer < (graph?.Length ?? Math.Max(1, count)); layer++)
            {
                var node = graph?[layer];
                var matrix = node?.Transform ?? Matrix3x2.Identity;
                var (id, tint) = node != null ? (node.Glyph,node.Tint) : count == 0 ? (p.Id, (Rgba?)null) : p.Face.OpenType!.ColourLayer(first+layer);
                var paint = tint is Rgba rgb ? rgb with { Alpha = (byte)((rgb.Alpha*colour.Alpha+127)/255) } : colour;
                var widePaint = tint is Rgba fullColour
                    ? Rgba64.FromRgba(fullColour) with { Alpha = Rgba64.Multiply((ushort)(fullColour.Alpha*257), ink.Alpha) }
                    : ink;
                if (node is { Opacity: < 1 })
                {
                    paint = paint with { Alpha = (byte)MathF.Round(paint.Alpha*node.Opacity) };
                    widePaint = widePaint with { Alpha = (ushort)MathF.Round(widePaint.Alpha*node.Opacity) };
                }
                var mask = MasksOf(p.Face).Get(p.Face, id, p.Style.FontSize, !wide.IsEmpty, matrix);
                float scale = p.Face.Scale(p.Style.FontSize);
                int left = x + mask.Left, top = baseline + mask.Top;
                int x0 = Math.Max(0, xmin - left), x1 = Math.Min(mask.Width, xmax - left);
                int y0 = Math.Max(0, ymin - top), y1 = Math.Min(mask.Height, ymax - top);
                var sample = node?.Sample;
                if (sample == null)
                {
                    // One colour for the whole glyph: each mask row is walked beside its destination row.
                    for (int row = y0; row < y1; row++)
                    {
                        int k = row * mask.Width + x0, end = k + x1 - x0;
                        int dest = ((row + top + offsetY) * width + x0 + left + offsetX) * 4;
                        if (wide.IsEmpty)
                        {
                            var coverage = mask.Alpha;
                            for (; k < end; k++, dest += 4)
                                if (coverage[k] != 0) Paint(pixels, dest, paint, coverage[k]);
                        }
                        else
                        {
                            var coverage = mask.Wide;
                            for (; k < end; k++, dest += 4)
                                if (coverage[k] != 0) widePaint.Over(wide, dest, Rgba64.Multiply(coverage[k], widePaint.Alpha));
                        }
                    }
                    continue;
                }
                for (int row = y0; row < y1; row++)
                for (int col = x0; col < x1; col++)
                {
                    int k = row * mask.Width + col;
                    int dest = ((row + top + offsetY) * width + col + left + offsetX) * 4;
                    var shade = sample((col+mask.Left+.5f)/scale, -(row+mask.Top+.5f)/scale, colour with { Alpha = 255 });
                    paint = shade with { Alpha = (byte)((shade.Alpha*colour.Alpha+127)/255) };
                    widePaint = Rgba64.FromRgba(shade) with { Alpha = Rgba64.Multiply((ushort)(shade.Alpha*257),ink.Alpha) };
                    if (!wide.IsEmpty) widePaint.Over(wide, dest, Rgba64.Multiply(mask.Wide[k], widePaint.Alpha));
                    else if (mask.Alpha[k] != 0) Paint(pixels, dest, paint, mask.Alpha[k]);
                }
            }

            if (p.Style.Underline || p.Style.Strikethrough)
            {
                int end = Round(p.X + p.Advance);
                int thickness = Math.Max(1, Round(p.Style.FontSize / 16));
                if (p.Style.Underline) Rule(wide, ink, baseline + thickness, x, end, thickness, colour);
                if (p.Style.Strikethrough) Rule(wide, ink, baseline - Round(p.Style.FontSize * .28f), x, end, thickness, colour);
            }
        }
        }
        finally
        {
            if (taken != null) foreach (var (owner, used) in taken) owner.ReturnMasks(used);
            else face?.ReturnMasks(masks!);
        }

        GlyphMasks MasksOf(FontFace wanted)
        {
            if (ReferenceEquals(wanted, face)) return masks!;
            if (face != null) taken ??= [(face, masks!)];
            if (taken != null)
                foreach (var (owner, used) in taken)
                    if (ReferenceEquals(owner, wanted))
                    {
                        face = owner;
                        return masks = used;
                    }
            face = wanted;
            masks = wanted.TakeMasks();
            taken?.Add((face, masks));
            return masks;
        }

        void Rule(Span<ushort> output, Rgba64 ink, int y, int first, int end, int thickness, Rgba colour)
        {
            for (int row = Math.Max(ymin, y); row < Math.Min(ymax, y + thickness); row++)
            for (int col = Math.Max(xmin, first); col < Math.Min(xmax, end); col++)
            {
                int dest = ((row + offsetY) * width + col + offsetX) * 4;
                if (output.IsEmpty) Paint(pixels, dest, colour, 255);
                else ink.Over(output, dest, ink.Alpha);
            }
        }
    }

    private static int Round(float value) => (int)MathF.Floor(value + .5f);

    private static void Paint(byte[] pixels, int i, Rgba colour, byte coverage)
    {
        int alpha = (coverage * colour.Alpha + 127) / 255;
        if (alpha == 0) return;
        // Nothing shows through opaque ink, and a transparent destination has nothing to show.
        // The general formula returns exactly the ink for both, so the divisions are skipped.
        if (alpha == 255 || pixels[i + 3] == 0)
        {
            pixels[i] = colour.Red;
            pixels[i + 1] = colour.Green;
            pixels[i + 2] = colour.Blue;
            pixels[i + 3] = (byte)alpha;
            return;
        }
        int source = alpha * 255;
        int dest = pixels[i + 3] * (255 - alpha);
        int total = source + dest;
        byte Mix(int src, int dst) => (byte)((src * source + dst * dest + total / 2) / total);
        pixels[i] = Mix(colour.Red, pixels[i]);
        pixels[i + 1] = Mix(colour.Green, pixels[i + 1]);
        pixels[i + 2] = Mix(colour.Blue, pixels[i + 2]);
        pixels[i + 3] = (byte)((total + 127) / 255);
    }
}
