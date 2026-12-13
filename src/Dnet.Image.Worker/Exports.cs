using System;
using Dnet.Image.Advanced;
using System.Runtime.InteropServices.JavaScript;

namespace Dnet.Image.Worker;

// Each dedicated worker owns one AOT instance and handles one band at a time.
public static partial class Exports
{
    private static Transform.LanczosBands? bands;
    private static byte[] input = [], output = [];
    private static RgbaImage? image;
    private static int outputWidth, inputLength;
    private static (int SourceWidth, int SourceHeight, int Width, int Height) dimensions;
    private static BitStream? png;
    private static JpegEncoder? jpeg;
    private static readonly FileParts JpegParts = new();
    private static bool collect;
    private static PngBands? pngBands;
    private static WebPBands? webpBands;
    private static int streamFormat = -1, nextRow, bandHeight;
    private static RgbaImage? strip, lastStrip;

    [JSImport("filePart", "pixels")]
    internal static extern void Part([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> bytes);

    [JSImport("rows", "pixels")]
    private static extern void ReadRows(int first, int count, [JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

    [JSImport("snapshot", "pixels")]
    private static extern void Snapshot([JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> source);

    [JSImport("copy", "pixels")]
    private static extern void Copy([JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

    [JSExport("prepare")]
    public static int[] Prepare(int sourceWidth, int sourceHeight, int width, int height, int step, bool singleWorker, bool encoderOnly)
    {
        var size = (sourceWidth, sourceHeight, width, height);
        if (width <= 0 || height <= 0 || sourceWidth < width || sourceHeight < height ||
            step <= 0 || step > height || (singleWorker && encoderOnly))
            throw new ArgumentException("Invalid resize geometry.");
        if (dimensions != size)
        {
            bands = null;
            dimensions = size;
            png = null;
            pngBands = null;
            webpBands = null;
            strip = lastStrip = null;
            image = null;
        }
        streamFormat = -1;
        outputWidth = width;
        bandHeight = step;
        int bufferLength = checked(width * step * 4);
        collect = singleWorker;
        if (collect) EnsureImage(width, height);
        else if (output.Length < bufferLength) output = new byte[bufferLength];
        if (encoderOnly) return [];
        bands ??= new Transform.LanczosBands(sourceWidth, sourceHeight, width, height);
        int maxRows = 0;
        var ranges = new int[2 * ((height - 1) / step + 1)];
        for (int y = 0, index = 0; y < height; y += step)
        {
            var range = bands.InputRange(y, Math.Min(step, height - y));
            maxRows = Math.Max(maxRows, range.Count);
            ranges[index++] = range.First;
            ranges[index++] = range.Count;
        }
        inputLength = checked(maxRows * sourceWidth * 4);
        return ranges;
    }

    // An encoder-only worker never needs an unscaled input band.
    private static Span<byte> Input(int length)
    {
        if (input.Length < inputLength) input = new byte[inputLength];
        return input.AsSpan(0, length);
    }

    [JSExport("reduce")]
    public static void Reduce(int first, int count, int length)
    {
        var pixels = Input(length);
        Copy(pixels);
        ReduceRows(first, count, pixels);
    }

    private static void ReduceRows(int first, int count, ReadOnlySpan<byte> pixels)
    {
        if (streamFormat >= 0)
        {
            var target = Target(first, count);
            bands!.Reduce(first, count, pixels, target);
            Append(first, count);
        }
        else if (collect) bands!.Reduce(first, count, pixels, image!.Buffer, first);
        else
        {
            bands!.Reduce(first, count, pixels, output);
            Snapshot(output.AsSpan(0, count * outputWidth * 4));
        }
    }

    [JSExport("beginBands")]
    public static int BeginBands(int format, int quality, bool replay, bool retainedBands)
    {
        if (bandHeight <= 0) throw new InvalidOperationException("Prepare the resize first.");
        streamFormat = format;
        nextRow = 0;
        int height = dimensions.Height;
        switch (format)
        {
            case 0:
                pngBands ??= new PngBands(outputWidth, height, png ??= new BitStream());
                pngBands.Start(replay);
                break;
            case 1:
                if (outputWidth > 65535 || height > 65535 || (bandHeight < height && bandHeight % 8 != 0))
                    throw new ArgumentOutOfRangeException(nameof(bandHeight));
                (jpeg ??= new JpegEncoder()).Start(outputWidth, height, Math.Clamp(quality, 1, 100));
                // JPEG consumes a complete MCU strip synchronously. Its
                // private buffer can also serve as the resize destination.
                if (strip?.Height != bandHeight)
                    strip = output.Length == checked(outputWidth * bandHeight * 4)
                        ? RgbaImage.TakeOwnership(output, outputWidth, bandHeight)
                        : new RgbaImage(outputWidth, bandHeight);
                break;
            case 2:
                nextRow = (webpBands ??= new WebPBands(outputWidth, height)).Start(replay, bandHeight, retainedBands);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
        return nextRow;
    }

    private static byte[] Target(int first, int count)
    {
        if (first != nextRow || count <= 0 || count != Math.Min(bandHeight, dimensions.Height - first))
            throw new InvalidOperationException("Out-of-order resize band.");
        if (streamFormat is 0 or 2) return output;
        if (streamFormat != 1) throw new InvalidOperationException("Missing encoder.");
        if (count == bandHeight) return strip!.Buffer;
        if (lastStrip?.Height != count) lastStrip = new RgbaImage(outputWidth, count);
        return lastStrip.Buffer;
    }

    [JSExport("appendBand")]
    public static void AppendBand(int first, int count)
    {
        int stride = outputWidth * 4;
        Copy(Target(first, count).AsSpan(0, count * stride));
        Append(first, count);
    }

    private static void Append(int first, int count)
    {
        if (streamFormat == 0) pngBands!.Append(output.AsSpan(0, count * outputWidth * 4));
        else if (streamFormat == 1)
        {
            jpeg!.Append((count == bandHeight ? strip : lastStrip)!);
            jpeg.FlushTo(JpegParts);
        }
        else if (streamFormat == 2) webpBands!.Append(output.AsSpan(0, count * outputWidth * 4), first);
        nextRow = first + count;
    }

    [JSExport("endBands")]
    public static bool EndBands()
    {
        if (nextRow != dimensions.Height) throw new InvalidOperationException("Incomplete image.");
        int format = streamFormat;
        streamFormat = -1;
        switch (format)
        {
            case 0:
                var bytes = pngBands!.Finish();
                if (bytes.IsEmpty) return false;
                Snapshot(bytes);
                break;
            case 1:
                jpeg!.End();
                jpeg.FlushTo(JpegParts);
                break;
            case 2:
                return webpBands!.Finish();
            default:
                throw new InvalidOperationException("Missing encoder.");
        }
        return true;
    }

    // Same streaming path without postMessage when the browser blocks workers.
    [JSExport("localBand")]
    public static void LocalBand(int first, int count, int sourceFirst, int sourceRows)
    {
        var chunk = Input(checked(sourceRows * dimensions.SourceWidth * 4));
        ReadRows(sourceFirst, sourceRows, chunk);
        ReduceRows(first, count, chunk);
    }

    private static void EnsureImage(int width, int height)
    {
        if (image is null || image.Width != width || image.Height != height)
            image = new RgbaImage(width, height);
    }

    [JSExport("edit")]
    public static void Edit(int width, int height, double exposure, double temperature, int black, int white,
        double gamma, int radius, bool sobel)
    {
        EnsureImage(width, height);
        Copy(image!.Buffer);
        if (exposure != 0 || temperature != 0 || black != 0 || white != 255 || gamma != 1)
        {
            new ImagePipeline8().Exposure(exposure).Temperature(temperature)
                .Levels(checked((byte)black), checked((byte)white), gamma).Apply(image);
        }
        if (radius != 0) Convolution.GaussianBlur(image, radius);
        if (sobel) Convolution.SobelGlobal(image);
        Snapshot(image.Buffer);
    }

    // The same lazy module runs on the page when workers are unavailable.
    [JSExport("localExport")]
    public static void LocalExport(int sourceWidth, int sourceHeight, int width, int height, int format, int quality) =>
        EncodeImage(Transform.ReduceLanczos3(sourceWidth, sourceHeight, width, height, ReadRows), format, quality);

    [JSExport("encode")]
    public static void Encode(int width, int height, int format, int quality)
    {
        EnsureImage(width, height);
        if (!collect) Copy(image!.Buffer);
        EncodeImage(image!, format, quality);
    }

    private static void EncodeImage(RgbaImage frame, int format, int quality)
    {
        // Snapshot synchronously into a transferable JS buffer. No managed
        // view escapes and subsequent edits overwrite all pixels of the frame.
        switch (format)
        {
            case 0:
                frame.ValidateDimensions(int.MaxValue);
                // Bound the initial reservation for highly compressible large inputs.
                int reserve = Math.Min(2 * 1024 * 1024, frame.Buffer.Length);
                Snapshot(PngEncoder.EncodeInto(frame, png ??= new BitStream(), reserve));
                break;
            case 1:
                Snapshot((jpeg ??= new JpegEncoder()).EncodeInto(frame, quality));
                break;
            case 2:
                // The last source band is dead. Reuse its space for the file.
                Snapshot(WebPEncoder.EncodeDisposable(frame, ref input));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }
}
