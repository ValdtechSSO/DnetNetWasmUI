using System.Numerics;

namespace Dnet.Image.Typography;

// Coverage masks of one face, kept between draws. One draw owns the instance at a time:
// FontFace hands it out and takes it back, so the face stays safe to share between threads.
internal sealed class GlyphMasks
{
    // Limits of one generation. Two generations exist, so a face keeps at most twice as much.
    private const int GenerationBytes = 1024 * 1024, GenerationCount = 512;

    private readonly record struct Key(int Glyph, float Size, Matrix3x2 Matrix, bool Wide);

    // A mask found in the old generation moves to the young one. When the young generation is
    // full the old one is discarded, which drops the masks that no recent draw has used.
    private Dictionary<Key, FontFace.Mask> young = [], old = [];
    private int youngBytes;

    internal FontFace.Mask Get(FontFace face, int glyph, float size, bool wide, Matrix3x2 matrix)
    {
        var key = new Key(glyph, size, matrix, wide);
        if (young.TryGetValue(key, out var mask)) return mask;
        if (!old.Remove(key, out mask)) mask = face.Rasterize(glyph, size, wide, matrix);
        int bytes = mask.Width * mask.Height * (wide ? 2 : 1);
        // A mask that would fill a generation alone is cheaper to draw again than to keep.
        if (bytes > GenerationBytes / 4) return mask;
        if (youngBytes + bytes > GenerationBytes || young.Count == GenerationCount)
        {
            (young, old) = (old, young);
            young.Clear();
            youngBytes = 0;
        }
        young.Add(key, mask);
        youngBytes += bytes;
        return mask;
    }
}
