// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegCoefficientStore : IDisposable
{
    private readonly Av1PooledArray<short>?[] _coefficients;
    private readonly int[] _blocksWide;
    private readonly int[] _blocksHigh;

    public JpegCoefficientStore(ReadOnlySpan<int> blocksWide, ReadOnlySpan<int> blocksHigh, AllocationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _blocksWide = blocksWide.ToArray();
        _blocksHigh = blocksHigh.ToArray();
        _coefficients = new Av1PooledArray<short>?[blocksWide.Length];
        try
        {
            for (var c = 0; c < _coefficients.Length; c++)
            {
                _coefficients[c] = Av1PooledArray<short>.Rent(scope, (long)blocksWide[c] * blocksHigh[c] * 64, clear: true);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public int ComponentCount => _coefficients.Length;

    public int GetBlocksWide(int component) => _blocksWide[component];

    public int GetBlocksHigh(int component) => _blocksHigh[component];

    public Span<short> GetBlock(int component, int x, int y) => _coefficients[component]!.Span.Slice(((y * _blocksWide[component]) + x) * 64, 64);

    public void Dispose()
    {
        for (var c = 0; c < _coefficients.Length; c++)
        {
            _coefficients[c]?.Dispose();
            _coefficients[c] = null;
        }
    }
}
