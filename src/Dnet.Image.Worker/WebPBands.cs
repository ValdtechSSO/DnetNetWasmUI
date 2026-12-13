using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using static Dnet.Image.WebPEncoder;

namespace Dnet.Image.Worker;

// VP8L needs the histogram of the whole frame before the first code can
// be emitted. Replay the private canvas, carrying prediction and runs across
// band boundaries in both passes. Only complete bytes leave the worker.
internal sealed class WebPBands(int width, int height)
{
    private readonly Huffman green = new(280), red = new(256), blue = new(256), alpha = new(256);
    private readonly BitStream bits = new();
    private readonly byte[] chunk = new byte[128 * 1024 + 16];
    private byte[] prior = new byte[width * 4], last = new byte[width * 4];
    private uint[] g = [], r = [], b = [], a = [];
    private bool writing, ready, plainRgb;
    private uint previous, tail;
    private int repeats, cursor, left;
    private long extraBits;

    // Spend less than the removed resize worker on a bounded prefix.
    // Cache predictor residuals, plus the original row at the seam.
    // The suffix can then resume directly from the first uncached band.
    private byte[] prefix = [];
    private readonly byte[] seam = new byte[width * 4];
    private int cached;

    internal int Start(bool replay, int step, bool retainedBands)
    {
        if (width > 16384 || height > 16384) throw new ArgumentOutOfRangeException(nameof(width));
        writing = replay;
        repeats = -1;
        if (!replay)
        {
            ready = false;
            green.Reset();
            red.Reset();
            blue.Reset();
            alpha.Reset();
            extraBits = 0;
            cached = 0;
            int bandBytes = checked(width * step * 4);
            int length = retainedBands ? 0 : Math.Min(checked(width * height * 4), 2304 * 1024 / bandBytes * bandBytes);
            if (prefix.Length != length) prefix = new byte[length];
            return 0;
        }
        if (!ready) throw new InvalidOperationException("Missing VP8L histogram.");
        ready = false;
        bits.Reset(0, 2048);
        Header(bits, width, height);
        green.WriteTree(bits);
        red.WriteTree(bits);
        blue.WriteTree(bits);
        alpha.WriteTree(bits);
        SingleSymbol(bits, 1);
        cursor = 160 + bits.CompleteBytes * 8 + bits.PendingBits;
        long total = cursor + extraBits + green.BitLength() + red.BitLength() + blue.BitLength() + alpha.BitLength();
        left = checked((int)((total + 15) / 16 * 2));
        "RIFF"u8.CopyTo(chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), left - 8);
        "WEBPVP8L"u8.CopyTo(chunk.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(16), left - 20);
        bits.Finish().CopyTo(chunk, 20);
        tail = (cursor & 7) == 0 ? 0u : chunk[cursor >> 3];
        g = green.Packed();
        r = red.Packed();
        b = blue.Packed();
        a = alpha.Packed();
        plainRgb = alpha.BitLength() == 0;
        if (cached > 0)
        {
            seam.CopyTo(prior, 0);
            // Emit the cached portion on the first append. The other
            // worker can already be reducing another band at that point.
        }
        return cached / prior.Length;
    }

    internal void Append(Span<byte> band, int first)
    {
        if (writing && cached > 0) EmitPrefix();
        band[^last.Length..].CopyTo(last);
        var words = MemoryMarshal.Cast<byte, uint>(band);
        Predict(band, words, prior.Length, first == 0 ? default : prior);
        (prior, last) = (last, prior);
        if (!writing && cached == first * prior.Length && band.Length <= prefix.Length - cached)
        {
            band.CopyTo(prefix.AsSpan(cached));
            cached += band.Length;
            if (cached == prefix.Length) prior.CopyTo(seam, 0);
        }
        if (writing) Emit(words);
        else Count(words);
    }

    private void EmitPrefix()
    {
        Emit(MemoryMarshal.Cast<byte, uint>(prefix.AsSpan(0, cached)));
        cached = 0;
    }

    private void Count(ReadOnlySpan<uint> words)
    {
        var greens = green.Frequency;
        var reds = red.Frequency;
        var blues = blue.Frequency;
        var alphas = alpha.Frequency;
        foreach (uint value in words)
        {
            if (value == previous && repeats is >= 0 and < 4096)
            {
                repeats++;
                continue;
            }
            if (repeats > 0) RunCode();
            repeats = 0;
            previous = value;
            greens[(byte)(value >> 8)]++;
            reds[(byte)value]++;
            blues[(byte)(value >> 16)]++;
            alphas[value >> 24]++;
        }
    }

    private void Emit(ReadOnlySpan<uint> words)
    {
        foreach (uint value in words)
        {
            if (value == previous && repeats is >= 0 and < 4096)
            {
                repeats++;
                continue;
            }
            if (repeats > 0) RunCode();
            repeats = 0;
            previous = value;
            if (cursor >= 128 * 1024 * 8) Drain();
            uint cg = g[(byte)(value >> 8)], cr = r[(byte)value], cb = b[(byte)(value >> 16)];
            int firstBits = (byte)cg + (byte)cr;
            int n = firstBits + (byte)cb;
            ulong literal = (cg >> 8) | ((cr >> 8) << (byte)cg) | ((ulong)(cb >> 8) << firstBits);
            if (!plainRgb)
            {
                uint ca = a[value >> 24];
                literal |= (ulong)(ca >> 8) << n;
                n += (byte)ca;
            }
            tail = Put(chunk, cursor, tail, literal, n);
            cursor += n;
        }
    }

    private void RunCode()
    {
        int symbol = RunSymbol(repeats, out int extra);
        if (!writing)
        {
            green.Frequency[symbol]++;
            extraBits += extra;
            return;
        }
        uint code = g[symbol];
        uint offset = (uint)(repeats - 1) & ((1u << extra) - 1);
        int n = (byte)code + extra;
        tail = Put(chunk, cursor, tail, (code >> 8) | (offset << (byte)code), n);
        cursor += n;
    }

    private void Drain()
    {
        int count = cursor >> 3;
        Exports.Part(chunk.AsSpan(0, count));
        left -= count;
        cursor &= 7;
    }

    internal bool Finish()
    {
        if (writing && cached > 0) EmitPrefix();
        if (repeats > 0) RunCode();
        if (!writing)
        {
            ready = true;
            return false;
        }
        int end = (cursor + 7) >> 3;
        if (end > left || left - end > 1) throw new InvalidOperationException("Inconsistent VP8L replay.");
        if ((cursor & 7) != 0) chunk[end - 1] = (byte)tail;
        if (end < left) chunk[end] = 0;
        Exports.Part(chunk.AsSpan(0, left));
        return true;
    }
}
