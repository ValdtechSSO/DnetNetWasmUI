using System.Buffers.Binary;
using System.IO.Compression;
using static Dnet.Docling.PdfSyntax;

namespace Dnet.Docling;

// Conversion for ordinary PDF image streams. PNG uses the same
// per-row predictor bytes as PDF predictors 10–15.
internal static class PdfImage
{
    internal static PdfColorSpace? Space(object? space, Func<object?, PdfColorSpace?> colorSpace) =>
        colorSpace(space is List<object> values && values is ["/Indexed",var basis,string,_] ? basis : space);

    internal static DocumentImage? Decode(Dict dict, int index, Func<Dict, ReadOnlyMemory<byte>> read,
        Func<object?, object?> resolve, PdfColorSpace? basis, PdfIntent intent = PdfIntent.Relative, int ink = 0, byte[]? opacity = null)
    {
        bool stencil = dict.Get("/ImageMask") is "true";
        if (stencil) basis = PdfColorSpace.Gray;
        if (basis == null || !int.TryParse(dict.Get("/BitsPerComponent") as string ?? (stencil ? "1" : ""),out int bits) ||
            bits is not (1 or 2 or 4 or 8 or 16) || stencil && bits != 1 ||
            !int.TryParse(dict.Get("/Width") as string, out int width) || width <= 0 ||
            !int.TryParse(dict.Get("/Height") as string, out int height) || height <= 0 ||
            (long)width * height > 16_000_000) return null;
        var space = resolve(dict.Get("/ColorSpace"));
        byte[]? palette = null;
        if (space is List<object> colors && colors is ["/Indexed", _, string last, var lookup])
        {
            if (resolve(dict.Get("/Decode")) is { } decode &&
                (decode is not List<object> range || range is not [string low, string high] ||
                 !double.TryParse(low, System.Globalization.CultureInfo.InvariantCulture, out double min) || min != 0 ||
                 PdfText.Number(high) != (1<<bits)-1)) return null;
            if (!int.TryParse(last, out int max) || max is < 0 or > 255) return null;
            palette = Palette(basis, max + 1, resolve(lookup), read, intent);
            if (palette == null) return null;
        }
        var color = palette != null ? PdfColorSpace.Gray : basis;
        int channels = color.Components;
        bool inverse = false;
        if (palette == null && resolve(dict.Get("/Decode")) is { } mapping)
        {
            if (mapping is not List<object> values || values.Count != 2*channels) return null;
            inverse = channels == 1 && values is ["1","0"];
            for (int i = 0; !inverse && i < values.Count; i++)
                if (PdfText.Number(values[i] as string) != i%2) return null;
        }
        // A color key is expressed in the original sample domain, before
        // Decode, palette lookup, bit-depth reduction and ICC conversion.
        int[]? key = null;
        if (!stencil && resolve(dict.Get("/SMask")) is not Dict &&
            resolve(dict.Get("/Mask")) is List<object> ranges && ranges.Count == channels*2)
        {
            key = new int[ranges.Count];
            for (int i = 0; i < key.Length; i++)
            {
                if (!int.TryParse(resolve(ranges[i]) as string,out int value) || value < 0 || value >= (1<<bits) ||
                    i%2 == 1 && value < key[i-1]) { key = null; break; }
                key[i] = value;
            }
        }
        if (opacity != null && (opacity.Length != width*height || bits != 8 || channels is not (1 or 3))) return null;
        bool rgba = stencil || key != null || opacity != null;
        bool predictor = false;
        object? parameters = resolve(dict.Get("/DecodeParms"));
        if (parameters is List<object> { Count: > 0 } chain) parameters = resolve(chain[^1]);
        if (parameters is Dict parms && parms.Get("/Predictor") is string code && code != "1")
        {
            if (!int.TryParse(code, out int value) || value is not (2 or >= 10 and <= 15)) return null;
            predictor = value != 2;
        }
        int stride = (width * channels * bits+7)/8;
        var pixels = read(dict).Span;
        if (pixels.Length != height * (stride + (predictor ? 1 : 0))) return null;
        if (parameters is Dict tiff && tiff.Get("/Predictor") is "2")
            pixels = UndoTiff(pixels,width,channels,bits);
        using var output = new MemoryStream();
        PngHeader(output,width,height,(byte)(rgba ? 6 : palette != null ? 3 : channels == 1 ? 0 : 2));
        if (palette != null && !rgba) Chunk(output, "PLTE"u8, palette);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Fastest, true))
        {
            if (rgba || color.Profiled || channels == 4 || bits != 8 || inverse)
            {
                var row = new byte[width * (rgba ? 4 : channels == 1 ? 1 : 3)];
                var unpacked = bits == 8 ? null : new byte[width*channels];
                var previous = predictor ? new byte[stride] : null;
                var current = predictor ? new byte[stride] : null;
                for (int y = 0; y < height; y++)
                {
                    var source = pixels.Slice(y * (predictor ? stride+1 : stride), predictor ? stride+1 : stride);
                    if (predictor)
                    {
                        if (!Unfilter(source, previous!, current!, (bits*channels+7)/8)) return null;
                        source = current;
                        (previous, current) = (current, previous);
                    }
                    var raw = source;
                    if (unpacked != null)
                    {
                        int max = (1<<bits)-1;
                        for (int i = 0; i < unpacked.Length; i++)
                        {
                            int value = Sample(source,i,bits);
                            if (palette != null && value >= palette.Length/3) return null;
                            unpacked[i] = (byte)(palette == null ? (value*255+max/2)/max : value);
                        }
                        source = unpacked;
                    }
                    for (int x = 0; x < width; x++)
                    {
                        if (opacity != null)
                        {
                            var dst = row.AsSpan(x*4,4);
                            ConvertSample(color,source[(x*channels)..],dst,false,intent);
                            dst[3] = opacity[y*width+x];
                        }
                        else if (stencil)
                        {
                            row[x*4] = (byte)(ink>>16);
                            row[x*4+1] = (byte)(ink>>8);
                            row[x*4+2] = (byte)ink;
                            row[x*4+3] = inverse ? source[x] : (byte)(255-source[x]);
                        }
                        else if (key != null)
                        {
                            bool transparent = true;
                            for (int i = 0; i < channels; i++)
                            {
                                int value = Sample(raw,x*channels+i,bits);
                                if (value < key[i*2] || value > key[i*2+1]) { transparent = false; break; }
                            }
                            var dst = row.AsSpan(x*4,4);
                            if (palette != null)
                            {
                                int offset = source[x]*3;
                                if (offset+3 > palette.Length) return null;
                                palette.AsSpan(offset,3).CopyTo(dst);
                            }
                            else if (inverse) dst[..3].Fill((byte)color.Pack(255-source[x]));
                            else ConvertSample(color,source[(x*channels)..],dst,false,intent);
                            dst[3] = transparent ? (byte)0 : (byte)255;
                        }
                        else if (inverse) row[x] = (byte)color.Pack(255-source[x]);
                        else ConvertSample(color, source[(x*channels)..], row.AsSpan(channels == 1 ? x : x*3), channels == 1, intent);
                    }
                    z.WriteByte(0);
                    z.Write(row);
                }
            }
            else if (predictor) z.Write(pixels);
            else for (int y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(pixels.Slice(y * stride, stride));
            }
        }
        Chunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        Chunk(output, "IEND"u8, []);
        return new("image-" + index + ".png", "image/png", output.ToArray());
    }

    private static int Sample(ReadOnlySpan<byte> row,int index,int bits)
    {
        if (bits == 8) return row[index];
        if (bits == 16) return BinaryPrimitives.ReadUInt16BigEndian(row[(index*2)..]);
        int bit = index*bits;
        return (row[bit/8] >> (8-bits-bit%8)) & ((1<<bits)-1);
    }

    // Keep pixel indices unchanged. Only the small palette needs conversion.
    // DeviceCMYK is approximated without a printer profile.
    private static byte[]? Palette(PdfColorSpace basis, int entries, object? lookup, Func<Dict, ReadOnlyMemory<byte>> read,
        PdfIntent intent)
    {
        int components = basis.Components;
        ReadOnlyMemory<byte> data = lookup switch
        {
            Dict stream when stream.Get("/Filter") is null or "/FlateDecode" or "/Fl" => read(stream),
            string literal when literal.StartsWith('(') && literal.Length <= 1025 => System.Text.Encoding.Latin1.GetBytes(literal[1..]),
            _ => default
        };
        if (data.Length < entries * components) return null;
        var input = data.Span;
        var rgb = new byte[entries * 3];
        for (int i = 0; i < entries; i++)
            ConvertSample(basis, input[(i*components)..], rgb.AsSpan(3*i), false, intent);
        return rgb;
    }

    private static void ConvertSample(PdfColorSpace color, ReadOnlySpan<byte> src, Span<byte> dst, bool gray, PdfIntent intent)
    {
        int rgb = color.Components switch
        {
            1 => color.Pack(src[0]), 3 => color.Pack(src[0],src[1],src[2]),
            _ => color.Pack(src[0],src[1],src[2],src[3],intent)
        };
        dst[0] = (byte)(rgb >> 16);
        if (!gray) { dst[1] = (byte)(rgb >> 8); dst[2] = (byte)rgb; }
    }

    // TIFF predictor 2 adds the previous pixel's corresponding component
    // modulo the source bit depth. Padding bits do not belong to the next row.
    internal static byte[] UndoTiff(ReadOnlySpan<byte> pixels,int width,int channels,int bits)
    {
        int stride = (width*channels*bits+7)/8;
        var data = pixels.ToArray();
        int mask = (1 << bits)-1;
        for (int row = 0; row < data.Length; row += stride)
        for (int i = channels; i < width*channels; i++)
        {
            int at = row+i*bits/8, prev = row+(i-channels)*bits/8;
            if (bits == 16)
            {
                int sum = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at))+
                    BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(prev));
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at),unchecked((ushort)sum));
                continue;
            }
            int shift = 8-bits-i*bits%8, prior = 8-bits-(i-channels)*bits%8;
            int value = ((data[at] >> shift)+(data[prev] >> prior)) & mask;
            data[at] = (byte)((data[at] & ~(mask << shift)) | (value << shift));
        }
        return data;
    }

    // Prediction is defined in the source space, before ICC or CMYK conversion.
    internal static bool Unfilter(ReadOnlySpan<byte> source, ReadOnlySpan<byte> previous, Span<byte> row, int channels)
    {
        int filter = source[0];
        if (filter > 4) return false;
        for (int i = 0; i < row.Length; i++)
        {
            int left = i < channels ? 0 : row[i-channels], up = previous.IsEmpty ? 0 : previous[i];
            int predict = filter switch
            {
                0 => 0, 1 => left, 2 => up, 3 => (left+up)/2,
                _ => Paeth(left, up, previous.IsEmpty || i < channels ? 0 : previous[i-channels])
            };
            row[i] = unchecked((byte)(source[i+1]+predict));
        }
        return true;

        static int Paeth(int a, int b, int c)
        {
            int p = a+b-c, da = Math.Abs(p-a), db = Math.Abs(p-b), dc = Math.Abs(p-c);
            return da <= db && da <= dc ? a : db <= dc ? b : c;
        }
    }

    // A rendered page already owns its RGBA rows. Feed them directly to zlib
    // instead of materializing a second, filtered image the size of the page.
    internal static byte[] PagePng(ReadOnlySpan<byte> pixels,int width,int height)
    {
        int stride = checked(width*4);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed,CompressionLevel.Optimal,true))
        {
            ReadOnlySpan<byte> filter = [0];
            for (int y = 0; y < height; y++)
            {
                z.Write(filter);
                z.Write(pixels.Slice(y*stride,stride));
            }
        }
        // Signature, IHDR, IDAT framing and IEND occupy exactly 57 bytes.
        var png = new byte[checked(57+(int)compressed.Length)];
        using var output = new MemoryStream(png);
        PngHeader(output,width,height,6);
        Chunk(output,"IDAT"u8,compressed.GetBuffer().AsSpan(0,(int)compressed.Length));
        Chunk(output,"IEND"u8,[]);
        return png;
    }

    // ZLibStream can split a single deflate stream over consecutive IDAT
    // chunks. No full-size encoded buffer or seekable destination required.
    private sealed class IdatStream(Stream output) : Stream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (!buffer.IsEmpty) Chunk(output,"IDAT"u8,buffer);
        }

        public override void Write(byte[] buffer,int offset,int count) => Write(buffer.AsSpan(offset,count));
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => output.Flush();
        public override int Read(byte[] buffer,int offset,int count) => throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    internal static void WritePagePng(Stream output,int width,int height,Action<Stream> writeScanlines,bool gray=false)
    {
        PngHeader(output,width,height,gray ? (byte)0 : (byte)6);
        using (var chunks=new IdatStream(output))
        using (var z=new ZLibStream(chunks,CompressionLevel.Optimal))
            writeScanlines(z);
        Chunk(output,"IEND"u8,[]);
    }

    private static void PngHeader(Stream output,int width,int height,byte colorType)
    {
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = colorType;
        Chunk(output, "IHDR"u8, header);
    }

    private static void Chunk(Stream result, ReadOnlySpan<byte> tag, ReadOnlySpan<byte> bytes)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, bytes.Length);
        result.Write(word);
        result.Write(tag);
        result.Write(bytes);
        uint crc = Crc32.Update(uint.MaxValue,tag);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~Crc32.Update(crc,bytes));
        result.Write(word);
    }
}
