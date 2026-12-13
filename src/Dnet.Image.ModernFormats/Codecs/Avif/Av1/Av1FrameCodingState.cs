// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1FrameCodingState : IDisposable
{
    private readonly AllocationScope _scope;
    private readonly Av1FrameBuffer?[] _slots = new Av1FrameBuffer?[Av1Constants.NumRefFrames];
    private readonly bool[] _refValid = new bool[Av1Constants.NumRefFrames];
    private Av1PooledArray<ushort>? _contexts;

    public Av1FrameCodingState(AllocationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    public Av1FrameState State { get; } = new();

    public Av1PostFilter PostFilter { get; } = new();

    public Av1ReferenceFrames References { get; } = new();

    public Av1TileScratch? Scratch { get; private set; }

    public Av1InterScratch? InterScratch { get; private set; }

    public Av1FrameBuffer? CurrentFrame { get; private set; }

    public ReadOnlySpan<Av1FrameBuffer?> Slots => _slots;

    public Span<bool> RefValid => _refValid;

    public Span<ushort> FrameContext => _contexts!.Span[..Av1CdfLayout.TotalLength];

    public Span<ushort> TileContext => _contexts!.Span.Slice(Av1CdfLayout.TotalLength, Av1CdfLayout.TotalLength);

    public Span<ushort> SavedContext => _contexts!.Span.Slice(2 * Av1CdfLayout.TotalLength, Av1CdfLayout.TotalLength);

    public Av1FrameBuffer BeginFrame(Av1SequenceHeader sequence, Av1FrameHeader header, int? decodedMiRows = null)
    {
        Scratch ??= new Av1TileScratch(_scope);
        _contexts ??= Av1PooledArray<ushort>.Rent(_scope, 3L * Av1CdfLayout.TotalLength, clear: false);

        var frame = new Av1FrameBuffer(sequence, header);
        CurrentFrame?.Release();
        CurrentFrame = frame;
        frame.Allocate(_scope, decodedMiRows);

        // The reference frames of the frame, and load_previous_segment_ids
        References.Clear();
        Av1FrameBuffer? segmentationSource = null;
        if (!header.FrameIsIntra)
        {
            for (var i = 0; i < Av1Constants.RefsPerFrame; i++)
            {
                var reference = _slots[header.RefFrameIdx[i]] ?? throw Av1Errors.Invalid("a frame refers to an empty reference slot.");
                References.Set(Av1Constants.LastFrame + i, reference, sequence, header);
            }
        }

        if (header.PrimaryRefFrame is not Av1Constants.PrimaryRefNone && header.SegmentationEnabled)
        {
            var previous = _slots[header.RefFrameIdx[header.PrimaryRefFrame]] ?? throw Av1Errors.Invalid("a frame refers to an empty reference slot.");
            if (previous.Header.MiCols == header.MiCols && previous.Header.MiRows == header.MiRows)
                segmentationSource = previous;
        }

        if (!header.FrameIsIntra || header.AllowIntrabc)
            InterScratch ??= new Av1InterScratch(_scope);

        Scratch.PrepareAboveContext(_scope, header.MiCols);
        State.Prepare(_scope, sequence, header, segmentationSource);
        if (header.UseRefFrameMvs)
            Av1MotionField.Estimate(sequence, header, References, State.MotionFieldMvs);

        // init_non_coeff_cdfs and init_coeff_cdfs, or load_cdfs
        var frameContext = FrameContext;
        if (header.PrimaryRefFrame is Av1Constants.PrimaryRefNone)
        {
            Av1CdfLayout.InitializeNonCoefficients(frameContext);
            var index = header.BaseQIdx switch
            {
                <= 20 => 0,
                <= 60 => 1,
                <= 120 => 2,
                _ => 3,
            };

            Av1CdfLayout.InitializeCoefficients(frameContext, index);
        }
        else
        {
            var reference = _slots[header.RefFrameIdx[header.PrimaryRefFrame]] ?? throw Av1Errors.Invalid("a frame refers to an empty reference slot.");
            reference.Cdfs.CopyTo(frameContext);
            Av1CdfLayout.ResetCounters(frameContext);
        }

        return frame;
    }

    public Span<ushort> BeginTile()
    {
        var tileContext = TileContext;
        BeginTile(tileContext);
        return tileContext;
    }

    public void BeginTile(Span<ushort> tileContext)
    {
        FrameContext.CopyTo(tileContext);
        Av1Tables.DefaultIntraFrameYModeCdf.CopyTo(tileContext[Av1CdfLayout.IntraFrameYMode..]);
    }

    public void EndTile(Av1FrameHeader header, int tileNum) => EndTile(header, tileNum, TileContext);

    public void EndTile(Av1FrameHeader header, int tileNum, ReadOnlySpan<ushort> tileContext)
    {
        if (!header.DisableFrameEndUpdateCdf && tileNum == header.ContextUpdateTileId)
            tileContext.CopyTo(SavedContext);
    }

    public void EndTiles(Av1FrameHeader header)
    {
        if (!header.DisableFrameEndUpdateCdf)
            SavedContext.CopyTo(FrameContext);
    }

    public Av1FrameBuffer StoreFrame()
    {
        var frame = CurrentFrame ?? throw new InvalidOperationException("No frame is being coded.");
        var header = frame.Header;

        // Section 7.19 "Motion field motion vector storage process", and the segmentation map of the frame
        if (!header.FrameIsIntra && frame.Sequence.EnableRefFrameMvs)
            frame.SaveMotionField(_scope, State.RefFrames, State.Mvs);

        if (header.SegmentationEnabled)
        {
            var segmentIds = header.SegmentationUpdateMap ? State.SegmentIds : State.PrevSegmentIds;
            if (!segmentIds.IsEmpty)
                frame.SaveSegmentIds(_scope, segmentIds);
        }

        References.Clear();

        // Section 7.20 "Reference frame update process"
        FrameContext.CopyTo(frame.Cdfs);
        for (var i = 0; i < Av1Constants.NumRefFrames; i++)
        {
            if (((header.RefreshFrameFlags >> i) & 1) is not 0)
                SetSlot(i, frame);
        }

        CurrentFrame = null;
        return frame;
    }

    public void SetSlot(int index, Av1FrameBuffer frame)
    {
        if (!ReferenceEquals(_slots[index], frame))
        {
            frame.AddReference();
            _slots[index]?.Release();
            _slots[index] = frame;
        }

        _refValid[index] = true;
    }

    public void ReleaseSlots()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i]?.Release();
            _slots[i] = null;
            _refValid[i] = false;
        }
    }

    public void Dispose()
    {
        ReleaseSlots();
        CurrentFrame?.Release();
        CurrentFrame = null;
        State.Dispose();
        PostFilter.Dispose();
        Scratch?.Dispose();
        Scratch = null;
        InterScratch?.Dispose();
        InterScratch = null;
        References.Clear();
        _contexts?.Dispose();
        _contexts = null;
    }
}
