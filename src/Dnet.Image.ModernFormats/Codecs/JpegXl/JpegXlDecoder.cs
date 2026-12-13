// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;
using System.Text;
using System.Runtime.Intrinsics;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlDecoder : JpegXlDecodeObserver
{
    private readonly ImageDecodeRequest _request;
    private readonly ImageCodecContext _context;
    private JpegXlStructureParser? _structure;
    private DecodedFrameSink? _sink;
    private PooledBuffer? _row;
    private JpegXlFrameRenderer? _renderer;
    private uint _visibleFrameIndex;

    private PixelFormat _defaultPixelFormat;

    private uint _invisibleFrameIndex;
    private bool _stillFramePending;

    public JpegXlDecoder(ImageDecodeRequest request, ImageCodecContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        _request = request;
        _context = context;
    }

    public override void OnHeaderComplete(JpegXlStructureParser structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        _structure = structure;
        _defaultPixelFormat = structure.DefaultPixelFormat;
        CreateSink(structure.Size);
    }

    private void CreateSink(Size size)
    {
        // The rows are written as RGBA for the gray formats with alpha and 16-bit RGB
        _sink = DecodedFrameSink.Create(_context, _request, ImageFormat.JpegXl, size, _defaultPixelFormat, PixelFormatWidening.GetWidenedFormat(_defaultPixelFormat), _structure!.Metadata.IccProfile);
    }

    public override bool OnFrame(JpegXlStructureParser structure, JpegXlFrameHeader frame, JpegXlToc toc, WebPPayloadBuffer sections)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(toc);
        ArgumentNullException.ThrowIfNull(sections);
        var header = structure.Header;
        var isDisplayed = structure.IsDisplayed(frame);
        var sink = _sink ?? throw new InvalidOperationException("The JPEG XL header was not parsed.");
        if (isDisplayed)
        {
            _visibleFrameIndex++;
            _invisibleFrameIndex = 0;
        }
        else
        {
            _invisibleFrameIndex++;
        }

        var canBeReferenced = JpegXlFrameRenderer.CanBeReferenced(frame);
        if (!isDisplayed && !canBeReferenced && frame.Type != JpegXlFrameHeader.TypeLf)
        {
            // A frame that is neither shown nor referred to by a later frame changes nothing
            JpegXlFrameDecoder.EnsureSupported(frame);
            return true;
        }

        // The pixels of a frame that is decoded without being shown (a reference, an LF frame, a layer), and those a shown
        // frame has beyond the image, are not charged with a frame: a few bytes can describe many of them
        var framePixels = (long)frame.Width * frame.Height;
        var hiddenPixels = isDisplayed ? framePixels - ((long)header.Width * header.Height) : framePixels;
        if (hiddenPixels > 0)
        {
            _context.Tracker.ChargeHiddenPixels(hiddenPixels);
        }

        var duration = header.HasAnimation ? new FrameDuration((long)frame.Duration * header.TicksPerSecondDenominator, header.TicksPerSecondNumerator) : FrameDuration.Zero;
        using (var decoded = JpegXlFrameDecoder.Decode(header, frame, toc, sections.Data, _renderer?.GetLfFrame(frame.LfLevel), _context.Configuration.MaxDegreeOfParallelism, _context.Scope, _context.CancellationToken))
        {
            if (isDisplayed && !PixelFormats.IsFloatingPoint(sink.SourcePixelFormat) && CanWriteSamplesAsStored(header, frame, decoded, canBeReferenced))
            {
                sink.BeginFrame(duration);
                WriteFrame(sink, header, decoded.Modular);
            }
            else
            {
                _renderer ??= new JpegXlFrameRenderer(header, _context.Scope, _context.CancellationToken, _context.Configuration.MaxDegreeOfParallelism);
                using var canvas = _renderer.Render(decoded, frame, isDisplayed, _visibleFrameIndex, _invisibleFrameIndex);
                if (canvas is null)
                    return true;

                sink.BeginFrame(duration);
                WriteCanvas(sink, header, canvas, _renderer.OutputColorChannelCount);
            }
        }

        if (header.HasAnimation)
            return sink.EndImage();

        // The still image ends in OnEnd, after the metadata boxes that follow the codestream
        _stillFramePending = true;
        return true;
    }
    private Span<byte> RentRow(int length)
    {
        if (_row is null || _row.RawBuffer.Length < length)
        {
            _row?.Dispose();
            _row = null;
            _row = _context.Scope.Rent(length, AllocationKind.DecoderState, clear: false);
        }

        return _row.RawBuffer.AsSpan(0, length);
    }
    private static bool CanWriteSamplesAsStored(JpegXlImageHeader header, JpegXlFrameHeader frame, JpegXlDecodedFrame decoded, bool canBeReferenced)
    {
        var isUpsampled = frame.Upsampling != 1 || frame.ExtraChannelUpsampling.Any(factor => factor != 1);
        var isFiltered = frame.RestorationFilter.IsGaborEnabled || frame.RestorationFilter.EpfIterations != 0 || (frame.Flags & (JpegXlFrameHeader.FlagPatches | JpegXlFrameHeader.FlagNoise | JpegXlFrameHeader.FlagSplines)) != 0;
        return !canBeReferenced && !decoded.HasPlanes && !isUpsampled && !isFiltered && !header.IsXybEncoded && !header.IsAlphaPremultiplied && !frame.IsYCbCr && !JpegXlFrameRenderer.NeedsBlending(frame);
    }

    public override void OnEnd(JpegXlStructureParser structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        if (_stillFramePending)
        {
            _stillFramePending = false;
            var sink = _sink!;
            sink.EndImage();
        }
    }

    public override DecodedResult GetResult()
    {
        var structure = _structure ?? throw new InvalidOperationException("The JPEG XL file was not decoded.");
        var header = structure.Header;
        int depth = header.BitDepth.BitsPerSample;
        if (header.AlphaChannelIndex >= 0)
            depth = Math.Max(depth, header.ExtraChannels[header.AlphaChannelIndex].BitDepth.BitsPerSample);
        return _sink!.Build(structure.Metadata, structure.Animation, depth);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _row?.Dispose();
            _row = null;
            _renderer?.Dispose();
            _renderer = null;
            _sink?.Dispose();
            _sink = null;
        }

        base.Dispose(disposing);
    }

    private void WriteFrame(DecodedFrameSink sink, JpegXlImageHeader header, JpegXlModularImage channels)
    {
        var format = sink.SourcePixelFormat;
        var width = (int)header.Width;
        var height = (int)header.Height;
        var bytesPerPixel = PixelFormats.GetBytesPerPixel(format);
        var row = RentRow(checked(width * bytesPerPixel));

        var colorCount = header.ColorChannelCount;
        var alphaIndex = header.AlphaChannelIndex;
        var alpha = alphaIndex >= 0 ? channels.Channels[colorCount + alphaIndex] : null;
        var colorMax = (1 << header.BitDepth.BitsPerSample) - 1;
        var alphaMax = alphaIndex >= 0 ? (1 << header.ExtraChannels[alphaIndex].BitDepth.BitsPerSample) - 1 : 0;
        var is16Bit = PixelFormats.GetBitsPerComponent(format) == 16;
        var targetMax = is16Bit ? ushort.MaxValue : byte.MaxValue;
        var first = channels.Channels[0];
        var second = colorCount == 3 ? channels.Channels[1] : first;
        var third = colorCount == 3 ? channels.Channels[2] : first;

        for (var y = 0; y < height; y++)
        {
            if ((y & 63) == 0)
            {
                _context.CancellationToken.ThrowIfCancellationRequested();
            }

            var a = first.GetRow(y);
            var b = second.GetRow(y);
            var c = third.GetRow(y);
            var alphaRow = alpha is null ? default : alpha.GetRow(y);
            switch (format)
            {
                case PixelFormat.Gray8:
                    for (var x = 0; x < width; x++)
                    {
                        row[x] = (byte)Scale(a[x], colorMax, targetMax);
                    }

                    break;

                case PixelFormat.Gray16:
                {
                    var samples = MemoryMarshal.Cast<byte, ushort>(row);
                    for (var x = 0; x < width; x++)
                    {
                        samples[x] = (ushort)Scale(a[x], colorMax, targetMax);
                    }

                    break;
                }

                case PixelFormat.Rgb24:
                    WriteRgb24Row(a, b, c, colorMax, row);
                    break;

                case PixelFormat.Rgba32:
                    WriteRgba32Row(a, b, c, alphaRow, colorMax, alpha is null ? 0 : alphaMax, row);
                    break;

                default:
                {
                    var samples = MemoryMarshal.Cast<byte, ushort>(row);
                    for (var x = 0; x < width; x++)
                    {
                        samples[x * 4] = (ushort)Scale(a[x], colorMax, targetMax);
                        samples[(x * 4) + 1] = (ushort)Scale(b[x], colorMax, targetMax);
                        samples[(x * 4) + 2] = (ushort)Scale(c[x], colorMax, targetMax);
                        samples[(x * 4) + 3] = alpha is null ? ushort.MaxValue : (ushort)Scale(alphaRow[x], alphaMax, targetMax);
                    }

                    break;
                }
            }

            sink.WriteRow(y, row);
        }
    }

    internal static void WriteRgb24Row(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, int max, Span<byte> row)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated && max == byte.MaxValue)
        {
            // Each pixel packed in an integer, then the fourth byte of each removed: the 16 bytes stored overlap the next pixels,
            // which the next iteration writes
            var indices = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 15, 15, 15, 15);
            for (; x <= red.Length - 4 && (x * 3) + 16 <= row.Length; x += 4)
            {
                var pixels = Pack(red.Slice(x, 4), green.Slice(x, 4), blue.Slice(x, 4), Vector128<int>.Zero);
                Vector128.Shuffle(pixels.AsByte(), indices).CopyTo(row.Slice(x * 3, 16));
            }
        }

        WriteRgb24RowScalar(red, green, blue, max, row, x);
    }

    internal static void WriteRgb24RowScalar(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, int max, Span<byte> row, int start = 0)
    {
        for (var x = start; x < red.Length; x++)
        {
            row[x * 3] = (byte)Scale(red[x], max, byte.MaxValue);
            row[(x * 3) + 1] = (byte)Scale(green[x], max, byte.MaxValue);
            row[(x * 3) + 2] = (byte)Scale(blue[x], max, byte.MaxValue);
        }
    }

    internal static void WriteRgba32Row(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, ReadOnlySpan<int> alpha, int max, int alphaMax, Span<byte> row)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated && max == byte.MaxValue && alphaMax is 0 or byte.MaxValue)
        {
            var opaque = Vector128.Create(byte.MaxValue << 24);
            for (; x <= red.Length - 4; x += 4)
            {
                var pixels = alphaMax == 0
                    ? Pack(red.Slice(x, 4), green.Slice(x, 4), blue.Slice(x, 4), opaque)
                    : Pack(red.Slice(x, 4), green.Slice(x, 4), blue.Slice(x, 4), Clamp(Vector128.Create(alpha.Slice(x, 4))) << 24);
                pixels.AsByte().CopyTo(row.Slice(x * 4, 16));
            }
        }

        WriteRgba32RowScalar(red, green, blue, alpha, max, alphaMax, row, x);
    }

    internal static void WriteRgba32RowScalar(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, ReadOnlySpan<int> alpha, int max, int alphaMax, Span<byte> row, int start = 0)
    {
        for (var x = start; x < red.Length; x++)
        {
            row[x * 4] = (byte)Scale(red[x], max, byte.MaxValue);
            row[(x * 4) + 1] = (byte)Scale(green[x], max, byte.MaxValue);
            row[(x * 4) + 2] = (byte)Scale(blue[x], max, byte.MaxValue);
            row[(x * 4) + 3] = alphaMax == 0 ? byte.MaxValue : (byte)Scale(alpha[x], alphaMax, byte.MaxValue);
        }
    }

    private static Vector128<int> Pack(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, Vector128<int> high)
        => Clamp(Vector128.Create(red)) | (Clamp(Vector128.Create(green)) << 8) | (Clamp(Vector128.Create(blue)) << 16) | high;

    private static Vector128<int> Clamp(Vector128<int> value) => Vector128.Min(Vector128.Max(value, Vector128<int>.Zero), Vector128.Create((int)byte.MaxValue));

    private void WriteCanvas(DecodedFrameSink sink, JpegXlImageHeader header, JpegXlImageBuffer canvas, int colorChannelCount)
    {
        var format = sink.SourcePixelFormat;
        if (header.IsAlphaPremultiplied)
        {
            Unpremultiply(header, canvas, colorChannelCount, PixelFormats.IsFloatingPoint(format));
        }

        if (PixelFormats.IsFloatingPoint(format))
        {
            WriteFloatingPointCanvas(sink, header, canvas, colorChannelCount);
            return;
        }

        var width = canvas.Width;
        var height = canvas.Height;
        var bytesPerPixel = PixelFormats.GetBytesPerPixel(format);
        var row = RentRow(checked(width * bytesPerPixel));
        var is16Bit = PixelFormats.GetBitsPerComponent(format) == 16;
        var targetMax = is16Bit ? ushort.MaxValue : byte.MaxValue;
        var isGrayFormat = PixelFormats.IsGrayscale(format);
        var hasAlphaFormat = PixelFormats.HasAlpha(format);
        var alphaIndex = header.AlphaChannelIndex;
        var alphaChannel = alphaIndex >= 0 ? canvas.ColorChannelCount + alphaIndex : -1;

        for (var y = 0; y < height; y++)
        {
            if ((y & 63) == 0)
            {
                _context.CancellationToken.ThrowIfCancellationRequested();
            }

            // A grayscale image has a single color channel: it is replicated when the pixel format has three
            var first = canvas.GetRow(0, y);
            var second = colorChannelCount == 3 ? canvas.GetRow(1, y) : first;
            var third = colorChannelCount == 3 ? canvas.GetRow(2, y) : first;
            var alphaRow = alphaChannel >= 0 ? canvas.GetRow(alphaChannel, y) : default;
            if (is16Bit)
            {
                var samples = MemoryMarshal.Cast<byte, ushort>(row);
                if (isGrayFormat)
                {
                    for (var x = 0; x < width; x++)
                    {
                        samples[x] = (ushort)ToInteger(first[x], targetMax);
                    }
                }
                else
                {
                    for (var x = 0; x < width; x++)
                    {
                        samples[x * 4] = (ushort)ToInteger(first[x], targetMax);
                        samples[(x * 4) + 1] = (ushort)ToInteger(second[x], targetMax);
                        samples[(x * 4) + 2] = (ushort)ToInteger(third[x], targetMax);
                        samples[(x * 4) + 3] = alphaChannel < 0 ? ushort.MaxValue : (ushort)ToInteger(alphaRow[x], targetMax);
                    }
                }
            }
            else if (isGrayFormat)
            {
                for (var x = 0; x < width; x++)
                {
                    row[x] = (byte)ToInteger(first[x], targetMax);
                }
            }
            else
            {
                WriteCanvasRow(first, second, third, alphaRow, hasAlphaFormat, alphaChannel >= 0, row);
            }

            sink.WriteRow(y, row);
        }
    }

    private void Unpremultiply(JpegXlImageHeader header, JpegXlImageBuffer canvas, int colorChannelCount, bool isFloatingPoint)
    {
        for (var y = 0; y < canvas.Height; y++)
        {
            if ((y & 63) == 0)
            {
                _context.CancellationToken.ThrowIfCancellationRequested();
            }

            var alpha = canvas.GetRow(canvas.ColorChannelCount + header.AlphaChannelIndex, y);
            for (var c = 0; c < colorChannelCount; c++)
            {
                var row = canvas.GetRow(c, y);
                for (var x = 0; x < row.Length; x++)
                {
                    if (isFloatingPoint ? alpha[x] != 0 : alpha[x] > 0)
                    {
                        row[x] /= alpha[x];
                    }
                    else if (!isFloatingPoint)
                    {
                        row[x] = 0;
                    }
                }
            }
        }
    }

    private void WriteFloatingPointCanvas(DecodedFrameSink sink, JpegXlImageHeader header, JpegXlImageBuffer canvas, int colorChannelCount)
    {
        var format = sink.SourcePixelFormat;
        var width = canvas.Width;
        var height = canvas.Height;
        var bytesPerPixel = PixelFormats.GetBytesPerPixel(format);
        var row = RentRow(checked(width * bytesPerPixel));
        var alphaIndex = header.AlphaChannelIndex;
        var alphaChannel = alphaIndex >= 0 ? canvas.ColorChannelCount + alphaIndex : -1;

        for (var y = 0; y < height; y++)
        {
            if ((y & 63) == 0)
            {
                _context.CancellationToken.ThrowIfCancellationRequested();
            }

            var first = canvas.GetRow(0, y);
            var second = colorChannelCount == 3 ? canvas.GetRow(1, y) : first;
            var third = colorChannelCount == 3 ? canvas.GetRow(2, y) : first;
            var alphaRow = alphaChannel >= 0 ? canvas.GetRow(alphaChannel, y) : default;
            if (format == PixelFormat.RgbaHalf)
            {
                var samples = MemoryMarshal.Cast<byte, Half>(row);
                for (var x = 0; x < width; x++)
                {
                    samples[x * 4] = (Half)first[x];
                    samples[(x * 4) + 1] = (Half)second[x];
                    samples[(x * 4) + 2] = (Half)third[x];
                    samples[(x * 4) + 3] = alphaChannel < 0 ? Half.One : (Half)alphaRow[x];
                }
            }
            else
            {
                var samples = MemoryMarshal.Cast<byte, float>(row);
                for (var x = 0; x < width; x++)
                {
                    samples[x * 4] = first[x];
                    samples[(x * 4) + 1] = second[x];
                    samples[(x * 4) + 2] = third[x];
                    samples[(x * 4) + 3] = alphaChannel < 0 ? 1f : alphaRow[x];
                }
            }

            sink.WriteRow(y, row);
        }
    }

    internal static void WriteCanvasRow(ReadOnlySpan<float> first, ReadOnlySpan<float> second, ReadOnlySpan<float> third, ReadOnlySpan<float> alpha, bool hasAlphaFormat, bool hasAlpha, Span<byte> row)
    {
        var x = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            // Eight pixels at a time; three-byte pixels are written as two halves of four, the second one over the unused
            // bytes of the first
            var opaque = Vector256.Create(byte.MaxValue << 24);
            var indices = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 15, 15, 15, 15);
            var pixelSize = hasAlphaFormat ? 4 : 3;
            for (; x <= first.Length - 8 && (x * pixelSize) + 32 <= row.Length; x += 8)
            {
                var high = hasAlphaFormat && hasAlpha ? ToByte256(Vector256.Create(alpha.Slice(x, 8))) << 24 : opaque;
                var pixels = ToByte256(Vector256.Create(first.Slice(x, 8))) | (ToByte256(Vector256.Create(second.Slice(x, 8))) << 8) | (ToByte256(Vector256.Create(third.Slice(x, 8))) << 16) | high;
                if (hasAlphaFormat)
                {
                    pixels.AsByte().CopyTo(row.Slice(x * 4, 32));
                }
                else
                {
                    Vector128.Shuffle(pixels.GetLower().AsByte(), indices).CopyTo(row.Slice(x * 3, 16));
                    Vector128.Shuffle(pixels.GetUpper().AsByte(), indices).CopyTo(row.Slice((x * 3) + 12, 16));
                }
            }
        }

        if (Vector128.IsHardwareAccelerated)
        {
            var opaque = Vector128.Create(byte.MaxValue << 24);
            var indices = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 15, 15, 15, 15);
            var pixelSize = hasAlphaFormat ? 4 : 3;
            for (; x <= first.Length - 4 && (x * pixelSize) + 16 <= row.Length; x += 4)
            {
                var high = hasAlphaFormat && hasAlpha ? ToByte(Vector128.Create(alpha.Slice(x, 4))) << 24 : opaque;
                var pixels = ToByte(Vector128.Create(first.Slice(x, 4))) | (ToByte(Vector128.Create(second.Slice(x, 4))) << 8) | (ToByte(Vector128.Create(third.Slice(x, 4))) << 16) | high;
                var bytes = hasAlphaFormat ? pixels.AsByte() : Vector128.Shuffle(pixels.AsByte(), indices);
                bytes.CopyTo(row.Slice(x * pixelSize, 16));
            }
        }

        WriteCanvasRowScalar(first, second, third, alpha, hasAlphaFormat, hasAlpha, row, x);

        // ToInteger for 8-bit samples
        static Vector128<int> ToByte(Vector128<float> value)
        {
            var max = Vector128.Create((float)byte.MaxValue);
            var scaled = (value * max) + Vector128.Create(0.5f);
            var result = Vector128.ConditionalSelect(Vector128.GreaterThanOrEqual(scaled, max).AsInt32(), Vector128.Create((int)byte.MaxValue), Vector128.ConvertToInt32(scaled));
            return Vector128.ConditionalSelect(Vector128.GreaterThan(scaled, Vector128<float>.Zero).AsInt32(), result, Vector128<int>.Zero);
        }

        static Vector256<int> ToByte256(Vector256<float> value)
        {
            var max = Vector256.Create((float)byte.MaxValue);
            var scaled = (value * max) + Vector256.Create(0.5f);
            var result = Vector256.ConditionalSelect(Vector256.GreaterThanOrEqual(scaled, max).AsInt32(), Vector256.Create((int)byte.MaxValue), Vector256.ConvertToInt32(scaled));
            return Vector256.ConditionalSelect(Vector256.GreaterThan(scaled, Vector256<float>.Zero).AsInt32(), result, Vector256<int>.Zero);
        }
    }

    internal static void WriteCanvasRowScalar(ReadOnlySpan<float> first, ReadOnlySpan<float> second, ReadOnlySpan<float> third, ReadOnlySpan<float> alpha, bool hasAlphaFormat, bool hasAlpha, Span<byte> row, int start = 0)
    {
        var channels = hasAlphaFormat ? 4 : 3;
        for (var x = start; x < first.Length; x++)
        {
            row[x * channels] = (byte)ToInteger(first[x], byte.MaxValue);
            row[(x * channels) + 1] = (byte)ToInteger(second[x], byte.MaxValue);
            row[(x * channels) + 2] = (byte)ToInteger(third[x], byte.MaxValue);
            if (hasAlphaFormat)
            {
                row[(x * 4) + 3] = hasAlpha ? (byte)ToInteger(alpha[x], byte.MaxValue) : byte.MaxValue;
            }
        }
    }

    private static int ToInteger(float value, int max)
    {
        if (max > byte.MaxValue)
        {
            var product = ((double)value * max) + 0.5;
            if (!(product > 0))
                return 0;

            return product >= max ? max : (int)product;
        }

        var scaled = (value * max) + 0.5f;
        if (!(scaled > 0))
            return 0;

        return scaled >= max ? max : (int)scaled;
    }

    private static int Scale(int value, int max, int targetMax)
    {
        value = Math.Clamp(value, 0, max);
        return max == targetMax ? value : (int)((((long)value * targetMax) + (max / 2)) / max);
    }
}
