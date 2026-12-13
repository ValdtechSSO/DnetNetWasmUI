// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HevcSliceScratch : IDisposable
{
    public const int PredictionLength = 64 * 64;

    public const int WindowLength = 71 * 71;

    private const int BlockLength = 32 * 32;

    private readonly Av1PooledArray<int> _values;
    private readonly AllocationScope _scope;
    private Av1PooledArray<short>? _prediction;
    private Av1PooledArray<ushort>? _window;

    public HevcSliceScratch(AllocationScope scope)
    {
        _scope = scope;
        _values = Av1PooledArray<int>.Rent(scope, 4 * BlockLength);
    }

    public Span<int> Coefficients => _values.Span[..BlockLength];

    public Span<int> Transform => _values.Span.Slice(BlockLength, BlockLength);

    public Span<int> LumaResidual => _values.Span.Slice(2 * BlockLength, BlockLength);

    public Span<int> ChromaResidual => _values.Span.Slice(3 * BlockLength, BlockLength);

    public Span<short> GetPrediction(int list) => RentPrediction().Span.Slice(list * PredictionLength, PredictionLength);

    public Span<short> Intermediate => RentPrediction().Span.Slice(2 * PredictionLength, 71 * 64);

    public Span<ushort> Window => (_window ??= Av1PooledArray<ushort>.Rent(_scope, WindowLength, clear: false)).Span;

    public void RentInterBuffers()
    {
        RentPrediction();
        _window ??= Av1PooledArray<ushort>.Rent(_scope, WindowLength, clear: false);
    }

    private Av1PooledArray<short> RentPrediction() => _prediction ??= Av1PooledArray<short>.Rent(_scope, (2 * PredictionLength) + (71 * 64), clear: false);

    public void Dispose()
    {
        _values.Dispose();
        _prediction?.Dispose();
        _window?.Dispose();
    }
}
