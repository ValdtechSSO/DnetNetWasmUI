// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class HeifTrack : IDisposable
{
    private Av1PooledArray<long>? _sampleOffsets;
    private Av1PooledArray<int>? _sampleSizes;
    private Av1PooledArray<long>? _presentationTimes;
    private Av1PooledArray<byte>? _configurationRecord;

    // The samples of the movie fragments are appended to the tables, which then only hold the samples that are still to
    // be read: the index of the first one, and the duration of each (the 'stts' runs describe the samples of the 'moov' box)
    private Av1PooledArray<uint>? _fragmentDurations;
    private int _firstLocated;
    private int _locatedCount;

    public uint Id { get; set; }

    public ulong Duration { get; set; }

    public uint HandlerType { get; set; }

    public uint Timescale { get; set; }

    public List<uint> AuxiliaryOf { get; } = [];

    public List<uint> PremultipliedBy { get; } = [];

    public bool HasEditList { get; set; }

    public bool IsRepeating { get; set; }

    public ulong SegmentDuration { get; set; }

    public List<(ulong SegmentDuration, long MediaTime)> Edits { get; } = [];

    public HeifCodecBinding? Binding { get; set; }

    public bool HasCodedSampleEntry => Binding is not null;

    public Size Size { get; set; }

    public Rectangle? CleanAperture { get; set; }

    public Rectangle Crop => CleanAperture ?? new Rectangle(0, 0, Size.Width, Size.Height);

    public ExifOrientation Orientation { get; set; } = ExifOrientation.TopLeft;

    public int BitDepth { get; set; }

    public bool IsMonochrome { get; set; }

    public int SubsamplingX { get; set; }

    public int SubsamplingY { get; set; }

    public ReadOnlySpan<byte> ConfigurationRecord => _configurationRecord is { } record ? record.Span : default;

    public void SetConfigurationRecord(AllocationScope scope, ReadOnlySpan<byte> record)
    {
        _configurationRecord?.Dispose();
        _configurationRecord = null;
        _configurationRecord = Av1PooledArray<byte>.Rent(scope, record.Length, clear: false);
        record.CopyTo(_configurationRecord.Span);
    }

    public byte[]? AuxiliaryType { get; set; }

    public CicpColorDescription? Nclx { get; set; }

    public PixelAspectRatio? PixelAspectRatio { get; set; }

    public ContentLightLevel? ContentLightLevel { get; set; }

    public MasteringDisplayColorVolume? MasteringDisplay { get; set; }

    public (int Offset, int Length) IccProfile { get; set; }

    public (int Offset, int Length) Meta { get; set; }

    public long SampleCount { get; set; }

    public int LocatedSampleCount => _firstLocated + _locatedCount;

    public uint SampleDescriptionIndex { get; set; }

    public bool HasTrackExtends { get; set; }

    public uint DefaultSampleDescriptionIndex { get; set; }

    public uint DefaultSampleDuration { get; set; }

    public uint DefaultSampleSize { get; set; }

    public List<(uint Count, uint Delta)> Durations { get; } = [];

    public ulong MediaDuration { get; set; }

    public uint LastSampleDuration { get; set; }

    public bool IsAlphaOf(HeifCodecBinding binding) => AuxiliaryType is null || binding.IsAlphaAuxiliaryType(AuxiliaryType);

    public long GetSampleOffset(int index) => _sampleOffsets!.Span[index - _firstLocated];

    public int GetSampleSize(int index) => _sampleSizes!.Span[index - _firstLocated];

    public uint GetSampleDuration(int index)
    {
        if (_fragmentDurations is { } durations)
            return durations.Span[index - _firstLocated];

        long first = 0;
        foreach (var (count, delta) in Durations)
        {
            if (index < first + count)
                return delta;

            first += count;
        }

        return 0;
    }

    public long FirstPresentationTime { get; set; }

    public uint LastPresentedDuration { get; set; }

    public uint GetPresentationDuration(int index)
    {
        if (_presentationTimes is not { } times)
            return GetSampleDuration(index);

        // The presentation times are sorted and distinct, and the differences of consecutive ones fit in 32 bits
        var span = times.Span;
        return index + 1 < span.Length ? (uint)(span[index + 1] - span[index]) : LastPresentedDuration;
    }

    public Span<long> AllocatePresentationTimes(AllocationScope scope)
    {
        _presentationTimes?.Dispose();
        _presentationTimes = null;
        _presentationTimes = Av1PooledArray<long>.Rent(scope, LocatedSampleCount);
        return _presentationTimes.Span;
    }

    public void AllocateSamples(AllocationScope scope, int count, out Span<long> offsets, out Span<int> sizes)
    {
        _sampleOffsets?.Dispose();
        _sampleOffsets = null;
        _sampleSizes?.Dispose();
        _sampleSizes = null;
        _sampleOffsets = Av1PooledArray<long>.Rent(scope, count);
        _sampleSizes = Av1PooledArray<int>.Rent(scope, count);
        _firstLocated = 0;
        _locatedCount = count;
        offsets = _sampleOffsets.Span[..count];
        sizes = _sampleSizes.Span[..count];
    }

    public void AppendSamples(AllocationScope scope, int firstNeeded, int count, out Span<long> offsets, out Span<int> sizes, out Span<uint> durations)
    {
        firstNeeded = Math.Clamp(firstNeeded, _firstLocated, LocatedSampleCount);
        var kept = LocatedSampleCount - firstNeeded;
        var total = checked(kept + count);

        // The samples that are still to be read are set aside while the tables are replaced
        using var keptOffsets = Av1PooledArray<long>.Rent(scope, kept);
        using var keptSizes = Av1PooledArray<int>.Rent(scope, kept);
        using var keptDurations = Av1PooledArray<uint>.Rent(scope, kept);
        for (var i = 0; i < kept; i++)
        {
            keptOffsets.Span[i] = GetSampleOffset(firstNeeded + i);
            keptSizes.Span[i] = GetSampleSize(firstNeeded + i);
            keptDurations.Span[i] = GetSampleDuration(firstNeeded + i);
        }

        Dispose();
        _firstLocated = firstNeeded;
        _locatedCount = 0;
        _sampleOffsets = Av1PooledArray<long>.Rent(scope, total);
        _sampleSizes = Av1PooledArray<int>.Rent(scope, total);
        _fragmentDurations = Av1PooledArray<uint>.Rent(scope, total);
        keptOffsets.Span[..kept].CopyTo(_sampleOffsets.Span);
        keptSizes.Span[..kept].CopyTo(_sampleSizes.Span);
        keptDurations.Span[..kept].CopyTo(_fragmentDurations.Span);
        _locatedCount = total;
        offsets = _sampleOffsets.Span.Slice(kept, count);
        sizes = _sampleSizes.Span.Slice(kept, count);
        durations = _fragmentDurations.Span.Slice(kept, count);
    }

    public void Dispose()
    {
        _sampleOffsets?.Dispose();
        _sampleOffsets = null;
        _sampleSizes?.Dispose();
        _sampleSizes = null;
        _fragmentDurations?.Dispose();
        _fragmentDurations = null;
        _presentationTimes?.Dispose();
        _presentationTimes = null;
        _configurationRecord?.Dispose();
        _configurationRecord = null;
    }
}
