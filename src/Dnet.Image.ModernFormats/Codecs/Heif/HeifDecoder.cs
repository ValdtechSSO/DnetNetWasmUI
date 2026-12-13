// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeifDecoder : HeifDecodeObserver
{
    private readonly ImageDecodeRequest _request;
    private readonly ImageCodecContext _context;
    private HeifDecodeObserver? _decoder;

    public HeifDecoder(ImageDecodeRequest request, ImageCodecContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        _request = request;
        _context = context;
    }

    public override void OnHeaderComplete(HeifStructureParser structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        _decoder = structure.Binding.CreateDecodeObserver(_request, _context);
        _decoder.OnHeaderComplete(structure);
    }

    public override void OnImageData(HeifStructureParser structure) => Decoder.OnImageData(structure);

    public override void OnSequenceSample(HeifStructureParser structure, WebPPayloadBuffer color, WebPPayloadBuffer? alpha) => Decoder.OnSequenceSample(structure, color, alpha);

    public override void OnSequenceEnd(HeifStructureParser structure) => Decoder.OnSequenceEnd(structure);

    public override bool TryWriteSequenceFrame(HeifStructureParser structure, FrameDuration duration, out bool proceed) => Decoder.TryWriteSequenceFrame(structure, duration, out proceed);

    public override bool TrySkipSequenceFrame(HeifStructureParser structure, out bool proceed) => Decoder.TrySkipSequenceFrame(structure, out proceed);

    public override DecodedResult GetResult() => Decoder.GetResult();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _decoder?.Dispose();
            _decoder = null;
        }

        base.Dispose(disposing);
    }

    private HeifDecodeObserver Decoder => _decoder ?? throw new InvalidOperationException("The file was not decoded.");
}
