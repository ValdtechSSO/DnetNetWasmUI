using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Dnet.Image;

internal static class TiffDocument
{
    private static NotSupportedException Unsupported() => new("Unsupported TIFF sample layout or compression.");

    internal static ImageDocument Decode(ReadOnlySpan<byte> file, ImageDecodeLimits limits)
    {
        var pages = new List<ImageFrame>();
        var metadata = Read(file, limits, (data, dir, width, height) =>
        {
            var image = new RgbaImage(width, height);
            DecodePage(data, dir, width, height, limits, image.Buffer, default);
            pages.Add(new ImageFrame(image));
        });
        return new ImageDocument(pages.ToArray(), 1, metadata);
    }

    internal delegate void PageReader(ReadOnlySpan<byte> file, TiffDirectory dir, int width, int height);

    internal static ImageMetadata Read(ReadOnlySpan<byte> file, ImageDecodeLimits limits, PageReader readPage)
    {
        var seen = new HashSet<int>();
        int pages = 0, width = 0, height = 0;
        var metadata = new MetadataReader(limits.MaxMetadataBytes);
        int offset = 0;
        do
        {
            var dir = new TiffDirectory(file, offset);
            if (!seen.Add(dir.Offset)) throw TiffDirectory.Invalid();
            int w = dir.Value(256), h = dir.Value(257);
            limits.Check(w, h, pages + 1);
            if (pages > 0 && (w != width || h != height))
                throw new NotSupportedException("TIFF pages must have the same dimensions.");
            if (dir.Value(274, 1) is < 1 or > 8) throw TiffDirectory.Invalid();
            var xmp = dir.Field(700);
            var icc = dir.Field(34675);
            if (pages == 0)
            {
                metadata.Set(ref metadata.Xmp, xmp.Bytes);
                metadata.Set(ref metadata.Icc, icc.Bytes);
                metadata.Exif = TiffMetadata.Extract(file, dir, metadata.Remaining);
            }
            else
            {
                if (!xmp.Bytes.IsEmpty && !xmp.Bytes.SequenceEqual(metadata.Xmp) ||
                    !icc.Bytes.IsEmpty && !icc.Bytes.SequenceEqual(metadata.Icc))
                    throw new NotSupportedException("TIFF pages have different metadata.");
                var tags = TiffMetadata.Extract(file, dir, limits.MaxMetadataBytes);
                if (tags.Length != 0 && !tags.AsSpan().SequenceEqual(metadata.Exif))
                    throw new NotSupportedException("TIFF pages have different EXIF fields.");
            }
            width = w;
            height = h;
            readPage(file, dir, w, h);
            pages++;
            offset = dir.Next;
        }
        while (offset != 0);
        return metadata.Finish();
    }

    internal static int DecodePage(ReadOnlySpan<byte> file, TiffDirectory dir, int width, int height,
        ImageDecodeLimits limits, Span<byte> rgba8, Span<ushort> rgba16)
    {
        int photo = dir.Value(262), samples = dir.Value(277, 1), compression = dir.Value(259, 1);
        int predictor = dir.Value(317, 1), planar = dir.Value(284, 1);
        int channels = photo == 2 ? 3 : 1;
        if (photo is < 0 or > 3 || samples < channels || samples > channels + 1 ||
            planar is not (1 or 2) || predictor is not (1 or 2) || dir.Value(266, 1) != 1 ||
            compression is not (1 or 5 or 8 or 32946 or 32773)) throw Unsupported();
        var formats = dir.Field(339);
        if (formats.Count > samples) throw TiffDirectory.Invalid();
        for (int i = 0; i < formats.Count; i++)
            if (formats.Index(i) != 1) throw Unsupported();
        var depths = dir.Field(258);
        if (depths.Count > 1 && depths.Count != samples) throw TiffDirectory.Invalid();
        int depth = depths.Count == 0 ? 1 : depths.Index(0);
        for (int i = 1; i < depths.Count; i++)
            if (depths.Index(i) != depth) throw Unsupported();
        if (depth is not (1 or 2 or 4 or 8 or 16) || (depth < 8 && (samples != 1 || predictor != 1))) throw Unsupported();
        var palette = dir.Field(320);
        if (photo == 3 && (samples != 1 || palette.Type != 3 || palette.Count != (3 << depth))) throw TiffDirectory.Invalid();
        bool alpha = samples > channels;
        int extra = dir.Value(338, 0);
        if (extra > 2 || (!alpha && extra != 0)) throw Unsupported();

        bool tiled = dir.Field(324).Count != 0;
        int blockWidth = width, blockHeight = height;
        if (tiled)
        {
            if (dir.Field(273).Count != 0) throw TiffDirectory.Invalid();
            blockWidth = dir.Value(322);
            blockHeight = dir.Value(323);
            if ((blockWidth & 15) != 0 || (blockHeight & 15) != 0) throw TiffDirectory.Invalid();
            // The final tile is fully padded even when only one pixel is visible.
            limits.Check(blockWidth, blockHeight);
        }
        else
        {
            var rows = dir.Field(278);
            if (rows.Count > 1) throw TiffDirectory.Invalid();
            if (rows.Count == 1) blockHeight = (int)Math.Min((uint)height, rows.Number(0));
        }
        if (blockWidth == 0 || blockHeight == 0) throw TiffDirectory.Invalid();
        int planes = planar == 2 ? samples : 1, step = samples / planes;
        int across = (width - 1) / blockWidth + 1;
        int blocks = across * ((height - 1) / blockHeight + 1);
        int stride = (int)(((long)blockWidth * depth * step + 7) / 8);
        var offsets = dir.Field(tiled ? 324 : 273);
        var sizes = dir.Field(tiled ? 325 : 279);
        if (offsets.Count != blocks * planes || sizes.Count != offsets.Count) throw TiffDirectory.Invalid();
        var lzw = compression == 5 ? new RasterCompression.TiffLzw() : null;
        bool wide = !rgba16.IsEmpty;
        var scratch = compression == 1 ? [] : new byte[checked(stride * blockHeight)];
        Span<int> previous = stackalloc int[4];
        for (int s = 0; s < offsets.Count; s++)
        {
            int start = offsets.Index(s), size = sizes.Index(s);
            if (size == 0 || start > file.Length - size) throw TiffDirectory.Invalid();
            int block = s % blocks, plane = s / blocks;
            int left = block % across * blockWidth, y = block / across * blockHeight;
            int columns = Math.Min(blockWidth, width - left), lines = Math.Min(blockHeight, height - y);
            int length = (tiled ? blockHeight : lines) * stride;
            var input = file.Slice(start, size);
            ReadOnlySpan<byte> decoded = input;
            if (compression != 1)
            {
                var target = scratch.AsSpan(0, length);
                if (lzw != null) lzw.Decode(input, target);
                else if (compression == 32773) RasterCompression.PackBits(input, target);
                else RasterCompression.Inflate(input, target);
                decoded = target;
            }
            if (decoded.Length < length) throw TiffDirectory.Invalid();
            for (int line = 0; line < lines; line++)
            {
                var row = decoded.Slice(line * stride, stride);
                previous.Clear();
                int dst = ((y + line) * width + left) * 4;
                // The standard RGBA16 strip and tile layouts need no per-channel conversion.
                if (wide && depth == 16 && step == 4 && predictor == 1 && dir.Little == BitConverter.IsLittleEndian)
                {
                    MemoryMarshal.Cast<byte, ushort>(row[..(columns * 8)]).CopyTo(rgba16[dst..]);
                    continue;
                }
                for (int x = 0; x < columns; x++, dst += 4)
                {
                    if (!alpha)
                    {
                        if (wide) rgba16[dst + 3] = 65535;
                        else rgba8[dst + 3] = 255;
                    }
                    for (int channel = 0; channel < step; channel++)
                    {
                        int index = x * step + channel, mask = (1 << depth) - 1;
                        int sample = depth switch
                        {
                            16 => dir.Little ? ReadUInt16LittleEndian(row[(2 * index)..]) : ReadUInt16BigEndian(row[(2 * index)..]),
                            8 => row[index],
                            _ => (row[index * depth / 8] >> (8 - depth - index * depth % 8)) & mask
                        };
                        if (predictor == 2) previous[channel] = sample = (sample + previous[channel]) & mask;
                        int component = channel + plane;
                        if (photo == 3)
                        {
                            for (int c = 0; c < 3; c++)
                            {
                                int entry = palette.Index(sample + (c << depth));
                                if (wide) rgba16[dst + c] = (ushort)entry;
                                else rgba8[dst + c] = (byte)((entry + 128) / 257);
                            }
                            continue;
                        }
                        if (wide)
                        {
                            ushort code = (ushort)(sample * (65535 / mask));
                            if (component == channels) rgba16[dst + 3] = code;
                            else if (photo == 2) rgba16[dst + component] = code;
                            else rgba16[dst] = rgba16[dst + 1] = rgba16[dst + 2] =
                                photo == 0 ? (ushort)(65535 - code) : code;
                            continue;
                        }
                        byte value = (byte)((sample * 255 + mask / 2) / mask);
                        if (component == channels) rgba8[dst + 3] = value;
                        else if (photo == 2) rgba8[dst + component] = value;
                        else rgba8[dst] = rgba8[dst + 1] = rgba8[dst + 2] =
                            photo == 0 ? (byte)(255 - value) : value;
                    }
                }
            }
        }
        if (extra == 1 && wide)
        {
            for (int i = 0; i < rgba16.Length; i += 4)
            {
                uint a = rgba16[i + 3];
                for (int c = i; c < i + 3; c++)
                    rgba16[c] = a == 0 ? (ushort)0 : (ushort)Math.Min(65535u, (rgba16[c] * 65535u + a / 2) / a);
            }
        }
        else if (extra == 1)
        {
            for (int i = 0; i < rgba8.Length; i += 4)
            {
                int a = rgba8[i + 3];
                for (int c = i; c < i + 3; c++)
                    rgba8[c] = a == 0 ? (byte)0 : (byte)Math.Min(255, (rgba8[c] * 255 + a / 2) / a);
            }
        }
        return photo == 3 || extra == 1 ? 16 : depth;
    }

    internal static byte[] Encode(ImageDocument doc, ImageMetadata metadata)
    {
        if (doc.PlayCount != 1) throw new NotSupportedException("TIFF pages cannot represent animation loops.");
        bool little = metadata.Exif.IsEmpty || metadata.Exif.StartsWith("II*\0"u8);
        using var output = new MemoryStream();
        output.Write(little ? "II*\0\0\0\0\0"u8 : "MM\0*\0\0\0\0"u8);
        int link = 4;
        for (int page = 0; page < doc.FrameCount; page++)
        {
            var frame = doc[page];
            if (frame.Numerator != 0) throw new NotSupportedException("TIFF pages cannot represent animation delays.");
            link = WritePage(output, metadata, little, link, page, doc.Width, doc.Height, 8, frame.Image.Pixels);
        }
        return output.ToArray();
    }

    internal static int WritePage(MemoryStream output, ImageMetadata metadata, bool little, int link,
        int page, int width, int height, byte depth, ReadOnlySpan<byte> pixels)
    {
        var entries = new TiffEntries(little);
        if (page == 0)
        {
            TiffMetadata.Embed(metadata.Exif, entries, output);
            if (!metadata.Xmp.IsEmpty) entries.Add(700, 1, metadata.Xmp.Length, metadata.Xmp.ToArray());
            if (!metadata.Icc.IsEmpty) entries.Add(34675, 7, metadata.Icc.Length, metadata.Icc.ToArray());
        }
        AddRaster(entries, little, width, height, depth, checked((int)output.Position), pixels.Length);
        if (depth == 8 || little == BitConverter.IsLittleEndian) output.Write(pixels);
        else
        {
            var swapped = new byte[width * 8];
            while (!pixels.IsEmpty)
            {
                for (int i = 0; i < swapped.Length; i += 2)
                {
                    swapped[i] = pixels[i + 1];
                    swapped[i + 1] = pixels[i];
                }
                output.Write(swapped);
                pixels = pixels[swapped.Length..];
            }
        }
        int directory = entries.Write(output);
        entries.Set32(output.GetBuffer().AsSpan(link), directory);
        return directory + 2 + entries.Count * 12;
    }

    internal static void AddRaster(TiffEntries entries, bool little, int width, int height, byte depth, int offset, int length)
    {
        entries.Long(256, width);
        entries.Long(257, height);
        entries.Add(258, 3, 4, little ? [depth,0,depth,0,depth,0,depth,0] : [0,depth,0,depth,0,depth,0,depth]);
        entries.Short(259, 1);
        entries.Short(262, 2);
        entries.Long(273, offset);
        entries.Short(277, 4);
        entries.Long(278, height);
        entries.Long(279, length);
        entries.Short(284, 1);
        entries.Short(338, 2);
    }
}
