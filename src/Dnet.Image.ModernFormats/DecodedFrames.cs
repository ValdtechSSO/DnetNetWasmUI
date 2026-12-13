using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class DecodedMetadata
{
    internal byte[]? IccProfile { get; set; }
    internal byte[]? Exif { get; set; }
    internal byte[]? Xmp { get; set; }
    internal ExifOrientation Orientation { get; set; } = ExifOrientation.TopLeft;
    internal CicpColorDescription? Cicp { get; set; }
    internal PixelAspectRatio? PixelAspectRatio { get; set; }
    internal ContentLightLevel? ContentLightLevel { get; set; }
    internal MasteringDisplayColorVolume? MasteringDisplay { get; set; }
    internal ColorTransferFunction TransferFunction { get; set; }
}

internal sealed class DecodedMetadataBuilder
{
    private readonly InputResourceTracker tracker;
    internal DecodedMetadata Metadata { get; } = new();
    internal DecodedMetadataBuilder(InputResourceTracker tracker, ImageFormat format) => this.tracker = tracker;
    internal void Charge(long count) => tracker.ChargeMetadataBytes(count);
    internal bool TryAdoptIccProfile(byte[] data, bool gray)
    {
        Metadata.IccProfile = data;
        return true;
    }

    internal void TryAdoptExif(ReadOnlySpan<byte> data, bool adoptOrientation, bool alreadyCharged)
    {
        if (!alreadyCharged) Charge(data.Length);
        Metadata.Exif ??= data.ToArray();
    }

    internal void TryAdoptXmp(ReadOnlySpan<byte> data, bool alreadyCharged)
    {
        if (!alreadyCharged) Charge(data.Length);
        Metadata.Xmp ??= data.ToArray();
    }
}

internal readonly record struct DecodedResult(ImageDocument? Standard, ImageDocument16? Wide);

internal sealed class DecodedFrameSink : IDisposable
{
    private readonly ImageCodecContext context;
    private readonly Size size;
    private readonly List<ImageFrame> frames = [];
    private readonly List<ImageFrame16>? wideFrames;
    private ushort[]? samples16;
    private FrameDuration duration;
    private byte[]? pixels;
    internal PixelFormat SourcePixelFormat { get; }

    private DecodedFrameSink(ImageCodecContext context, Size size, PixelFormat format)
    {
        context.Limits.EnsureCanvasWithinLimits(size.Width, size.Height);
        this.context = context;
        this.size = size;
        SourcePixelFormat = format;
        if (context.Wide)
        {
            if (PixelFormats.IsFloatingPoint(format))
                throw new NotSupportedException("RGBA16 decoding requires integer samples.");
            wideFrames = [];
        }
    }

    internal static DecodedFrameSink Create(ImageCodecContext context, ImageDecodeRequest request, ImageFormat format,
        Size size, PixelFormat preferred, PixelFormat source, byte[]? profile) => new(context, size, source);

    internal void BeginFrame(FrameDuration delay)
    {
        context.Tracker.ChargeFrame(size);
        duration = delay;
        int length = checked(size.Width * size.Height * 4);
        if (context.Wide) samples16 = new ushort[length];
        else pixels = new byte[length];
    }

    internal Span<byte> GetDirectRow(int y) =>
        context.Wide ? SourcePixelFormat == PixelFormat.Rgba64 ? MemoryMarshal.AsBytes(Row16(y)) : default
                     : SourcePixelFormat == PixelFormat.Rgba32 ? Row(y) : default;

    private Span<ushort> Row16(int y) => samples16.AsSpan(y * size.Width * 4, size.Width * 4);

    private void WriteRow16(int y, ReadOnlySpan<byte> source)
    {
        var row = Row16(y);
        if (SourcePixelFormat == PixelFormat.Rgba64)
        {
            MemoryMarshal.Cast<byte, ushort>(source).CopyTo(row);
            return;
        }
        if (SourcePixelFormat == PixelFormat.Rgba32)
        {
            for (int i = 0; i < row.Length; i++) row[i] = (ushort)(source[i] * 257);
            return;
        }
        for (int x = 0; x < size.Width; x++)
        {
            int p = x * 4;
            if (SourcePixelFormat == PixelFormat.Rgb24)
            {
                for (int c = 0; c < 3; c++) row[p + c] = (ushort)(source[x * 3 + c] * 257);
            }
            else
            {
                ushort gray = SourcePixelFormat == PixelFormat.Gray16
                    ? MemoryMarshal.Cast<byte, ushort>(source)[x] : (ushort)(source[x] * 257);
                row[p] = row[p + 1] = row[p + 2] = gray;
            }
            row[p + 3] = ushort.MaxValue;
        }
    }

    private Span<byte> Row(int y) => pixels.AsSpan(y * size.Width * 4, size.Width * 4);

    internal void WriteRow(int y, ReadOnlySpan<byte> source)
    {
        if (context.Wide) { WriteRow16(y, source); return; }
        var row = Row(y);
        if (SourcePixelFormat == PixelFormat.Rgba32)
        {
            source.CopyTo(row);
            return;
        }
        if (SourcePixelFormat == PixelFormat.Rgba64)
        {
            var samples = MemoryMarshal.Cast<byte, ushort>(source);
            for (int i = 0; i < row.Length; i++) row[i] = (byte)((samples[i] + 128) / 257);
            return;
        }
        if (SourcePixelFormat == PixelFormat.RgbaFloat || SourcePixelFormat == PixelFormat.RgbaHalf)
        {
            for (int i = 0; i < row.Length; i++)
            {
                float value = SourcePixelFormat == PixelFormat.RgbaFloat
                    ? MemoryMarshal.Cast<byte, float>(source)[i] : (float)MemoryMarshal.Cast<byte, Half>(source)[i];
                row[i] = (byte)(Math.Clamp(value, 0, 1) * 255 + .5f);
            }
            return;
        }
        for (int x = 0; x < size.Width; x++)
        {
            int p = x * 4;
            if (SourcePixelFormat == PixelFormat.Rgb24)
                source.Slice(x * 3, 3).CopyTo(row[p..]);
            else
            {
                byte gray = SourcePixelFormat == PixelFormat.Gray8 ? source[x] :
                    (byte)((MemoryMarshal.Cast<byte, ushort>(source)[x] + 128) / 257);
                row[p] = row[p + 1] = row[p + 2] = gray;
            }
            row[p + 3] = 255;
        }
    }

    internal bool EndImage()
    {
        int numerator = checked((int)duration.Numerator);
        int denominator = checked((int)duration.Denominator);
        if (wideFrames != null)
        {
            wideFrames.Add(new ImageFrame16(size.Width, size.Height, samples16!, numerator, denominator));
            samples16 = null;
        }
        else
        {
            var image = RgbaImage.TakeOwnership(pixels!, size.Width, size.Height);
            frames.Add(new ImageFrame(image, numerator, denominator));
            pixels = null;
        }
        return true;
    }

    private T[] Orient<T>(ReadOnlySpan<T> src, OrientationTransform orientation) where T : unmanaged
    {
        var dest = new T[src.Length];
        var output = orientation.GetOutputSize(size);
        for (int y = 0; y < size.Height; y++)
        for (int x = 0; x < size.Width; x++)
        {
            var p = orientation.MapPoint(size, new Point(x, y));
            src.Slice((y * size.Width + x) * 4, 4).CopyTo(dest.AsSpan((p.Y * output.Width + p.X) * 4));
        }
        return dest;
    }

    internal DecodedResult Build(DecodedMetadata metadata, AnimationMetadata? animation, int bitDepth)
    {
        var orientation = OrientationTransform.ForOrientation(metadata.Orientation);
        var output = orientation.GetOutputSize(size);
        int plays = animation == null ? 1 : animation.TotalPlays ?? 0;
        if ((wideFrames?.Count ?? frames.Count) == 0) throw new InvalidDataException("No decoded frames.");
        var tags = new ImageMetadata(metadata.Exif, metadata.Xmp, metadata.IccProfile);
        // The container's orientation takes precedence. Do not rotate again on export or AutoOrient.
        if (tags.Orientation != 1)
        {
            ResetOrientation(metadata.Exif!);
            tags = new ImageMetadata(metadata.Exif, metadata.Xmp, metadata.IccProfile);
        }
        if (wideFrames != null)
        {
            if (bitDepth > 16) throw new NotSupportedException("The image requires more than 16 bits per channel.");
            if (!orientation.IsIdentity)
            {
                for (int i = 0; i < wideFrames.Count; i++)
                {
                    var frame = wideFrames[i];
                    wideFrames[i] = new ImageFrame16(output.Width, output.Height, Orient(frame.Pixels, orientation),
                        frame.Numerator, frame.Denominator);
                }
            }
            var cicp = metadata.Cicp;
            if (cicp == null && metadata.TransferFunction == ColorTransferFunction.Linear)
                cicp = new CicpColorDescription(1, CicpTransfer.Linear, 0, true);
            return new DecodedResult(null, new ImageDocument16(wideFrames.ToArray(), bitDepth, plays, tags,
                cicp, metadata.ContentLightLevel, metadata.MasteringDisplay));
        }
        if (!orientation.IsIdentity)
        {
            for (int i = 0; i < frames.Count; i++)
            {
                var frame = frames[i];
                var bytes = Orient(frame.Image.Pixels, orientation);
                frames[i] = new ImageFrame(RgbaImage.TakeOwnership(bytes, output.Width, output.Height),
                    frame.Numerator, frame.Denominator);
            }
        }
        return new DecodedResult(new ImageDocument(frames.ToArray(), plays, tags), null);
    }

    // Called only for a valid orientation tag in IFD0, as checked by ImageMetadata.
    private static void ResetOrientation(byte[] exif)
    {
        bool little = exif[0] == 'I';
        int Short(int i) => little ? BinaryPrimitives.ReadUInt16LittleEndian(exif.AsSpan(i))
                                    : BinaryPrimitives.ReadUInt16BigEndian(exif.AsSpan(i));
        int start = little ? BinaryPrimitives.ReadInt32LittleEndian(exif.AsSpan(4))
                           : BinaryPrimitives.ReadInt32BigEndian(exif.AsSpan(4));
        int count = Short(start);
        for (int i = start + 2; i < start + 2 + count * 12; i += 12)
            if (Short(i) == 0x112 && Short(i + 2) == 3 && Short(i + 4) == (little ? 1 : 0)
                && Short(i + 6) == (little ? 0 : 1) && Short(i + 8) is >= 1 and <= 8)
                exif[i + (little ? 8 : 9)] = 1;
    }

    public void Dispose()
    {
        pixels = null;
        samples16 = null;
    }
}
