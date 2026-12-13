// Adapted from Dnet.Image and photon-rs 0.3.3 text.rs. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats;

public sealed partial class ImageDocument16
{
    /// <summary>Draw antialiased white Roboto text on every frame, clipping to the image.</summary>
    public ImageDocument16 DrawText(string text, int x, int y, float fontSize) =>
        TextFrames(text, x, y, fontSize, false);

    /// <summary>Draw the four-pixel black dilation and displaced white Roboto text.</summary>
    public ImageDocument16 DrawTextWithBorder(string text, int x, int y, float fontSize) =>
        TextFrames(text, x, y, fontSize, true);

    private ImageDocument16 TextFrames(string text, int x, int y, float fontSize, bool border)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!float.IsFinite(fontSize) || fontSize < 0 || fontSize > 4096)
            throw new ArgumentOutOfRangeException(nameof(fontSize));
        bool black = border && Width + Height <= 4;
        if (!black && (text.Length == 0 || fontSize == 0)) return this;
        return ProcessFrames(Width, Height, 16, (src, dst) =>
        {
            if (black)
            {
                for (int i = 3; i < dst.Length; i += 4) dst[i] = ushort.MaxValue;
            }
            else
            {
                src.CopyTo(dst);
                if (border) PaintLine(dst, text, x, y, fontSize, true);
            }
            if (fontSize > 0) PaintLine(dst, text, border ? x + 10 : x, border ? y - 10 : y, fontSize, false);
        });
    }

    private void PaintLine(Span<ushort> dst, string text, int x, int y, float size, bool border)
    {
        var line = new Text.LineLayout(size);
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = line.Next(rune.Value, out int left, out int top);
            if (glyph == null) continue;
            var deltas = glyph.CoverageDeltas;
            float coverage = 0;
            for (int i = 0; i < deltas.Length; i++)
            {
                coverage += deltas[i];
                int px = x + left + i % glyph.Width, py = y + top + i / glyph.Width;
                if ((uint)px >= Width || (uint)py >= Height) continue;
                float weight = MathF.Abs(coverage);
                if (border)
                {
                    // Preserve Photon's mask threshold independently of the destination precision.
                    if (weight * 255 < 1) continue;
                    for (int row = Math.Max(0, py - 4); row <= Math.Min(py + 4, Height - 1); row++)
                    for (int col = Math.Max(0, px - 4); col <= Math.Min(px + 4, Width - 1); col++)
                    {
                        int j = (row * Width + col) * 4;
                        dst[j] = dst[j + 1] = dst[j + 2] = 0;
                        dst[j + 3] = ushort.MaxValue;
                    }
                }
                else
                {
                    int j = (py * Width + px) * 4;
                    for (int c = j; c < j + 4; c++)
                        dst[c] = ClampSample((int)(dst[c] + (65535 - dst[c]) * weight));
                }
            }
        }
    }
}
