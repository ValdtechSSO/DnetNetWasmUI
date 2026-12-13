using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Dnet.Image;
using Dnet.Image.Advanced;
using Dnet.Image.ModernFormats;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int Width = 3840, Height = 2160, BlockRows = 8, Rounds = 5;
var input = CreateFixture();
if (args is ["--fixture", var outputPath])
{
    File.WriteAllBytes(outputPath, input);
    return;
}
var measurements = new (string Name, Action Run)[]
{
    ("Document to byte[]", () => GC.KeepAlive(Document())),
    ("Stream to byte[]", () => GC.KeepAlive(Buffered())),
    ("Stream to null", () => StreamTo(Stream.Null))
};

Console.WriteLine($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.RuntimeIdentifier}");
Console.WriteLine($"RGBA16 {Width}x{Height}, {Width * Height * 8:N0} raw bytes, {input.Length:N0} input PNG bytes");
Console.WriteLine($"Rows per block {BlockRows}, {Rounds} timed passes per case");

// Warm up each path, check all samples, and report encoded sizes outside the timed region.
Verify("Document", Document());
Verify("Stream", Buffered());
StreamTo(Stream.Null);

var times = new double[measurements.Length, Rounds];
var allocations = new long[measurements.Length, Rounds];
for (int round = 0; round < Rounds; round++)
    for (int step = 0; step < measurements.Length; step++)
    {
        int i = (step + round) % measurements.Length;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        measurements[i].Run();
        times[i, round] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        allocations[i, round] = GC.GetAllocatedBytesForCurrentThread() - before;
    }

for (int i = 0; i < measurements.Length; i++)
{
    var ms = Enumerable.Range(0, Rounds).Select(r => times[i, r]).ToArray();
    var bytes = Enumerable.Range(0, Rounds).Select(r => allocations[i, r]).ToArray();
    Console.WriteLine($"{measurements[i].Name,-20} median {ms.Order().ElementAt(Rounds / 2),8:F1} ms" +
        $"  {bytes.Order().ElementAt(Rounds / 2),13:N0} bytes allocated");
    Console.WriteLine($"  ms  {string.Join("  ", ms.Select(t => t.ToString("F1")))}");
    Console.WriteLine($"  B   {string.Join("  ", bytes)}");
}

byte[] Document() => ImageDocument16.Load(input).Encode(ImageFileFormat.Png);

void StreamTo(Stream output)
{
    using var source = new MemoryStream(input, writable: false);
    ImageStreaming.TransformPng16(source, output, blockRows: BlockRows);
}

byte[] Buffered()
{
    using var output = new MemoryStream();
    StreamTo(output);
    return output.ToArray();
}

static byte[] CreateFixture()
{
    var samples = new ushort[Width * Height * 4];
    for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int p = (y * Width + x) * 4;
            samples[p] = (ushort)(x * 17);
            samples[p + 1] = (ushort)(y * 30);
            samples[p + 2] = (ushort)((x + y) * 11);
            samples[p + 3] = (ushort)(x / 64 % 8 == 0 ? 0 : 65535 - y * 13);
        }
    return new ImageDocument16([new ImageFrame16(samples, Width, Height)]).Encode(ImageFileFormat.Png);
}

void Verify(string label, byte[] png)
{
    var decoded = ImageDocument16.Load(png);
    if (decoded.Width != Width || decoded.Height != Height || decoded.BitDepth != 16 ||
        !decoded[0].Pixels.SequenceEqual(ImageDocument16.Load(input)[0].Pixels))
        throw new InvalidDataException($"{label} changed the 16-bit image.");
    Console.WriteLine($"{label} output {png.Length:N0} bytes, all RGBA16 samples match.");
}
