// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image;

// Keep the direct single-scan path. Multi-scan input needs coefficients until EOI.
internal sealed partial class JpegDecoder(byte[] file)
{
    private int pos = 2;
    private int remaining;
    private int current;
    private int restart;
    private int width, height;
    private readonly byte[][] tables = new byte[4][];
    private readonly PrefixCodes[] codes = new PrefixCodes[20];
    private Plane[] planes = [];

    private static InvalidDataException Invalid() => new("Invalid JPEG image.");
    private static NotSupportedException Unsupported() => new("Unsupported JPEG profile. Supply a custom decoder.");
    private int Next() => pos < file.Length ? file[pos++] : throw Invalid();
    private int Word() => Next() * 256 + Next();

    private CodecReader? reader;

    internal RgbaImage Decode() => Header() ?? Scan();

    // A direct scan leaves the entropy reader ready for either full or banded decoding.
    private RgbaImage? Header()
    {
        while ((reader?.Next() ?? Next()) == 255)
        {
            var marker = reader?.Next() ?? Next();
            while (marker == 255) marker = reader?.Next() ?? Next();
            if (marker == 0xd9)
            {
                if (reader != null) throw Invalid();
                return FinishScans();
            }
            if (reader != null)
            {
                pos = 0;
                reader.Fill(file, 0, 2);
            }
            var length = Word() - 2;
            if (length < 0 || length > file.Length - pos) throw Invalid();
            var end = pos + length;
            reader?.Fill(file, pos, length);
            switch (marker)
            {
                case 0xc0 or 0xc1 or 0xc2:
                    if (planes.Length != 0) throw Invalid();
                    progressive = marker == 0xc2;
                    if (Next() != 8) throw Unsupported();
                    height = Word();
                    width = Word();
                    var count = Next();
                    if (height == 0 || width == 0 || (long)height * width > 64 * 1024 * 1024) throw Invalid();
                    if (count is not (1 or 3 or 4)) throw Unsupported();
                    planes = new Plane[count];
                    for (var i = 0; i < count; i++)
                    {
                        var id = Next();
                        var sampling = Next();
                        var table = Next();
                        if (table >= 4) throw Invalid();
                        for (int j = 0; j < i; j++) if (planes[j].Id == id) throw Invalid();
                        if (sampling is not (17 or 18 or 33 or 34 or 65)) throw Unsupported();
                        if (count == 1) sampling = 17;
                        if (i is 1 or 2 && sampling != 17) throw Unsupported();
                        if (i == 3 && sampling != (planes[0].H * 16 + planes[0].V)) throw Unsupported();
                        planes[i] = new Plane(id, sampling >> 4, sampling & 15, table);
                    }
                    break;
                case 0xdb:
                    while (pos < end)
                    {
                        var index = Next();
                        if (index >= 4) throw Unsupported();
                        var table = tables[index] = new byte[64];
                        for (var i = 0; i < 64; i++)
                        {
                            int q = Next();
                            if (q == 0) throw Invalid();
                            table[JpegEncoder.ZigZag[i]] = (byte)q;
                        }
                    }
                    break;
                case 0xc4:
                    while (pos < end)
                    {
                        var index = Next();
                        if (index >= 20 || (index & 15) > 3 || end - pos < 16) throw Invalid();
                        var counts = file.AsSpan(pos, 16);
                        pos += 16;
                        var n = 0;
                        foreach (var size in counts) n += size;
                        if (n > end - pos || n > 256) throw Invalid();
                        codes[index] = new PrefixCodes(counts, file.AsSpan(pos, n));
                        pos += n;
                    }
                    break;
                case 0xdd: restart = Word(); break;
                case 0xee:
                    if (length >= 12 && file.AsSpan(pos, 5).SequenceEqual("Adobe"u8)) adobe = file[pos + 11];
                    pos = end;
                    break;
                case 0xda:
                    if (planes.Length == 0 || length < 6) throw Invalid();
                    if (ReadScanHeader(end)) return null;
                    continue;
                case >= 0xe0 and <= 0xef or 0xfe: pos = end; break;
                default: throw Unsupported();
            }
            if (pos != end) throw Invalid();
        }
        throw Invalid();
    }

    // Keep at most 23 pending bits and stop before a marker, including restart markers.
    private void Refill()
    {
        if (reader != null)
        {
            while (remaining < 16)
            {
                int value = reader.Peek();
                if (value == 255)
                {
                    if (reader.Peek(1) != 0) break;
                    reader.Next();
                }
                reader.Next();
                current = (current << 8) | value;
                remaining += 8;
            }
            return;
        }
        while (remaining < 16 && pos < file.Length)
        {
            var b = file[pos];
            if (b == 255)
            {
                if (pos + 1 == file.Length || file[pos + 1] != 0) break;
                pos++;
            }
            pos++;
            current = (current << 8) | b;
            remaining += 8;
        }
    }

    private int Symbol(PrefixCodes tree)
    {
        if (remaining < 16) Refill();
        var prefix = remaining >= 16 ? current >> (remaining - 16) : current << (16 - remaining);
        prefix &= 65535;
        int entry = tree.Lookup[prefix >> (16 - PrefixCodes.Lookahead)];
        if (entry == 0) entry = tree.LongCode(prefix);
        remaining -= entry & 31;
        if (remaining < 0) throw Invalid();
        return entry >> 5;
    }

    private int Amplitude(int n)
    {
        if (n == 0) return 0;
        if (n > 11) throw Invalid();
        if (remaining < n) Refill();
        remaining -= n;
        if (remaining < 0) throw Invalid();
        var mask = (1 << n) - 1;
        var value = (current >> remaining) & mask;
        return value < (1 << (n - 1)) ? value - mask : value;
    }

    private RgbaImage Scan()
    {
        var sx = planes[0].H;
        var sy = planes[0].V;
        foreach (var plane in planes) plane.Allocate(width, height, sx, sy);
        var block = new int[64];
        int mcu = 0, reset = 0;
        for (var top = 0; top < height; top += sy * 8)
            ScanRow(sx, sy, top, block, ref mcu, ref reset);
        if (Word() != 0xffd9) throw Invalid();
        return Render(sx, sy);
    }

    private void ScanRow(int sx, int sy, int top, int[] block, ref int mcu, ref int reset)
    {
        for (var left = 0; left < width; left += sx * 8)
        {
            if (restart != 0 && mcu == restart)
            {
                if ((reader?.Marker() ?? Word()) != 0xffd0 + (reset++ & 7)) throw Invalid();
                remaining = mcu = 0;
                foreach (var p in planes) p.Predictor = 0;
            }
            mcu++;
            foreach (var p in planes)
            for (var row = 0; row < p.V; row++)
            for (var col = 0; col < p.H; col++)
            {
                p.Predictor += Amplitude(Symbol(p.Dc));
                var code = Symbol(p.Ac);
                var x = left * p.H / sx + col * 8;
                var y = top * p.V / sy + row * 8;
                if (code == 0)
                {
                    // With only DC, both passes of the integer IDCT yield one constant.
                    var dc = 128 + ((p.Predictor * tables[p.Table][0] + 4) >> 3);
                    p.Fill((byte)Math.Clamp(dc, 0, 255), x, y);
                    continue;
                }
                Array.Clear(block);
                // Baseline scans need no coefficient storage across scans.
                // Apply the quantizer as symbols arrive, skipping zero runs.
                var table = tables[p.Table];
                block[0] = p.Predictor * table[0];
                for (var k = 1; ; k++)
                {
                    k += code >> 4;
                    if (k >= 64) throw Invalid();
                    int index = JpegEncoder.ZigZag[k];
                    block[index] = Amplitude(code & 15) * table[index];
                    if (k == 63 || (code = Symbol(p.Ac)) == 0) break;
                }
                JpegEncoder.InverseBlock(block);
                p.Store(block, x, y);
            }
        }
    }

    // One look-ahead MCU row and one preceding row preserve vertical
    // triangle interpolation. A horizontal-only scan needs no overlap.
    internal void ReadBands(CodecReader input, ImageDecodeLimits limits, Action<RgbaImage, int, int> emit)
    {
        reader = input;
        if (reader.Marker() != 0xffd8) throw Invalid();
        Header();
        limits.Check(width, height);
        int sx = planes[0].H, sy = planes[0].V;
        int rows = sy * 8, capacity = sy == 1 ? rows : 3 * rows;
        foreach (var plane in planes) plane.Allocate(width, capacity, sx, sy);
        int mcu = 0, reset = 0, start = 0, loaded = 0;
        var block = new int[64];
        var band = new RgbaImage(width, Math.Min(rows, height));
        for (int first = 0; first < height; first += rows)
        {
            int target = Math.Min(height, first + rows * sy);
            while (loaded < target)
            {
                ScanRow(sx, sy, loaded - start, block, ref mcu, ref reset);
                loaded += rows;
            }
            foreach (var plane in planes) plane.SetHeight(Math.Min(capacity, height - start), sy);
            if (height - first < band.Height) band = new RgbaImage(width, height - first);
            RenderBand(band, sx, sy, first - start);
            emit(band, first, height);
            if (sy == 1 || first > 0)
            {
                if (sy != 1)
                    foreach (var plane in planes) plane.Slide();
                start += rows;
            }
        }
        if (input.Marker() != 0xffd9) throw Invalid();
    }

    private RgbaImage Render(int sx, int sy)
    {
        var output = new RgbaImage(width, height);
        RenderBand(output, sx, sy, 0);
        return output;
    }

    private void RenderBand(RgbaImage output, int sx, int sy, int offset)
    {
        if (planes.Length == 4 || (planes.Length == 3 && (adobe == 0 ||
            (adobe < 0 && planes[0].Id == 'R' && planes[1].Id == 'G' && planes[2].Id == 'B'))))
        {
            WriteDirectColour(output.Buffer, sx, sy, offset, output.Height);
            return;
        }
        if (planes.Length == 3 && sx == 1 && sy == 1)
        {
            JpegEncoder.WritePlanes(output.Buffer, planes[0].Data, planes[1].Data, planes[2].Data);
            return;
        }
        for (var y = offset; y < offset + output.Height; y++)
        for (var x = 0; x < width; x++)
        {
            var i = y * width + x;
            var cb = planes.Length == 1 ? 128 : planes[1].Sample(x, y, sx, sy);
            var cr = planes.Length == 1 ? 128 : planes[2].Sample(x, y, sx, sy);
            JpegEncoder.WritePixel(output.Buffer, (i - offset * width) * 4, planes[0].Data[i], cb, cr);
        }
    }

    private sealed class Plane(int id, int h, int v, int table)
    {
        internal readonly int Id = id, H = h, V = v, Table = table;
        internal PrefixCodes Dc = null!, Ac = null!;
        internal int Predictor;
        internal byte[] Quantizer = [];
        internal short[] Coefficients = [];
        internal int Columns;
        // Zero means unseen. Otherwise store one plus the last transmitted bit position.
        internal readonly byte[] Precision = new byte[64];
        internal byte[] Data = [];
        private int width, height;

        internal void Allocate(int w, int h, int sx, int sy)
        {
            width = (w * H + sx - 1) / sx;
            height = (h * V + sy - 1) / sy;
            Data = new byte[width * height];
        }

        internal void SetHeight(int rows, int sy) => height = (rows * V + sy - 1) / sy;

        internal void Slide() => Data.AsSpan(width * V * 8).CopyTo(Data);

        internal void Fill(byte value, int left, int top)
        {
            var count = Math.Min(8, width - left);
            if (count <= 0) return;
            for (var y = top; y < top + 8 && y < height; y++) Data.AsSpan(y * width + left, count).Fill(value);
        }

        internal void Store(int[] block, int left, int top)
        {
            for (var y = 0; y < 8 && top + y < height; y++)
            for (var x = 0; x < 8 && left + x < width; x++)
                Data[(top + y) * width + left + x] = (byte)block[y * 8 + x];
        }

        // Triangle upsampling as in jpeg-decoder 0.3.1.
        internal int Sample(int x, int y, int sx, int sy)
        {
            if (sx == 1 && sy == 1) return Data[y * width + x];
            var col = x / sx;
            var row = y / sy;
            if (sx == 4) return Data[row * width + col];
            var adjacent = sx == 1 ? col : Math.Clamp(col + ((x & 1) == 0 ? -1 : 1), 0, width - 1);
            var other = sy == 1 ? row : Math.Clamp(row + ((y & 1) == 0 ? -1 : 1), 0, height - 1);
            var near = 3 * Data[row * width + col] + Data[other * width + col];
            var far = 3 * Data[row * width + adjacent] + Data[other * width + adjacent];
            return (3 * near + far + 8) >> 4;
        }
    }
}
