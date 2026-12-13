namespace Dnet.Image;

internal sealed partial class JpegDecoder
{
    private bool progressive;
    private int adobe = -1;
    // The optional ICC path requests raw device samples before the fallback
    // conversion mixes the black plane into RGB.
    internal bool PreserveInks { get; init; }
    internal int DeviceChannels => planes.Length;
    private int scanCount;
    private int eobRun;

    private int Bits(int count)
    {
        if (remaining < count) Refill();
        remaining -= count;
        if (remaining < 0) throw Invalid();
        return (current >> remaining) & ((1 << count) - 1);
    }

    private bool ReadScanHeader(int end)
    {
        int count = Next();
        if (count < 1 || count > planes.Length || end - pos != count * 2 + 3 || ++scanCount > 256)
            throw Invalid();
        var scan = new Plane[count];
        bool direct = !progressive && count == planes.Length && scanCount == 1;
        for (int i = 0; i < count; i++)
        {
            int id = Next(), selectors = Next();
            if ((selectors & 15) > 3 || (selectors >> 4) > 3) throw Invalid();
            int j = 0;
            while (j < planes.Length && planes[j].Id != id) j++;
            if (j == planes.Length) throw Invalid();
            var plane = scan[i] = planes[j];
            if (j != i) direct = false;
            for (int k = 0; k < i; k++) if (plane == scan[k]) throw Invalid();
            plane.Dc = codes[selectors >> 4];
            plane.Ac = codes[16 + (selectors & 15)];
            plane.Predictor = 0;
            if (plane.Quantizer.Length == 0) plane.Quantizer = tables[plane.Table] ?? throw Invalid();
        }

        int start = Next(), last = Next(), bits = Next();
        int high = bits >> 4, low = bits & 15;
        if (start > last || last > 63 || low > 13 || (high != 0 && high != low + 1)) throw Invalid();
        if (progressive)
        {
            if (start == 0 ? last != 0 : count != 1) throw Invalid();
        }
        else if (start != 0 || last != 63 || bits != 0) throw Invalid();
        foreach (var plane in scan)
        {
            if (start == 0 && high == 0 && plane.Dc == null || last != 0 && plane.Ac == null) throw Invalid();
            if (start != 0 && plane.Precision[0] == 0) throw Invalid();
            for (int k = start; k <= last; k++)
            {
                if (plane.Precision[k] != (high == 0 ? 0 : high + 1)) throw Invalid();
                plane.Precision[k] = (byte)(low + 1);
            }
        }
        if (direct) return true;
        if (reader != null) throw Unsupported();
        ReadScan(scan, start, last, high, low);
        return false;
    }

    private void ReadScan(Plane[] scan, int start, int last, int high, int low)
    {
        int h = planes[0].H, v = planes[0].V;
        int columns = (width + 8 * h - 1) / (8 * h), rows = (height + 8 * v - 1) / (8 * v);
        bool single = scan.Length == 1;
        foreach (var p in scan)
        {
            if (p.Coefficients.Length != 0) continue;
            p.Columns = columns * p.H;
            p.Coefficients = new short[checked(64 * p.Columns * rows * p.V)];
        }
        // Non-interleaved scans omit the dummy blocks at the right and bottom of the MCU grid.
        if (single)
        {
            columns = (width * scan[0].H + 8 * h - 1) / (8 * h);
            rows = (height * scan[0].V + 8 * v - 1) / (8 * v);
        }

        int mcu = 0, reset = 0;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            if (restart != 0 && mcu == restart)
            {
                if (eobRun != 0 || Next() != 255) throw Invalid();
                int marker = Next();
                while (marker == 255) marker = Next();
                if (marker != 0xd0 + (reset++ & 7)) throw Invalid();
                remaining = mcu = 0;
                foreach (var p in scan) p.Predictor = 0;
            }
            mcu++;
            foreach (var p in scan)
            {
                int nx = single ? 1 : p.H, ny = single ? 1 : p.V;
                for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int offset = ((y * ny + j) * p.Columns + x * nx + i) * 64;
                    var block = p.Coefficients.AsSpan(offset, 64);
                    if (start == 0)
                    {
                        if (high == 0)
                        {
                            p.Predictor += Amplitude(Symbol(p.Dc));
                            block[0] = Coefficient(p.Predictor << low);
                        }
                        else block[0] = (short)((ushort)block[0] | (Bits(1) << low));
                    }
                    if (last > 0) ReadAc(block, p.Ac, Math.Max(1, start), last, high != 0, low);
                }
            }
        }
        if (remaining > 7 || eobRun != 0) throw Invalid();
        remaining = 0;
    }

    private static short Coefficient(int value) =>
        value is < short.MinValue or > short.MaxValue ? throw Invalid() : (short)value;

    private void ReadAc(Span<short> block, PrefixCodes table, int k, int last, bool refine, int low)
    {
        int bit = 1 << low;
        var order = JpegEncoder.ZigZag;
        while (k <= last && eobRun == 0)
        {
            int symbol = Symbol(table);
            int zeros = symbol >> 4, size = symbol & 15;
            if (size == 0 && zeros < 15)
            {
                if (!progressive && zeros != 0) throw Invalid();
                eobRun = (1 << zeros) + Bits(zeros);
                break;
            }
            if (size > 10 || (refine && size > 1)) throw Invalid();
            int value = Amplitude(size) * bit;
            // Refinement bits for existing non-zero coefficients are interleaved
            // with runs of still-zero coefficients. ZRL consumes exactly 16 zeros.
            while (true)
            {
                if (k > last) throw Invalid();
                ref short coefficient = ref block[order[k++]];
                if (refine && coefficient != 0) Refine(ref coefficient, bit);
                else if (zeros-- == 0)
                {
                    coefficient = Coefficient(value);
                    break;
                }
            }
        }
        if (eobRun == 0) return;
        eobRun--;
        if (refine)
            for (; k <= last; k++)
            {
                ref short coefficient = ref block[order[k]];
                if (coefficient != 0) Refine(ref coefficient, bit);
            }
    }

    private void Refine(ref short value, int bit)
    {
        if (Bits(1) != 0 && (value & bit) == 0)
            value = Coefficient(value + (value > 0 ? bit : -bit));
    }

    private RgbaImage FinishScans()
    {
        if (scanCount == 0) throw Invalid();
        int h = planes[0].H, v = planes[0].V;
        var block = new int[64];
        foreach (var p in planes)
        {
            if (p.Precision[0] == 0) throw Invalid();
            p.Allocate(width, height, h, v);
            for (int i = 0; i < p.Coefficients.Length; i += 64)
            {
                for (int k = 0; k < 64; k++) block[k] = p.Coefficients[i + k];
                JpegEncoder.DecodeBlock(block, p.Quantizer);
                p.Store(block, i / 64 % p.Columns * 8, i / 64 / p.Columns * 8);
            }
            p.Coefficients = [];
        }
        return Render(h, v);
    }

    private void WriteDirectColour(byte[] output, int sx, int sy, int offset, int rows)
    {
        for (int y = offset; y < offset + rows; y++)
        for (int x = 0; x < width; x++)
        {
            int i = y * width + x, p = (i - offset * width) * 4;
            int a = planes[0].Data[i], b = planes[1].Sample(x, y, sx, sy), c = planes[2].Sample(x, y, sx, sy);
            if (planes.Length == 3)
            {
                output[p] = (byte)a;
                output[p + 1] = (byte)b;
                output[p + 2] = (byte)c;
            }
            else
            {
                int k = planes[3].Data[i];
                if (adobe == 2)
                {
                    JpegEncoder.WritePixel(output, p, a, b, c);
                    a = 255 - output[p];
                    b = 255 - output[p + 1];
                    c = 255 - output[p + 2];
                }
                else if (adobe < 0)
                {
                    a = 255 - a;
                    b = 255 - b;
                    c = 255 - c;
                    k = 255 - k;
                }
                if (PreserveInks)
                {
                    output[p] = (byte)(255 - a);
                    output[p + 1] = (byte)(255 - b);
                    output[p + 2] = (byte)(255 - c);
                    output[p + 3] = (byte)(255 - k);
                    continue;
                }
                output[p] = (byte)((a * k + 127) / 255);
                output[p + 1] = (byte)((b * k + 127) / 255);
                output[p + 2] = (byte)((c * k + 127) / 255);
            }
            output[p + 3] = 255;
        }
    }
}
