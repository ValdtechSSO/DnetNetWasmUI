using System.Runtime.InteropServices;
using Dnet.Image.ModernFormats.Codecs;

namespace Dnet.Image.ModernFormats;

// Adapted from Meziantou.Framework.Imaging JpegXlEncoderCodec (MIT), © Gérald Barré.
// Each full-canvas frame replaces its predecessor. Alpha uses Modular coding in both modes.
internal sealed class JpegXlOutput(EncodingInput input)
{
    private const int GroupSize = 128 << JpegXlHeaderWriter.GroupSizeShift;

    internal static byte[] Write(EncodingInput input) => new JpegXlOutput(input).Encode();

    private byte[] Encode()
    {
        var tags = input.Metadata;
        bool lossy = input.Quality.HasValue;
        if (lossy && !tags.Icc.IsEmpty)
            throw new NotSupportedException("Lossy JPEG XL requires sRGB pixels without an ICC profile.");
        if (input.Timescale > 1u << 30)
            throw new NotSupportedException("The frame durations require a JPEG XL time base wider than 30 bits.");
        var color = tags.Icc.IsEmpty ? JpegXlEncoderColor.Srgb : JpegXlEncoderColor.IccProfile;
        float intensity = JpegXlImageHeader.DefaultIntensityTarget;
        if (input.Wide is { } wide)
        {
            if (wide.MasteringDisplay != null)
                throw new NotSupportedException("JPEG XL cannot retain the mastering display volume. Use AVIF or HEIC.");
            if (wide.ContentLightLevel is { } light)
            {
                if (!JpegXlFeaturePolicy.CanStore(light, wide.Cicp) || !tags.Icc.IsEmpty)
                    throw new NotSupportedException("The content light levels cannot be represented by a JPEG XL intensity target.");
                intensity = light.MaxContentLightLevel;
            }
            if (wide.Cicp is { } cicp && tags.Icc.IsEmpty &&
                (cicp.ColorPrimaries != 2 || cicp.TransferCharacteristics != 2))
                color = JpegXlEncoderColor.FromCicp(cicp)
                    ?? throw new NotSupportedException("The colour description cannot be represented by JPEG XL.");
        }
        var size = new Size(input.Width, input.Height);
        var animation = input.Animated ? new AnimationMetadata { TotalPlays = input.PlayCount == 0 ? null : input.PlayCount } : null;
        using var output = new LsbBitWriter(input.Scope);
        JpegXlHeaderWriter.WriteImageHeader(output, size, false, input.Depth, input.HasAlpha, ExifOrientation.TopLeft,
            animation, color, lossy, intensity, ticksPerSecond: input.Timescale);
        if (!tags.Icc.IsEmpty) JpegXlIccEncoder.Write(output, tags.Icc, input.Scope);
        output.ZeroPadToByte();

        JpegXlImageHeader? header = null;
        var settings = JpegXlFrameSettings.Lossless;
        if (input.Quality is int quality)
        {
            var bytes = output.WrittenSpan.ToArray();
            header = JpegXlImageHeader.Read(new JpegXlBitReader(bytes, 0, bytes.Length));
            settings = new JpegXlFrameSettings
            {
                EpfIterations = JpegXlVarDctEncoder.GetEpfIterations(quality),
                EpfFirstPassSigmaScale = JpegXlVarDctEncoder.GetEpfFirstPassSigmaScale(quality)
            };
        }

        for (int i = 0; i < input.FrameCount; i++)
        {
            uint? duration = input.Animated ? input.Durations[i] : null;
            using var sections = new LsbBitWriter(input.Scope);
            var sizes = new List<int>();
            if (header == null)
                WriteModular(input.Pixels(i), sections, sizes);
            else
            {
                // Parse the header to use exactly the same quantized settings as the decoder.
                using var copy = new LsbBitWriter(input.Scope);
                JpegXlHeaderWriter.WriteFrameHeader(copy, settings, true, input.HasAlpha, duration, true, imageSize: size);
                copy.ZeroPadToByte();
                var bytes = copy.WrittenSpan.ToArray();
                var frame = JpegXlFrameHeader.Read(new JpegXlBitReader(bytes, 0, bytes.Length), header, false);
                using var encoder = new JpegXlVarDctEncoder(header, frame, PixelFormat.Rgba32,
                    input.Quality!.Value, input.Effort, 1, input.Scope, default);
                encoder.Encode(input.Standard![i].Image, sections, sizes, input.HasAlpha ? WriteAlpha : null);
            }
            JpegXlHeaderWriter.WriteFrameHeader(output, settings, lossy, input.HasAlpha, duration,
                i == input.FrameCount - 1, imageSize: size);
            JpegXlHeaderWriter.WriteToc(output, CollectionsMarshal.AsSpan(sizes));
            output.WriteAlignedBytes(sections.WrittenSpan);
        }
        if (input.Depth == 8 && tags.Exif.IsEmpty && tags.Xmp.IsEmpty) return output.WrittenSpan.ToArray();
        return JpegXlContainer.PackEncoded(output.WrittenSpan, tags, level10: input.Depth > 8);
    }

    private void WriteModular(ReadOnlySpan<byte> pixels, LsbBitWriter writer, List<int> sizes)
    {
        bool grouped = input.Width > GroupSize || input.Height > GroupSize;
        writer.WriteBool(true);
        writer.WriteBool(grouped);
        if (grouped)
        {
            JpegXlModularEncoder.WriteUnusedGlobalTree(writer, input.Scope);
            writer.WriteBool(true);
            writer.WriteBool(true);
            writer.WriteU32(0, 0, 0, 1, 0, 2, 4, 18, 8);
            writer.ZeroPadToByte();
            sizes.Add(writer.Length);
            const int lf = 8 * GroupSize;
            int groups = ((input.Width + lf - 1) / lf) * ((input.Height + lf - 1) / lf);
            for (int i = 0; i <= groups; i++) sizes.Add(0);
        }

        int start = grouped ? writer.Length : 0;
        for (int y = 0; y < input.Height; y += GroupSize)
        for (int x = 0; x < input.Width; x += GroupSize)
        {
            WriteChannels(writer, pixels, x, y, Math.Min(GroupSize, input.Width - x),
                Math.Min(GroupSize, input.Height - y), false);
            writer.ZeroPadToByte();
            sizes.Add(writer.Length - start);
            start = writer.Length;
        }
    }

    private void WriteAlpha(LsbBitWriter writer, RgbaImage pixels, int x, int y, int width, int height) =>
        WriteChannels(writer, pixels.Pixels, x, y, width, height, true);

    private void WriteChannels(LsbBitWriter writer, ReadOnlySpan<byte> pixels, int x, int y, int width, int height, bool alphaOnly)
    {
        using var image = new JpegXlModularImage(input.Depth);
        for (int c = alphaOnly ? 3 : 0; c < (input.HasAlpha ? 4 : 3); c++)
        {
            image.AddChannel(width, height, 0, 0);
            var channel = image.Channels[^1];
            channel.Allocate(input.Scope);
            for (int j = 0; j < height; j++)
            {
                int offset = ((y + j) * input.Width + x) * 4;
                var dest = channel.GetRow(j);
                if (input.Wide == null)
                {
                    var row = pixels.Slice(offset, width * 4);
                    for (int k = 0; k < width; k++) dest[k] = row[k * 4 + c];
                }
                else
                {
                    var row = MemoryMarshal.Cast<byte, ushort>(pixels).Slice(offset, width * 4);
                    int max = (1 << input.Depth) - 1;
                    for (int k = 0; k < width; k++)
                        dest[k] = input.Depth == 16 ? row[k * 4 + c] : (row[k * 4 + c] * max + 32767) / 65535;
                }
            }
        }
        JpegXlModularEncoder.Encode(writer, image, alphaOnly ? 0 : 3, input.Effort, input.Scope, default);
    }
}
