using Dnet.Image;
using static Dnet.Image.Text;

namespace Dnet.Image.Typography;

/// <summary>A reusable immutable font with horizontal metrics and TrueType outlines.
/// Each face keeps up to 2 MiB of glyph coverage from recent text for later draws.</summary>
public sealed class FontFace
{
    private readonly TrueType? font;
    private GlyphMasks? masks;
    internal TrueType? OpenType => font;

    // A draw takes the masks for itself, so two threads never share them. The second of two
    // concurrent draws starts with an empty set, and the set returned last is the one kept.
    internal GlyphMasks TakeMasks() => Interlocked.Exchange(ref masks, null) ?? new GlyphMasks();
    internal void ReturnMasks(GlyphMasks used) => Volatile.Write(ref masks, used);
    private FontFace(TrueType? font) => this.font = font;

    /// <summary>The regular Roboto face embedded in the Dnet.Image core.</summary>
    public static FontFace Default { get; } = new(null);

    /// <summary>Copy a standalone TrueType, WOFF or WOFF2 face with TrueType outlines. Outline decoding is deferred until rendering.</summary>
    public static FontFace Load(ReadOnlySpan<byte> bytes) => new(new TrueType(bytes));

    /// <summary>Load a TrueType instance with design coordinates such as wght and a zero-based CPAL palette.</summary>
    public static FontFace Load(ReadOnlySpan<byte> bytes, IReadOnlyDictionary<string, float> variations, int palette = 0)
    {
        ArgumentNullException.ThrowIfNull(variations);
        return new(new TrueType(bytes, variations, palette));
    }

    /// <summary>Available design axes in the font's axis order.</summary>
    public ReadOnlySpan<FontAxis> Axes => font == null ? [] : font.Axes;

    /// <summary>Number of available colour palettes.</summary>
    public int PaletteCount => font?.PaletteCount ?? 0;

    /// <summary>Check whether a Unicode scalar has its own mapping in this face.</summary>
    public bool Supports(int scalar) => (uint)scalar <= 0x10FFFF && scalar is not (>= 0xD800 and <= 0xDFFF)
        && Lookup(scalar) != 0;

    internal TrueType.Outline SubsetOutline(int id)
    {
        if (font == null) return TrueType.ReadRoboto(id);
        if (!font.CanSubset) throw new NotSupportedException("The font disallows embedding an outline subset.");
        return font.Read(id);
    }

    internal int Ascender => font?.Ascender ?? 1900;
    internal int Descender => font?.Descender ?? -500;
    internal float Scale(float size) => size / (Ascender - Descender);
    internal int Lookup(int scalar) => font?.Lookup(scalar) ?? Roboto.Lookup(scalar);
    internal int Advance(int id) => font?.Advance(id) ?? Roboto.Advance(id);
    internal int Kern(int left, int right, bool openType) => font?.Kern(left, right, openType) ?? 0;

    internal readonly record struct Mask(int Left, int Top, int Width, int Height, byte[] Alpha, ushort[] Wide);

    internal Mask Rasterize(int id, float size, bool wide, System.Numerics.Matrix3x2 matrix)
    {
        float scale = Scale(size);
        float minX, minY, maxX, maxY;
        int offset = 0;
        TrueType.Outline? outline = null;
        if (font == null)
        {
            offset = Roboto.Glyph(id);
            if (offset == Roboto.Glyph(id + 1)) return default;
            minX = Roboto.Signed(offset + 2);
            minY = Roboto.Signed(offset + 4);
            maxX = Roboto.Signed(offset + 6);
            maxY = Roboto.Signed(offset + 8);
        }
        else
        {
            outline = font.Read(id);
            if (outline.Points.Count == 0) return default;
            if (!matrix.IsIdentity)
            {
                for (int i = 0; i < outline.Points.Count; i++)
                {
                    var q = outline.Points[i];
                    var v = System.Numerics.Vector2.Transform(new(q.X,q.Y),matrix);
                    if (!float.IsFinite(v.X) || !float.IsFinite(v.Y)) throw new InvalidDataException("Invalid colour transform.");
                    outline.Points[i] = new(v.X,v.Y);
                }
            }
            minX = minY = float.MaxValue;
            maxX = maxY = float.MinValue;
            // Do not trust the bounding box in an externally supplied glyph header.
            foreach (var p in outline.Points)
            {
                minX = Math.Min(minX, p.X);
                maxX = Math.Max(maxX, p.X);
                minY = Math.Min(minY, p.Y);
                maxY = Math.Max(maxY, p.Y);
            }
        }
        if (minX < -65536 || minY < -65536 || maxX > 65536 || maxY > 65536)
            throw new InvalidDataException("Glyph coordinates exceed supported limits.");
        int left = (int)MathF.Floor(minX * scale), top = (int)MathF.Floor(-maxY * scale);
        int width = (int)MathF.Ceiling(maxX * scale) - left, height = (int)MathF.Ceiling(-minY * scale) - top;
        if (width <= 0 || height <= 0) return default;
        if (width > 16384 || height > 16384 || (long)width * height > 16777216)
            throw new InvalidDataException("Glyph bitmap exceeds supported limits.");
        var raster = new Raster(width, height, scale, scale, -left, -top);
        if (outline == null) Roboto.Outline(raster, offset);
        else outline.Trace(raster);
        return wide ? new Mask(left, top, width, height, [], raster.AlphaMask16())
            : new Mask(left, top, width, height, raster.AlphaMask(), []);
    }
}
