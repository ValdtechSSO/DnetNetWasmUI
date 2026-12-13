// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeicPictureEncoder : HeifPictureEncoder
{
    private readonly HevcEncoder _encoder;

    public HeicPictureEncoder(AllocationScope scope, in HeifPictureSettings settings)
    {
        // The chroma samples of a 4:2:0 picture are where HeifRgbConverter computes them for this format: at the left of
        // their luma samples and between two rows, which is chroma_sample_loc_type 0 (ITU-T H.265, figure E.1)
        var hevcSettings = new HevcEncoderSettings(
            settings.Width,
            settings.Height,
            settings.BitDepth,
            ChromaFormatIdc: settings.Monochrome ? 0 : settings.SubsamplingY is 1 ? 1 : settings.SubsamplingX is 1 ? 2 : 3,
            settings.ColorPrimaries,
            settings.TransferCharacteristics,
            settings.MatrixCoefficients,
            settings.FullRange,
            ChromaSampleLocType: 0,
            settings.StillPicture,
            settings.Lossless,
            settings.Quality,
            settings.Effort,
            settings.KeyFrameInterval,
            OptimizeQuantization: settings.OptimizeQuantization);
        _encoder = new HevcEncoder(scope, hevcSettings with { Wavefront = UsesWavefront(hevcSettings, settings.GridTile) });
        try
        {
            Description = new HeicStreamDescription(scope, _encoder.Parameters, _encoder.VideoParameterSet.Span, _encoder.SequenceParameterSet.Span, _encoder.PictureParameterSet.Span);
        }
        catch
        {
            _encoder.Dispose();
            throw;
        }
    }

    public override HeifStreamDescription Description { get; }

    public override ReadOnlyMemory<byte> Payload => _encoder.Payload;

    public override bool IsKeyFrame => _encoder.IsKeyFrame;

    public override void Reset() => _encoder.Reset();

    public override Av1Plane GetSourcePlane(int plane) => _encoder.GetSourcePlane(plane);

    public override void BeginFrame() => _encoder.BeginFrame();

    public override bool Encode(CancellationToken cancellationToken) => _encoder.Encode(cancellationToken);

    private static bool UsesWavefront(in HevcEncoderSettings settings, bool gridTile)
    {
        if (!settings.StillPicture || gridTile || (long)settings.Width * settings.Height < RowBands.MinPixelsForParallelism)
            return false;

        var ctbSize = 1 << HevcEncoderDecisions.Create(settings).CtbLog2Size;
        return settings.Width > ctbSize && settings.Height > ctbSize;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _encoder.Dispose();
    }
}
