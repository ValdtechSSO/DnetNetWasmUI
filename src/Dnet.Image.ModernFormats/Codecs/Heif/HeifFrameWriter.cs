// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeifFrameWriter : IDisposable
{
    private readonly ImageCodecContext _context;
    private readonly HeifYuvConverter _converter;
    private readonly Av1PooledArray<ushort> _rows;
    private readonly PooledBuffer _pixels;
    private readonly int _width;
    private readonly int _height;
    private readonly Rectangle _crop;

    public HeifFrameWriter(ImageCodecContext context, HeifStructureParser structure, in HeifBitstreamFormat color, HeifBitstreamFormat? alpha, Size codedSize, Rectangle crop)
        : this(context, structure, color, alpha, codedSize, crop, structure.SourcePixelFormat)
    {
    }

    public HeifFrameWriter(ImageCodecContext context, HeifStructureParser structure, in HeifBitstreamFormat color, HeifBitstreamFormat? alpha, Size codedSize, Rectangle crop, PixelFormat layout)
    {
        // A 'colr' box of type 'nclx' describes the colors of the image; otherwise the bitstream does
        var nclx = structure.ContainerColorDescription;
        var matrix = nclx?.MatrixCoefficients ?? color.MatrixCoefficients;
        var fullRange = nclx?.FullRange ?? color.FullRange;
        var primaries = nclx?.ColorPrimaries ?? color.ColorPrimaries;
        var transfer = nclx?.TransferCharacteristics ?? color.TransferCharacteristics;
        _converter = new HeifYuvConverter(structure.Binding, color, matrix, fullRange, alpha, layout, alpha is not null && structure.IsPremultiplied, primaries, transfer);
        _context = context;
        _width = codedSize.Width;
        _height = codedSize.Height;
        _crop = crop;
        _rows = Av1PooledArray<ushort>.Rent(context.Scope, 2L * _width, clear: false);
        try
        {
            _pixels = context.Scope.Rent(checked(_width * _converter.BytesPerPixel), AllocationKind.DecoderState, clear: false);
        }
        catch
        {
            _rows.Dispose();
            throw;
        }
    }

    public static void WriteFrame(ImageCodecContext context, DecodedFrameSink sink, HeifStructureParser structure, HeifPlanarImage color, HeifPlanarImage? alpha, Size codedSize, Rectangle crop)
    {
        using var writer = new HeifFrameWriter(context, structure, color.Format, alpha?.Format, codedSize, crop, sink.SourcePixelFormat);
        writer.WriteRows(sink, color, alpha, 0, crop.Height, context.Configuration.MaxDegreeOfParallelism);
    }

    public void WriteRows(DecodedFrameSink sink, HeifPlanarImage color, HeifPlanarImage? alpha, int start, int end, int maxDegreeOfParallelism = 1)
    {
        var width = _width;
        var pixelRow = _pixels.RawBuffer.AsSpan(0, width * _converter.BytesPerPixel);
        var whole = _crop.X is 0 && _crop.Width == width;

        // The rows that the sink stores without conversion are converted in place when the clean aperture keeps them whole:
        // a large image is converted by bands of rows, each with chroma rows of its own
        var direct = whole && end > start && !sink.GetDirectRow(start).IsEmpty;
        for (var y = start; y < end; y++)
        {
            var row = direct ? sink.GetDirectRow(y) : pixelRow;
            ConvertRow(color, alpha, y, _rows.Span, row);
            if (!direct)
            {
                sink.WriteRow(y, pixelRow.Slice(_crop.X * _converter.BytesPerPixel, _crop.Width * _converter.BytesPerPixel));
            }
        }
    }

    // Converts the row y of the clean aperture to pixels of the coded width; rows receives the two rows of chroma samples
    private void ConvertRow(HeifPlanarImage color, HeifPlanarImage? alpha, int y, Span<ushort> rows, Span<byte> destination)
    {
        if ((y & 31) is 0)
            _context.CancellationToken.ThrowIfCancellationRequested();

        var width = _width;
        var u = rows[..width];
        var v = rows.Slice(width, width);
        var sourceY = _crop.Y + y;
        ReadOnlySpan<ushort> uRow = u;
        ReadOnlySpan<ushort> vRow = v;
        var hasChroma = color.PlaneCount > 1;
        if (hasChroma && _converter.HasFullResolutionChroma)
        {
            uRow = color.GetRow(1, sourceY)[..width];
            vRow = color.GetRow(2, sourceY)[..width];
        }
        else if (hasChroma)
        {
            _converter.UpsampleChromaRow(color, 1, sourceY, width, _height, u);
            _converter.UpsampleChromaRow(color, 2, sourceY, width, _height, v);
        }

        var alphaRow = alpha is null ? default : alpha.GetRow(0, sourceY)[..width];
        _converter.ConvertRow(color.GetRow(0, sourceY)[..width], uRow, vRow, alphaRow, destination);
    }

    public void Dispose()
    {
        _pixels.Dispose();
        _rows.Dispose();
    }
}
