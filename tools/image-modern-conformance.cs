#:project ../src/Dnet.Image.ModernFormats/Dnet.Image.ModernFormats.csproj
#:property TargetFramework=net10.0

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Dnet.Image.ModernFormats;

// Supply the pinned, locally checked out Meziantou.Framework.Imaging.Fixtures directory.
if (args.Length != 1) throw new ArgumentException("Expected a fixture directory.");
string root = args[0];
using var corpus = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "manifest.json")));
int files = 0, frames = 0, exact = 0, maximum = 0;
int files16 = 0, frames16 = 0, exact16 = 0, maximum16 = 0;
foreach (var entry in corpus.RootElement.GetProperty("fixtures").EnumerateArray())
{
    string id = entry.GetProperty("id").GetString()!;
    if (id.Split('/')[0] is not ("avif" or "heic" or "jxl") || entry.GetProperty("kind").GetString() != "valid")
        continue;
    var bytes = ReadVerified(entry.GetProperty("input"));
    var doc = ModernImage.Decode(bytes);
    var high = ModernImage.Decode16(bytes);
    var reduced = high.ToRgba8();
    if ((high.Width, high.Height, high.FrameCount) != (doc.Width, doc.Height, doc.FrameCount))
        throw new InvalidDataException($"RGBA16 canvas differs in {id}.");
    var expected = entry.GetProperty("expected");
    int orientation = expected.GetProperty("orientation").GetInt32();
    if (doc.FrameCount != expected.GetProperty("frameCount").GetInt32())
        throw new InvalidDataException($"Frame count differs in {id}.");

    int error = 0, error16 = -1;
    for (int i = 0; i < doc.FrameCount; i++)
    {
        var buffer = expected.GetProperty("frames")[i].GetProperty("buffers").EnumerateArray()
            .Single(b => b.GetProperty("layout").GetString() is "rgba8" or "rgba16le");
        int width = buffer.GetProperty("width").GetInt32(), height = buffer.GetProperty("height").GetInt32();
        if ((doc.Width, doc.Height) != (orientation >= 5 ? (height, width) : (width, height)))
            throw new InvalidDataException($"Oriented size differs in {id}.");
        byte[] raw = ReadVerified(buffer);
        if (buffer.GetProperty("compression").GetString() == "gzip")
        {
            using var stream = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress);
            raw = new byte[buffer.GetProperty("byteLength").GetInt32()];
            stream.ReadExactly(raw);
        }
        bool wide = buffer.GetProperty("layout").GetString() == "rgba16le";
        var pixels = doc[i].Image.Pixels;
        if (!reduced[i].Image.Pixels.SequenceEqual(pixels))
            throw new InvalidDataException($"RGBA16 conversion differs in {id} frame {i}.");
        if (wide) frames16++;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int u = orientation is 2 or 3 or 7 or 8 ? width - 1 - x : x;
            int v = orientation is 3 or 4 or 6 or 7 ? height - 1 - y : y;
            int dest = 4 * (orientation >= 5 ? u * height + v : v * width + u);
            for (int c = 0; c < 4; c++)
            {
                int p = 4 * (y * width + x) + c;
                int reference = wide ? BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(2 * p)) : raw[p] * 257;
                if (wide) error16 = Math.Max(error16, Math.Abs(reference - high[i].Pixels[dest + c]));
                int sample = (reference + 128) / 257;
                error = Math.Max(error, Math.Abs(sample - pixels[dest + c]));
            }
        }
        frames++;
    }
    if (error16 >= 0)
    {
        files16++;
        if (error16 == 0) exact16++;
        else Console.WriteLine($"{id} RGBA16 max absolute error {error16}");
        maximum16 = Math.Max(maximum16, error16);
    }
    files++;
    if (error == 0) exact++;
    else Console.WriteLine($"{id} max absolute error {error}");
    maximum = Math.Max(maximum, error);
}
Console.WriteLine($"{files} files, {frames} frames, {exact} byte-exact files, max absolute error {maximum}/255");
Console.WriteLine($"{files16} wide files, {frames16} frames, {exact16} exact files, max absolute error {maximum16}/65535");
return files16 == 75 && frames16 == 99 && exact16 >= 58 && maximum16 <= 1
    && files == 368 && frames == 596 && exact >= 348 && maximum <= 1 ? 0 : 1;

byte[] ReadVerified(JsonElement file)
{
    string path = file.GetProperty("path").GetString()!;
    var bytes = File.ReadAllBytes(Path.Combine(root, path));
    if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != file.GetProperty("sha256").GetString())
        throw new InvalidDataException($"SHA-256 mismatch in {path}.");
    return bytes;
}
