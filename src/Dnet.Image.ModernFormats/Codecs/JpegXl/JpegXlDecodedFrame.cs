// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlDecodedFrame : IDisposable
{
    private readonly Av1PooledArray<float>?[] _planes = new Av1PooledArray<float>?[3];
    private readonly int[] _planeWidths = new int[3];
    private readonly int[] _planeHeights = new int[3];
    private readonly int[] _horizontalShifts = new int[3];
    private readonly int[] _verticalShifts = new int[3];

    public JpegXlDecodedFrame(JpegXlModularImage modular, int modularColorChannelCount)
    {
        ArgumentNullException.ThrowIfNull(modular);
        Modular = modular;
        ModularColorChannelCount = modularColorChannelCount;
    }

    public JpegXlModularImage Modular { get; }

    public int ModularColorChannelCount { get; }

    public float[] LfQuant { get; init; } = [1f / 4096, 1f / 512, 1f / 256];

    public float[]? NoiseStrengths { get; set; }

    public float BaseCorrelationX { get; set; }

    public float BaseCorrelationB { get; set; } = 1;

    public JpegXlSplines? Splines { get; set; }

    public JpegXlPatchDictionary? Patches { get; set; }

    public bool HasPlanes { get; private set; }

    public Span<float> GetPlane(int channel) => _planes[channel]!.Span[..(_planeWidths[channel] * _planeHeights[channel])];

    public int GetPlaneWidth(int channel) => _planeWidths[channel];

    public int GetPlaneHeight(int channel) => _planeHeights[channel];

    public int GetHorizontalShift(int channel) => _horizontalShifts[channel];

    public int GetVerticalShift(int channel) => _verticalShifts[channel];

    public Av1PooledArray<float> DetachPlane(int channel)
    {
        var plane = _planes[channel] ?? throw new InvalidOperationException("The channel has no samples.");
        _planes[channel] = null;
        return plane;
    }

    public void SetPlane(int channel, Av1PooledArray<float> samples, int width, int height, int horizontalShift, int verticalShift)
    {
        ArgumentNullException.ThrowIfNull(samples);
        _planes[channel]?.Dispose();
        _planes[channel] = samples;
        HasPlanes = true;
        _planeWidths[channel] = width;
        _planeHeights[channel] = height;
        _horizontalShifts[channel] = horizontalShift;
        _verticalShifts[channel] = verticalShift;
    }

    public void Dispose()
    {
        Modular.Dispose();
        Patches?.Dispose();
        Patches = null;
        Splines?.Dispose();
        Splines = null;
        for (var i = 0; i < _planes.Length; i++)
        {
            _planes[i]?.Dispose();
            _planes[i] = null;
        }
    }
}
