// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1TileScratch : IDisposable
{
    public const int AboveContextMargin = 32;

    public const int SuperblockSize4 = 32;

    public const int BlockDecodedStride = SuperblockSize4 + 2;

    public const int LevelMapPadding = 4;

    private const int MaxPaletteBlockSize = 64;

    private readonly Av1PooledArray<int> _coefficients;
    private readonly Av1PooledArray<byte> _bytes;
    private readonly Av1PooledArray<ushort> _palette;
    private readonly Av1PooledArray<byte>?[] _aboveLevelContext = new Av1PooledArray<byte>?[3];
    private readonly Av1PooledArray<byte>?[] _aboveDcContext = new Av1PooledArray<byte>?[3];
    private Av1PooledArray<ushort>? _abovePaletteColors;
    private Av1PooledArray<byte>? _aboveSegPredContext;
    private int _aboveMiCols = -1;

    public Av1TileScratch(AllocationScope scope)
    {
        _coefficients = Av1PooledArray<int>.Rent(scope, QuantLength + TransformLength + CflLength + DequantLength + CoefficientListLength);
        try
        {
            _bytes = Av1PooledArray<byte>.Rent(scope, (2 * ColorMapLength) + (3 * BlockDecodedLength) + (6 * SuperblockSize4) + SuperblockSize4 + TxTypesLength + LevelMapLength);
            _palette = Av1PooledArray<ushort>.Rent(scope, (2 * SuperblockSize4 * Av1Constants.PaletteColors) + (3 * Av1Constants.PaletteColors));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Av1Tools Tools { get; set; }

    private static int QuantLength => 1024;

    private static int TransformLength => 1024 + 4096;

    private static int CflLength => 1024;

    private static int DequantLength => 1024;

    private static int CoefficientListLength => 1024;

    private static int ColorMapLength => MaxPaletteBlockSize * MaxPaletteBlockSize;

    private static int BlockDecodedLength => BlockDecodedStride * BlockDecodedStride;

    private static int TxTypesLength => SuperblockSize4 * SuperblockSize4;

    private static int LevelMapLength => (32 + LevelMapPadding) * (32 + LevelMapPadding);

    public Span<int> Quant => _coefficients.Span[..QuantLength];

    public Span<int> Transform => _coefficients.Span.Slice(QuantLength, TransformLength);

    public Span<int> Cfl => _coefficients.Span.Slice(QuantLength + TransformLength, CflLength);

    public Span<int> Dequant => _coefficients.Span.Slice(QuantLength + TransformLength + CflLength, DequantLength);

    public Span<int> CoefficientList => _coefficients.Span.Slice(QuantLength + TransformLength + CflLength + DequantLength, CoefficientListLength);

    public Span<byte> GetColorMap(int plane) => _bytes.Span.Slice(plane * ColorMapLength, ColorMapLength);

    public Span<byte> GetBlockDecoded(int plane) => _bytes.Span.Slice((2 * ColorMapLength) + (plane * BlockDecodedLength), BlockDecodedLength);

    public Span<byte> GetLeftLevelContext(int plane) => _bytes.Span.Slice((2 * ColorMapLength) + (3 * BlockDecodedLength) + (plane * SuperblockSize4), SuperblockSize4);

    public Span<byte> GetLeftDcContext(int plane) => _bytes.Span.Slice((2 * ColorMapLength) + (3 * BlockDecodedLength) + ((3 + plane) * SuperblockSize4), SuperblockSize4);

    public Span<byte> LeftSegPredContext => _bytes.Span.Slice((2 * ColorMapLength) + (3 * BlockDecodedLength) + (6 * SuperblockSize4), SuperblockSize4);

    public Span<byte> TxTypes => _bytes.Span.Slice((2 * ColorMapLength) + (3 * BlockDecodedLength) + (7 * SuperblockSize4), TxTypesLength);

    public Span<byte> LevelMap => _bytes.Span.Slice((2 * ColorMapLength) + (3 * BlockDecodedLength) + (7 * SuperblockSize4) + TxTypesLength, LevelMapLength);

    public Span<ushort> GetLeftPaletteColors(int plane) => _palette.Span.Slice(plane * SuperblockSize4 * Av1Constants.PaletteColors, SuperblockSize4 * Av1Constants.PaletteColors);

    public Span<ushort> GetPaletteColors(int plane) => _palette.Span.Slice((2 * SuperblockSize4 * Av1Constants.PaletteColors) + (plane * Av1Constants.PaletteColors), Av1Constants.PaletteColors);

    public Span<byte> GetAboveLevelContext(int plane) => GetAbove(_aboveLevelContext[plane]);

    public Span<byte> GetAboveDcContext(int plane) => GetAbove(_aboveDcContext[plane]);

    public Span<byte> AboveSegPredContext => GetAbove(_aboveSegPredContext);

    public Span<ushort> AbovePaletteColors => GetAbove(_abovePaletteColors);

    public void PrepareAboveContext(AllocationScope scope, int miCols)
    {
        if (miCols == _aboveMiCols)
            return;

        DisposeAboveContext();
        var length = miCols + AboveContextMargin;
        _abovePaletteColors = Av1PooledArray<ushort>.Rent(scope, 2L * Av1Constants.PaletteColors * length);
        _aboveSegPredContext = Av1PooledArray<byte>.Rent(scope, length);
        for (var plane = 0; plane < 3; plane++)
        {
            _aboveLevelContext[plane] = Av1PooledArray<byte>.Rent(scope, length);
            _aboveDcContext[plane] = Av1PooledArray<byte>.Rent(scope, length);
        }

        _aboveMiCols = miCols;
    }

    public void ClearDequant() => Dequant.Clear();

    public void Dispose()
    {
        _coefficients?.Dispose();
        _bytes?.Dispose();
        _palette?.Dispose();
        DisposeAboveContext();
    }

    private static Span<T> GetAbove<T>(Av1PooledArray<T>? array)
        where T : unmanaged
    {
        return (array ?? throw new ObjectDisposedException(nameof(Av1TileScratch))).Span;
    }

    private void DisposeAboveContext()
    {
        _abovePaletteColors?.Dispose();
        _aboveSegPredContext?.Dispose();
        _abovePaletteColors = null;
        _aboveSegPredContext = null;
        for (var plane = 0; plane < 3; plane++)
        {
            _aboveLevelContext[plane]?.Dispose();
            _aboveDcContext[plane]?.Dispose();
            _aboveLevelContext[plane] = _aboveDcContext[plane] = null;
        }

        _aboveMiCols = -1;
    }
}
