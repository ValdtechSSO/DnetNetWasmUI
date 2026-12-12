// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

// Canonical prefix codes shared by JPEG and lossless WebP. Bit order is handled by each reader.
internal sealed class PrefixCodes
{
    private readonly int[] first = new int[17];
    private readonly int[] ends = new int[17];
    private readonly int[] offsets = new int[17];
    private readonly int[] symbols;
    // Packed symbol and consumed bits. JPEG reads the high bits first, VP8L the low bits.
    internal const int Lookahead = 10;
    internal readonly ushort[] Lookup = new ushort[1 << Lookahead];
    internal readonly int Constant = -1;

    internal PrefixCodes(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> values)
    {
        symbols = new int[values.Length];
        for (var i = 0; i < values.Length; i++) symbols[i] = values[i];
        int code = 0, index = 0;
        for (var n = 1; n <= 16; n++)
        {
            code *= 2;
            first[n] = code;
            offsets[n] = index - code;
            code += counts[n - 1];
            ends[n] = code;
            index += counts[n - 1];
            if (code > 1 << n) throw new InvalidDataException("Oversubscribed prefix code.");
        }
        if (index == 0 || index != values.Length) throw new InvalidDataException("Invalid prefix code.");
        Build(false);
    }

    internal PrefixCodes(byte[] lengths)
    {
        var index = 0;
        var code = 0;
        symbols = new int[lengths.Length];
        for (var n = 1; n <= 15; n++)
        {
            code *= 2;
            first[n] = code;
            offsets[n] = index - code;
            for (var i = 0; i < lengths.Length; i++)
            {
                if (lengths[i] != n) continue;
                symbols[index++] = i;
                code++;
            }
            ends[n] = code;
            if (code > 1 << n) throw new InvalidDataException("Oversubscribed prefix code.");
        }
        if (index == 0) throw new InvalidDataException("Empty prefix code.");
        if (index == 1) Constant = symbols[0];
        else Build(true);
    }

    private void Build(bool lowFirst)
    {
        for (var n = 1; n <= Lookahead; n++)
        for (var code = first[n]; code < ends[n]; code++)
        {
            var entry = (ushort)((symbols[offsets[n] + code] << 5) | n);
            if (lowFirst)
            {
                var prefix = Reverse(code) >> (16 - n);
                for (var i = prefix; i < Lookup.Length; i += 1 << n) Lookup[i] = entry;
            }
            else
            {
                var count = 1 << (Lookahead - n);
                Array.Fill(Lookup, entry, code * count, count);
            }
        }
    }

    internal static int Reverse(int value)
    {
        value = ((value & 0x5555) << 1) | ((value >> 1) & 0x5555);
        value = ((value & 0x3333) << 2) | ((value >> 2) & 0x3333);
        value = ((value & 0x0f0f) << 4) | ((value >> 4) & 0x0f0f);
        return ((value & 255) << 8) | (value >> 8);
    }

    internal int LongCode(int prefix)
    {
        for (var n = Lookahead + 1; n <= 16; n++)
        {
            var code = prefix >> (16 - n);
            if (code >= first[n] && code < ends[n]) return (symbols[offsets[n] + code] << 5) | n;
        }
        throw new InvalidDataException("Unknown prefix code.");
    }
}
