using System.Buffers.Binary;
using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

// Adapted from Meziantou.Framework.Imaging HeifEncoderSession (MIT), © Gérald Barré.
// The in-memory writer assembles the directory after encoding so all sample sizes are known.
internal static class HeifOutput
{
    internal static byte[] Write(EncodingInput input, HeifWriteBinding binding)
    {
        bool lossless = input.Quality is null;
        int sub = lossless ? 0 : 1;
        byte matrix = lossless ? (byte)0 : (byte)6;
        byte primaries = input.Wide?.Cicp?.ColorPrimaries ?? 2;
        byte transfer = input.Wide?.Cicp?.TransferCharacteristics ?? 2;
        var settings = new HeifPictureSettings(input.Width, input.Height, input.Depth, false, sub, sub,
            primaries, transfer, matrix, true, !input.Animated, lossless, input.Quality ?? 100, input.Effort, 0);
        using var color = binding.CreatePictureEncoder(input.Scope, settings);
        var size = color.Description.OutputSize ?? new Size(input.Width, input.Height);
        using var alpha = input.HasAlpha ? binding.CreatePictureEncoder(input.Scope, settings with
        {
            Width = size.Width, Height = size.Height, Monochrome = true, SubsamplingX = 1, SubsamplingY = 1,
            ColorPrimaries = 2, TransferCharacteristics = 2, MatrixCoefficients = 2, Lossless = true, Quality = 100
        }) : null;
        var converter = new HeifRgbConverter(input.Wide == null ? PixelFormat.Rgba32 : PixelFormat.Rgba64, input.Depth, sub, sub, matrix, true,
            clearTransparentColors: false, cositedColumns: binding is HeicWriteBinding);
        var colorSizes = new int[input.FrameCount];
        int[] alphaSizes = alpha == null ? [] : new int[input.FrameCount];
        var keyFrames = new byte[input.FrameCount];
        using var data = new PooledPayloadWriter(input.Scope);
        for (int i = 0; i < input.FrameCount; i++)
        {
            FillPlanes(input, i, converter, color, alpha);
            if (alpha != null) alphaSizes[i] = Append(alpha, data);
            colorSizes[i] = Append(color, data);
            keyFrames[i] = color.IsKeyFrame ? (byte)1 : (byte)0;
        }

        var still = new HeifFileWriter.StillImage
        {
            Width = input.Width, Height = input.Height, Color = color.Description, ColorLength = colorSizes[0],
            Alpha = alpha?.Description, AlphaLength = alphaSizes.Length == 0 ? 0 : alphaSizes[0],
            ColorDescription = new CicpColorDescription(primaries, transfer, matrix, true),
            ContentLightLevel = input.Wide?.ContentLightLevel, MasteringDisplay = input.Wide?.MasteringDisplay,
            IccProfile = input.Metadata.Icc.ToArray(), Exif = input.Metadata.Exif.ToArray(), Xmp = input.Metadata.Xmp.ToArray()
        };
        using var prefix = new PooledPayloadWriter(input.Scope);
        if (!input.Animated)
            HeifFileWriter.WritePrefix(prefix, binding, still);
        else
        {
            var movie = new HeifFileWriter.Movie
            {
                Width = input.Width, Height = input.Height, Color = color.Description, Alpha = alpha?.Description,
                ContentLightLevel = still.ContentLightLevel, MasteringDisplay = still.MasteringDisplay,
                ColorDescription = still.ColorDescription, IccProfile = still.IccProfile,
                Timescale = input.Timescale, TotalPlays = input.PlayCount == 0 ? null : input.PlayCount
            };
            using var index = new PooledPayloadWriter(input.Scope);
            HeifFileWriter.WriteMovie(index, binding, movie, colorSizes, alphaSizes, input.Durations,
                keyFrames, 0, 0, worstCase: true);
            int reservation = checked(index.Length + 8);
            var offsets = HeifFileWriter.WritePrefix(prefix, binding, still, reservation);
            index.Reset();
            HeifFileWriter.WriteMovie(index, binding, movie, colorSizes, alphaSizes, input.Durations,
                keyFrames, prefix.Length, reservation, worstCase: false);
            index.WrittenSpan.CopyTo(prefix.WrittenSpan[offsets.MovieOffset..]);
            ulong mediaBytes = (ulong)prefix.Length + (ulong)data.Length - (ulong)offsets.MediaSizeOffset + 8;
            BinaryPrimitives.WriteUInt64BigEndian(prefix.WrittenSpan[offsets.MediaSizeOffset..], mediaBytes);
        }
        byte[] file = new byte[checked(prefix.Length + data.Length)];
        prefix.WrittenSpan.CopyTo(file);
        data.WrittenSpan.CopyTo(file.AsSpan(prefix.Length));
        return file;
    }

    private static int Append(HeifPictureEncoder encoder, PooledPayloadWriter data)
    {
        encoder.BeginFrame();
        while (!encoder.Encode(default)) { }
        var bytes = encoder.Payload.Span;
        encoder.Description.RecordCodedPicture(bytes.Length);
        data.Write(bytes);
        return bytes.Length;
    }

    private static void FillPlanes(EncodingInput image, int index, HeifRgbConverter converter,
        HeifPictureEncoder color, HeifPictureEncoder? alpha)
    {
        var luma = color.GetSourcePlane(0);
        var u = color.GetSourcePlane(1);
        var v = color.GetSourcePlane(2);
        var a = alpha?.GetSourcePlane(0);
        var pixels = image.Pixels(index);
        int stride = image.Width * (image.Wide == null ? 4 : 8);
        int step = converter.RowsPerCall;
        for (int y = 0; y < image.Height; y += step)
        {
            bool second = step == 2 && y + 1 < image.Height;
            var row = pixels.Slice(y * stride, stride);
            converter.ConvertRows(row, second ? pixels.Slice((y + 1) * stride, stride) : row,
                luma.GetRow(y), second ? luma.GetRow(y + 1) : default, u.GetRow(y / step), v.GetRow(y / step),
                a == null ? default : a.GetRow(y), second && a != null ? a.GetRow(y + 1) : default, second);
        }
        if (a == null) return;
        // HEVC may pad the coded picture. Match its clean aperture on the auxiliary alpha plane.
        for (int y = 0; y < image.Height; y++)
        {
            var row = a.GetRow(y);
            row[image.Width..].Fill(row[image.Width - 1]);
        }
        for (int y = image.Height; y < a.Height; y++)
            a.GetRow(image.Height - 1).CopyTo(a.GetRow(y));
    }
}
