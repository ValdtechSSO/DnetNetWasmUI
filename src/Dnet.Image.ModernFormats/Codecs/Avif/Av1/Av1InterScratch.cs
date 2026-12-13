// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1InterScratch : IDisposable
{
    public const int Stride = Av1Constants.MaxSbSize;

    private const int PredictionLength = Stride * Stride;
    private const int IntermediateLength = Av1InterPredictor.MaxIntermediateHeight * Stride;

    private readonly Av1PooledArray<int> _values;
    private readonly Av1PooledArray<byte> _mask;

    public Av1InterScratch(AllocationScope scope)
    {
        _values = Av1PooledArray<int>.Rent(scope, (2 * PredictionLength) + IntermediateLength, clear: false);
        try
        {
            _mask = Av1PooledArray<byte>.Rent(scope, PredictionLength, clear: false);
        }
        catch
        {
            _values.Dispose();
            throw;
        }
    }

    public Span<int> GetPrediction(int refList) => _values.Span.Slice(refList * PredictionLength, PredictionLength);

    public Span<int> Intermediate => _values.Span.Slice(2 * PredictionLength, IntermediateLength);

    public Span<byte> Mask => _mask.Span;

    public void Dispose()
    {
        _values.Dispose();
        _mask.Dispose();
    }
}
