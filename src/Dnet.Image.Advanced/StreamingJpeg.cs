namespace Dnet.Image.Advanced;

public static partial class ImageStreaming
{
    /// <summary>Transcode one sequential JPEG scan to baseline RGB JPEG. Bands contain 8 or 16 rows
    /// except at the bottom. Metadata is discarded. Input may be buffered past the end marker.</summary>
    public static void TransformJpeg8(Stream input, Stream output, ImageBlock8? transform = null,
        int quality = 95, ImageDecodeLimits? limits = null)
    {
        CheckStreams(input, output);
        limits ??= new ImageDecodeLimits();
        var encoder = new JpegEncoder();
        var decoder = new JpegDecoder(new byte[65535]);
        decoder.ReadBands(new CodecReader(input, limits.MaxInputBytes), limits, (band, first, height) =>
        {
            if (first == 0) encoder.Start(band.Width, height, Math.Clamp(quality, 1, 100));
            transform?.Invoke(band.Buffer, band.Width, first, band.Height);
            encoder.Append(band);
            encoder.FlushTo(output);
        });
        encoder.End();
        encoder.FlushTo(output);
    }
}
