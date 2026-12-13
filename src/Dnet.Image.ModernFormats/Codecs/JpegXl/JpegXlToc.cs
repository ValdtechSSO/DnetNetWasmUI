// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlToc
{
    public const int MaxSectionCount = 65536;

    private JpegXlToc(uint[] sizes, long[] offsets, long totalLength)
    {
        Sizes = sizes;
        Offsets = offsets;
        TotalLength = totalLength;
    }

    public uint[] Sizes { get; }

    public long[] Offsets { get; }

    public long TotalLength { get; }

    public static JpegXlToc Read(JpegXlBitReader reader, ulong sectionCount, AllocationScope scope)
    {
        if (sectionCount > MaxSectionCount)
            throw JpegXlFormat.Unsupported("The JPEG XL frame has more than 65,536 sections.", "frame with more than 65,536 sections");

        var count = (int)sectionCount;
        int[]? permutation = null;
        if (reader.ReadBool())
        {
            permutation = JpegXlPermutation.Read(reader, count, skip: 0, scope);
        }

        reader.ZeroPadToByte();
        var codedSizes = new uint[count];
        long total = 0;
        for (var i = 0; i < codedSizes.Length; i++)
        {
            codedSizes[i] = reader.ReadU32(0, 10, 1024, 14, 17408, 22, 4211712, 30);
            total += codedSizes[i];
        }

        reader.ZeroPadToByte();

        // Sizes are stored in the order of the codestream; the section i is the permutation[i]-th of them
        var codedOffsets = new long[count];
        long offset = 0;
        for (var i = 0; i < count; i++)
        {
            codedOffsets[i] = offset;
            offset += codedSizes[i];
        }

        if (permutation is null)
            return new JpegXlToc(codedSizes, codedOffsets, total);

        var sizes = new uint[count];
        var offsets = new long[count];
        for (var i = 0; i < count; i++)
        {
            sizes[i] = codedSizes[permutation[i]];
            offsets[i] = codedOffsets[permutation[i]];
        }

        return new JpegXlToc(sizes, offsets, total);
    }
}
