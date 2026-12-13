using System.Buffers.Binary;

namespace Dnet.Image;

public static partial class Transform
{
    /// <summary>Return a GIF-ready copy using at most 256 colours. Alpha below the threshold becomes transparent, all other pixels become opaque.</summary>
    public static RgbaImage QuantizeForGif(RgbaImage image, byte alphaThreshold = 128)
    {
        ArgumentNullException.ThrowIfNull(image);
        var result = new RgbaImage(image.Pixels, image.Width, image.Height);
        var pixels = result.Buffer;
        var colours = new HashSet<uint>();
        bool transparent = false;
        for (int p = 0; p < pixels.Length; p += 4)
        {
            if (pixels[p + 3] < alphaThreshold)
            {
                pixels.AsSpan(p, 4).Clear();
                transparent = true;
                continue;
            }
            pixels[p + 3] = 255;
            if (colours.Count <= 256) colours.Add(BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(p)));
        }
        int limit = transparent ? 255 : 256;
        if (colours.Count <= limit) return result;

        // A 5-bit-per-channel histogram bounds the work independently of image
        // area. Accumulate original samples for the palette averages.
        var bins = new ColourBin[32768];
        var keys = new int[bins.Length];
        int used = 0;
        for (int p = 0; p < pixels.Length; p += 4)
        {
            if (pixels[p + 3] == 0) continue;
            int key = Key(pixels, p);
            ref var bin = ref bins[key];
            if (bin.Count++ == 0) keys[used++] = key;
            bin.R += pixels[p];
            bin.G += pixels[p + 1];
            bin.B += pixels[p + 2];
        }

        // Weighted median cut. Split the most populated wide colour range
        // first, along its widest channel. Partition on whole histogram bins.
        var boxes = new ColourBox[limit];
        boxes[0] = Measure(keys, bins, 0, used);
        int count = 1;
        Span<int> weights = stackalloc int[32];
        while (count < limit)
        {
            int best = 0;
            for (int i = 1; i < count; i++)
                if (boxes[i].Score > boxes[best].Score) best = i;
            var box = boxes[best];
            if (box.Score == 0) break;
            weights.Clear();
            for (int i = box.Start; i < box.End; i++)
                weights[(keys[i] >> box.Shift) & 31] += bins[keys[i]].Count;
            int median = 0, cumulative = 0;
            while (median < 31 && cumulative + weights[median] < (box.Population + 1) / 2)
                cumulative += weights[median++];
            if (cumulative + weights[median] == box.Population) median--;
            int middle = box.Start;
            for (int i = box.Start; i < box.End; i++)
                if (((keys[i] >> box.Shift) & 31) <= median)
                {
                    (keys[middle], keys[i]) = (keys[i], keys[middle]);
                    middle++;
                }
            boxes[best] = Measure(keys, bins, box.Start, middle);
            boxes[count++] = Measure(keys, bins, middle, box.End);
        }

        for (int i = 0; i < count; i++)
        {
            var box = boxes[i];
            long r = 0, g = 0, b = 0;
            for (int j = box.Start; j < box.End; j++)
            {
                ref var bin = ref bins[keys[j]];
                r += bin.R;
                g += bin.G;
                b += bin.B;
            }
            int n = box.Population;
            uint rgba = 0xff000000 | (uint)((r + n / 2) / n) | ((uint)((g + n / 2) / n) << 8) | ((uint)((b + n / 2) / n) << 16);
            for (int j = box.Start; j < box.End; j++) bins[keys[j]].Colour = rgba;
        }
        for (int p = 0; p < pixels.Length; p += 4)
            if (pixels[p + 3] != 0)
                BinaryPrimitives.WriteUInt32LittleEndian(pixels.AsSpan(p), bins[Key(pixels, p)].Colour);
        return result;
    }

    private struct ColourBin
    {
        internal int Count;
        internal long R, G, B;
        internal uint Colour;
    }

    private readonly record struct ColourBox(int Start, int End, int Population, int Shift, long Score);
    private static int Key(byte[] bytes, int p) => (bytes[p] >> 3) | ((bytes[p + 1] >> 3) << 5) | ((bytes[p + 2] >> 3) << 10);

    private static ColourBox Measure(int[] keys, ColourBin[] bins, int start, int end)
    {
        int population = 0, width = 0, shift = 0;
        for (int channel = 0; channel <= 10; channel += 5)
        {
            int min = 31, max = 0;
            for (int i = start; i < end; i++)
            {
                if (channel == 0) population += bins[keys[i]].Count;
                int value = (keys[i] >> channel) & 31;
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
            if (max - min > width) (width, shift) = (max - min, channel);
        }
        return new ColourBox(start, end, population, shift, (long)population * width);
    }
}
