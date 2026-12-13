// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class AvifPictureEncoder : HeifPictureEncoder
{
    private readonly Av1Encoder _encoder;

    public AvifPictureEncoder(AllocationScope scope, in HeifPictureSettings settings)
    {
        // The layout of the tiles depends on the size of the picture only (a tile of a grid has its own), so that the
        // file is the same whatever the number of workers
        var (tileColsLog2, tileRowsLog2) = settings.AutoTiling ? Av1Encoder.GetAutoTileLayout(settings.Width, settings.Height) : (0, 0);
        _encoder = new Av1Encoder(scope, new Av1EncoderSettings(
            settings.Width,
            settings.Height,
            settings.BitDepth,
            settings.Monochrome,
            settings.SubsamplingX,
            settings.SubsamplingY,
            settings.ColorPrimaries,
            settings.TransferCharacteristics,
            settings.MatrixCoefficients,
            settings.FullRange,
            ChromaSamplePosition: 0,
            settings.StillPicture,
            settings.Lossless,
            settings.Quality,
            settings.Effort,
            settings.KeyFrameInterval,
            settings.MaxDegreeOfParallelism,
            tileColsLog2,
            tileRowsLog2));
        Description = new AvifStreamDescription(_encoder.Sequence);
    }

    public override HeifStreamDescription Description { get; }

    public override ReadOnlyMemory<byte> Payload => _encoder.Payload;

    public override bool IsKeyFrame => _encoder.IsKeyFrame;

    public override Av1Plane GetSourcePlane(int plane) => _encoder.GetSourcePlane(plane);

    public override void BeginFrame() => _encoder.BeginFrame();

    public override void Reset() => _encoder.Reset();

    public override bool Encode(CancellationToken cancellationToken) => _encoder.Encode(cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _encoder.Dispose();
    }
}
