using System.Text;

namespace Dnet.Image;

internal static class TiffMetadata
{
    internal static string? Text(ReadOnlySpan<byte> exif, int tag, bool camera)
    {
        if (exif.IsEmpty) return null;
        try
        {
            var directory = new TiffDirectory(exif);
            if (camera)
            {
                int offset = directory.Value(34665, 0);
                if (offset == 0) return null;
                directory = new TiffDirectory(exif, offset);
            }
            var field = directory.Field(tag);
            if (field.Type != 2 || field.Bytes.Length > 65536) return null;
            var text = field.Bytes;
            int nul = text.IndexOf((byte)0);
            if (nul >= 0) text = text[..nul];
            return text.IsEmpty ? null : Encoding.UTF8.GetString(text);
        }
        catch (InvalidDataException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    // Extract only photographic tags. Image offsets, thumbnails and private
    // directories must never carry references into the source file.
    internal static byte[] Extract(ReadOnlySpan<byte> file, TiffDirectory page, int limit)
    {
        using var output = new MemoryStream();
        output.Write(file[..8]);
        var entries = new TiffEntries(page.Little);
        int remaining = limit;
        Copy(file, page, entries, output, 0, ref remaining);
        if (entries.Count == 0) return [];
        int start = entries.Write(output);
        if (output.Length > limit) throw TooLarge();
        entries.Set32(output.GetBuffer().AsSpan(4), start);
        return output.ToArray();
    }

    internal static void Embed(ReadOnlySpan<byte> exif, TiffEntries entries, MemoryStream output)
    {
        if (exif.IsEmpty) return;
        var root = new TiffDirectory(exif);
        if (root.Next != 0) throw new NotSupportedException("Remove the EXIF thumbnail before embedding metadata in TIFF.");
        int budget = exif.Length;
        Copy(exif, root, entries, output, 0, ref budget, strict: true);
    }

    private static InvalidDataException TooLarge() => new("TIFF metadata exceeds its limit.");

    private static void Copy(ReadOnlySpan<byte> file, TiffDirectory source, TiffEntries destination, MemoryStream output,
        int group, ref int remaining, bool strict = false)
    {
        bool exif = false, gps = false, interop = false;
        for (int i = 0; i < source.Count; i++)
        {
            int tag = source.Tag(i);
            if ((group == 0 && tag is 34665 or 34853) || (group == 34665 && tag == 40965))
            {
                if (tag == 34665 && exif || tag == 34853 && gps || tag == 40965 && interop) throw TiffDirectory.Invalid();
                exif |= tag == 34665;
                gps |= tag == 34853;
                interop |= tag == 40965;
                int pointer = source.Value(tag);
                if (pointer < 8) throw TiffDirectory.Invalid();
                var nested = new TiffDirectory(file, pointer);
                var child = new TiffEntries(source.Little);
                Copy(file, nested, child, output, tag, ref remaining, strict);
                if (child.Count != 0) destination.Long(tag, child.Write(output));
                continue;
            }

            // MakerNote contains vendor-specific offsets that cannot safely be rebased.
            if (group == 0 && tag is not (269 or 270 or 271 or 272 or 274 or 282 or 283 or 296 or 305 or 306 or 315 or 316 or 318 or 319 or 529 or 530 or 531 or 532 or 33432)
                || group != 0 && tag is 273 or 279 or 324 or 325 or 330 or 513 or 514 or 37500)
            {
                if (strict) throw new NotSupportedException("The EXIF packet contains a field that cannot be relocated to TIFF.");
                continue;
            }
            var field = source.At(i);
            if (field.Bytes.Length > remaining) throw TooLarge();
            remaining -= field.Bytes.Length;
            destination.Add(tag, field.Type, field.Count, field.Bytes.ToArray());
        }
    }
}
