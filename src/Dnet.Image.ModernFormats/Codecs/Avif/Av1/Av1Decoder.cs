// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.ExceptionServices;

namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1Decoder : IDisposable
{
    private readonly AllocationScope _scope;
    private readonly int _operatingPoint;
    private readonly InputResourceTracker? _tracker;
    private readonly Av1FrameCodingState _coding;
    private readonly Av1SymbolDecoder _symbols = new();
    private Av1SequenceHeader? _sequence;
    private Av1FrameBuffer? _heldOutput;
    private int _heldSpatialId;
    private bool _seenFrameHeader;
    private int _tileNum;
    private byte[] _data = [];
    private int _position;
    private int _end;

    // The decode window: the tiles of the frame being decoded that are decoded (null for every tile), and whether a frame was
    // decoded for the window
    private bool[]? _windowTiles;
    private bool _isWindowUsed;

    public Av1Decoder(AllocationScope scope, InputResourceTracker? tracker = null, int operatingPoint = 0)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
        _coding = new Av1FrameCodingState(scope);
        _tracker = tracker;
        _operatingPoint = operatingPoint;
    }

    public const int DecodeWindowMargin = 64;

    public Rectangle? DecodeWindow { get; set; }

    public int SkippedTileCount { get; private set; }

    public Av1InLoopFilters InLoopFilters { get; set; } = Av1InLoopFilters.All;

    public int MaxDegreeOfParallelism { get; set; } = 1;

    public bool OutputAllLayers { get; set; }

    public int MaxSpatialLayer { get; set; } = Av1ObuHeader.MaxSpatialId;

    public int OutputSpatialId { get; private set; }

    public Av1Tools Tools => _coding.Scratch?.Tools ?? Av1Tools.None;

    public Av1SequenceHeader? Sequence => _sequence;

    public void SetInput(byte[] data, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, data.Length - length);
        _data = data;
        _position = offset;
        _end = offset + length;
    }

    public Av1FrameBuffer? DecodeNextOutputFrame(CancellationToken cancellationToken)
    {
        while (_position < _end)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var obu = Av1ObuHeader.Read(_data.AsSpan(_position, _end - _position));
            var isOutside = _sequence is not null && obu.IsOutsideOperatingPoint(_sequence.OperatingPointIdc, MaxSpatialLayer);

            // Section 7.5 "Ordering of OBUs": the units of a frame belong to one temporal unit, so a temporal delimiter
            // cannot come between the header and the last tile group of a frame. This is checked before the held frame is
            // returned, so that the error is not deferred to a call that the caller may never make.
            if (obu.Type is Av1Constants.ObuTemporalDelimiter && _seenFrameHeader)
                throw Av1Errors.Invalid("a temporal delimiter starts a temporal unit before the tiles of the frame are complete.");

            // The frame of the highest spatial layer is known when the temporal unit ends: the unit that starts the next
            // one is read by the next call
            if (_heldOutput is not null && !isOutside && StartsTemporalUnit(obu))
                return TakeHeldOutput();

            var payloadOffset = _position + obu.HeaderLength;
            _position += obu.TotalLength;
            if (isOutside)
                continue;

            Av1FrameBuffer? output = null;
            switch (obu.Type)
            {
                case Av1Constants.ObuSequenceHeader:
                    ReadSequenceHeader(_data.AsSpan(payloadOffset, obu.PayloadLength));
                    break;
                case Av1Constants.ObuFrameHeader:
                    if (_seenFrameHeader)
                        throw Av1Errors.Invalid("a frame header starts before the tiles of the previous frame are complete.");

                    output = ReadFrameHeader(obu, payloadOffset, isFrameObu: false, cancellationToken);
                    break;
                case Av1Constants.ObuRedundantFrameHeader:
                    if (!_seenFrameHeader)
                        throw Av1Errors.Invalid("a redundant frame header has no frame header to repeat.");

                    break;
                case Av1Constants.ObuFrame:
                    if (_seenFrameHeader)
                        throw Av1Errors.Invalid("a frame header starts before the tiles of the previous frame are complete.");

                    output = ReadFrameHeader(obu, payloadOffset, isFrameObu: true, cancellationToken);
                    break;
                case Av1Constants.ObuTileGroup:
                    if (!_seenFrameHeader)
                        throw Av1Errors.Invalid("a tile group has no frame header.");

                    output = ReadTileGroup(payloadOffset, obu.PayloadLength, isFrameObu: false, cancellationToken);
                    break;
                case Av1Constants.ObuTileList:
                    throw Av1Errors.Unsupported("large scale tile decoding");
                default:
                    // Metadata, padding and reserved units do not take part in the decoding of the frames. A temporal delimiter
                    // resets SeenFrameHeader, which is already 0: its placement is checked above
                    break;
            }

            if (output is null)
                continue;

            if (OutputAllLayers || DecodedSpatialLayerCount <= 1)
            {
                OutputSpatialId = obu.SpatialId;
                return output;
            }

            // A higher spatial layer of the temporal unit replaces the frame of the layers below, which is decoded without
            // being shown: its pixels are charged like those of a hidden frame
            var lower = _heldOutput;
            _heldOutput = output;
            _heldSpatialId = obu.SpatialId;
            if (lower is not null)
            {
                var pixels = (long)lower.Header.UpscaledWidth * lower.Header.FrameHeight;
                lower.Release();
                _tracker?.ChargeHiddenPixels(pixels);
            }
        }

        if (_seenFrameHeader)
            throw Av1Errors.Truncated();

        return TakeHeldOutput();
    }

    // The number of spatial layers of the selected operating point that are decoded
    private int DecodedSpatialLayerCount => _sequence is null ? 0 : int.PopCount((_sequence.OperatingPointIdc >> 8) & ((2 << MaxSpatialLayer) - 1) & 0xF);

    // Section 7.5 "Ordering of OBUs": a temporal unit starts with a temporal delimiter, and its units are in non-decreasing
    // order of spatial layer. A layer has one shown frame in a temporal unit, its last one, so a frame of the layer of the
    // held frame, or of a layer below, belongs to the next temporal unit (samples and items have no temporal delimiter)
    private bool StartsTemporalUnit(in Av1ObuHeader obu)
    {
        return obu.Type is Av1Constants.ObuTemporalDelimiter
            || ((obu.Type is Av1Constants.ObuFrameHeader or Av1Constants.ObuFrame) && obu.SpatialId <= _heldSpatialId);
    }

    private Av1FrameBuffer? TakeHeldOutput()
    {
        var output = _heldOutput;
        _heldOutput = null;
        if (output is not null)
            OutputSpatialId = _heldSpatialId;

        return output;
    }

    private void ReadSequenceHeader(ReadOnlySpan<byte> payload)
    {
        var sequence = Av1SequenceHeader.Parse(payload, _operatingPoint);
        if (_sequence is not null && !_sequence.IsSameSequence(sequence))
        {
            // Section 7.5 "Ordering of OBUs": a new coded video sequence starts with a temporal unit, so it cannot start
            // between the header and the tiles of a frame, whose reference frames are the buffers of the slots
            if (_seenFrameHeader)
                throw Av1Errors.Invalid("a sequence header starts a new sequence before the tiles of the frame are complete.");

            // A new coded video sequence does not refer to the frames of the previous one
            _coding.ReleaseSlots();
        }

        _sequence = sequence;
    }

    // Sections 5.9.1 "General frame header OBU syntax" and 5.10 "Frame OBU syntax"
    private Av1FrameBuffer? ReadFrameHeader(in Av1ObuHeader obu, int payloadOffset, bool isFrameObu, CancellationToken cancellationToken)
    {
        var sequence = _sequence ?? throw Av1Errors.Invalid("a frame header has no sequence header.");
        var payload = _data.AsSpan(payloadOffset, obu.PayloadLength);
        var reader = new Av1BitReader(payload);
        var header = Av1FrameHeaderParser.Parse(ref reader, sequence, obu, _coding.Slots, _coding.RefValid);

        // A decode window applies to a single shown intra frame: a frame that follows it would read its rows that are not
        // decoded
        if (DecodeWindow is not null && (_isWindowUsed || header.ShowExistingFrame || !header.FrameIsIntra || !header.ShowFrame))
            throw new DecodeWindowNotApplicableException();

        if (header.ShowExistingFrame)
        {
            if (isFrameObu)
                throw Av1Errors.Invalid("a frame OBU shows an existing frame.");

            reader.ReadTrailingBits();
            return ShowExistingFrame(header);
        }

        BeginFrame(sequence, header, GetDecodedMiRows(sequence, header));
        _seenFrameHeader = true;
        _tileNum = 0;
        if (!isFrameObu)
        {
            reader.ReadTrailingBits();
            return null;
        }

        reader.ByteAlign();
        var headerBytes = reader.BytePosition;
        if (headerBytes > obu.PayloadLength)
            throw Av1Errors.Truncated();

        return ReadTileGroup(payloadOffset + headerBytes, obu.PayloadLength - headerBytes, isFrameObu: true, cancellationToken);
    }

    private Av1FrameBuffer ShowExistingFrame(Av1FrameHeader header)
    {
        var frame = _coding.Slots[header.FrameToShowMapIdx] ?? throw Av1Errors.Invalid("a frame refers to an empty reference slot.");
        if (header.FrameType is Av1Constants.KeyFrame)
        {
            // Section 7.21 "Reference frame loading process", then the reference frame update process with every slot
            for (var i = 0; i < Av1Constants.NumRefFrames; i++)
            {
                _coding.SetSlot(i, frame);
            }
        }

        frame.AddReference();
        return frame;
    }

    // The rows of 4x4 blocks that the decode window needs, a multiple of the superblock size, and the tiles that it needs
    // (_windowTiles); null when the frame is decoded whole
    private int? GetDecodedMiRows(Av1SequenceHeader sequence, Av1FrameHeader header)
    {
        _windowTiles = null;
        SkippedTileCount = 0;
        if (DecodeWindow is not { } window)
            return null;

        var sbSize4 = sequence.Use128x128Superblock ? 32 : 16;
        var bottom4 = (((long)Math.Max(window.Bottom, 1) - 1 + DecodeWindowMargin) / Av1Constants.MiSize) + 1;
        var miRows = (int)Math.Min(header.MiRows, (bottom4 + sbSize4 - 1) / sbSize4 * sbSize4);

        // The tiles that are farther than the margin from the area. The loop restoration units are read by the superblock of
        // their top left corner and reach the right and the bottom: a tile above or on the left of the area may hold the units
        // of its samples. The columns of tiles of a frame upscaled by super-resolution are in the downscaled frame
        var top4 = ((long)window.Top - DecodeWindowMargin) / Av1Constants.MiSize;
        var left4 = ((long)window.Left - DecodeWindowMargin) / Av1Constants.MiSize;
        var right4 = (((long)Math.Max(window.Right, 1) - 1 + DecodeWindowMargin) / Av1Constants.MiSize) + 1;
        var tiles = new bool[header.TileCount];
        for (var tileRow = 0; tileRow < header.TileRows; tileRow++)
        {
            for (var tileCol = 0; tileCol < header.TileCols; tileCol++)
            {
                var isBelow = header.MiRowStarts[tileRow] >= miRows;
                var isAbove = !header.UsesLr && header.MiRowStarts[tileRow + 1] <= top4;
                var isRight = !header.UseSuperres && header.MiColStarts[tileCol] >= right4;
                var isLeft = !header.UseSuperres && !header.UsesLr && header.MiColStarts[tileCol + 1] <= left4;
                var isDecoded = !(isBelow || isAbove || isRight || isLeft);
                tiles[(tileRow * header.TileCols) + tileCol] = isDecoded;
                SkippedTileCount += isDecoded ? 0 : 1;
            }
        }

        if (miRows == header.MiRows && SkippedTileCount is 0)
            return null;

        _windowTiles = tiles;
        _isWindowUsed = true;
        return miRows;
    }

    private void BeginFrame(Av1SequenceHeader sequence, Av1FrameHeader header, int? decodedMiRows)
    {
        _scope.Limits.EnsureCanvasWithinLimits(header.UpscaledWidth, header.FrameHeight);

        // A frame that is not shown is not charged by the sink of the displayed frames
        if (!header.ShowFrame)
            _tracker?.ChargeHiddenPixels((long)header.UpscaledWidth * header.FrameHeight);

        _coding.BeginFrame(sequence, header, decodedMiRows);
    }

    // Section 5.11.1 "General tile group OBU syntax"
    private Av1FrameBuffer? ReadTileGroup(int offset, int length, bool isFrameObu, CancellationToken cancellationToken)
    {
        var frame = _coding.CurrentFrame!;
        var header = frame.Header;
        var tileCount = header.TileCount;
        var reader = new Av1BitReader(_data.AsSpan(offset, length));
        var tileStartAndEndPresent = tileCount > 1 && reader.ReadFlag();

        // Section 6.10.1 "General tile group OBU semantics": the tile group of a frame OBU has no tile positions, so it
        // holds every tile of the frame. A tile group OBU can hold a part of the tiles.
        if (tileStartAndEndPresent && isFrameObu)
            throw Av1Errors.Invalid("the tile group of a frame OBU has tile start and end positions.");

        var tgStart = 0;
        var tgEnd = tileCount - 1;
        if (tileStartAndEndPresent)
        {
            var tileBits = header.TileColsLog2 + header.TileRowsLog2;
            tgStart = (int)reader.ReadBits(tileBits);
            tgEnd = (int)reader.ReadBits(tileBits);
        }

        if (tgStart != _tileNum || tgEnd < tgStart || tgEnd >= tileCount)
            throw Av1Errors.Invalid("the tiles of a frame are not in order.");

        reader.ByteAlign();
        var position = offset + reader.BytePosition;
        var end = offset + length;
        if (position > end)
            throw Av1Errors.Truncated();

        var workers = Av1TileWorkers.GetWorkerCount(MaxDegreeOfParallelism, tgEnd - _tileNum + 1, (long)header.UpscaledWidth * header.FrameHeight);
        if (workers > 1)
        {
            DecodeTilesInParallel(frame, position, end, tgEnd, workers, cancellationToken);
        }
        else
        {
            for (; _tileNum <= tgEnd; _tileNum++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var tileSize = ReadTileSize(header, ref position, end, isLast: _tileNum == tgEnd);
                if (IsTileDecoded(_tileNum))
                {
                    DecodeTile(frame, _tileNum, position, tileSize, _symbols, _coding.Scratch!, _coding.InterScratch, _coding.TileContext, cancellationToken);
                }

                position += tileSize;
            }
        }

        if (tgEnd != tileCount - 1)
            return null;

        _coding.EndTiles(header);
        _seenFrameHeader = false;
        return DecodeFrameWrapup(frame, cancellationToken);
    }

    // Whether a tile is decoded: every tile but the ones that a decode window leaves out
    private bool IsTileDecoded(int tileNum) => _windowTiles is null || _windowTiles[tileNum];

    // Reads tile_size_minus_1 (section 5.11.1), which the last tile of a tile group does not have: it takes the rest of
    // the tile group. Advances position to the data of the tile
    private int ReadTileSize(Av1FrameHeader header, ref int position, int end, bool isLast)
    {
        int tileSize;
        if (isLast)
        {
            tileSize = end - position;
        }
        else
        {
            if (end - position < header.TileSizeBytes)
                throw Av1Errors.Truncated();

            var sizeReader = new Av1BitReader(_data.AsSpan(position, header.TileSizeBytes));
            var tileSizeMinus1 = sizeReader.ReadLittleEndian(header.TileSizeBytes);
            position += header.TileSizeBytes;
            if (tileSizeMinus1 >= (uint)(end - position))
                throw Av1Errors.Truncated();

            tileSize = (int)tileSizeMinus1 + 1;
        }

        if (tileSize is 0)
            throw Av1Errors.Truncated();

        return tileSize;
    }

    private void DecodeTile(Av1FrameBuffer frame, int tileNum, int position, int tileSize, Av1SymbolDecoder symbols, Av1TileScratch scratch, Av1InterScratch? interScratch, Span<ushort> tileContext, CancellationToken cancellationToken)
    {
        var header = frame.Header;
        var tileRow = tileNum / header.TileCols;
        var tileCol = tileNum % header.TileCols;

        // init_symbol: the tile decodes with a copy of the frame context, and with the default intra frame y mode distributions
        _coding.BeginTile(tileContext);
        symbols.Initialize(_data, position, tileSize, header.DisableCdfUpdate);

        var decoder = new Av1TileCoder(frame, _coding.State, symbols, scratch, _coding.References, interScratch, tileContext, cancellationToken);
        decoder.DecodeTile(tileRow, tileCol, frame.DecodedMiRows);

        symbols.Exit();
        _coding.EndTile(header, tileNum, tileContext);
    }

    // Decodes the tiles of a tile group by several workers, each taking the next tile that is left. The tile sizes are read
    // first, on the calling thread; the tiles before the first size that cannot be read are decoded, and its error comes
    // after theirs, as in a sequential decoding. The first worker uses the state of the decoder, the other ones a state of
    // their own, rented here before any tile starts
    private void DecodeTilesInParallel(Av1FrameBuffer frame, int position, int end, int tgEnd, int workers, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = frame.Header;
        var first = _tileNum;
        var count = tgEnd - first + 1;
        var positions = new int[count];
        var sizes = new int[count];
        ExceptionDispatchInfo? sizeError = null;
        var located = 0;
        while (located < count)
        {
            try
            {
                sizes[located] = ReadTileSize(header, ref position, end, isLast: first + located == tgEnd);
            }
            catch (InvalidImageContentException ex)
            {
                sizeError = ExceptionDispatchInfo.Capture(ex);
                break;
            }

            positions[located] = position;
            position += sizes[located];
            located++;
        }

        workers = Math.Min(workers, located);
        var states = new TileWorker?[Math.Max(workers - 1, 0)];
        try
        {
            for (var i = 0; i < states.Length; i++)
            {
                states[i] = new TileWorker(_scope, header);
            }

            if (located > 0)
            {
                Av1TileWorkers.Run(workers, located, (worker, tile) =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!IsTileDecoded(first + tile))
                        return;

                    if (worker is 0)
                    {
                        DecodeTile(frame, first + tile, positions[tile], sizes[tile], _symbols, _coding.Scratch!, _coding.InterScratch, _coding.TileContext, cancellationToken);
                    }
                    else
                    {
                        var state = states[worker - 1]!;
                        DecodeTile(frame, first + tile, positions[tile], sizes[tile], state.Symbols, state.Scratch, state.InterScratch, state.Context.Span, cancellationToken);
                    }
                });
            }

            foreach (var state in states)
            {
                _coding.Scratch!.Tools |= state!.Scratch.Tools;
            }
        }
        finally
        {
            foreach (var state in states)
            {
                state?.Dispose();
            }
        }

        sizeError?.Throw();
        _tileNum = tgEnd + 1;
    }

    // Section 7.4 "Decode frame wrapup process"
    private Av1FrameBuffer? DecodeFrameWrapup(Av1FrameBuffer frame, CancellationToken cancellationToken)
    {
        var header = frame.Header;
        _coding.PostFilter.Apply(_scope, frame, _coding.State, InLoopFilters, cancellationToken, maxDegreeOfParallelism: MaxDegreeOfParallelism);
        _coding.StoreFrame();
        if (header.ShowFrame)
            return frame;

        frame.Release();
        return null;
    }

    public void Dispose()
    {
        _heldOutput?.Release();
        _heldOutput = null;
        _coding.Dispose();
    }

    // What a worker that decodes tiles at the same time as the decoder needs of its own: a symbol decoder, the
    // distributions of its tile, the working buffers of the blocks (above context included) and of the inter prediction
    private sealed class TileWorker : IDisposable
    {
        public TileWorker(AllocationScope scope, Av1FrameHeader header)
        {
            try
            {
                Scratch = new Av1TileScratch(scope);
                Scratch.PrepareAboveContext(scope, header.MiCols);
                if (!header.FrameIsIntra || header.AllowIntrabc)
                    InterScratch = new Av1InterScratch(scope);

                Context = Av1PooledArray<ushort>.Rent(scope, Av1CdfLayout.TotalLength, clear: false);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public Av1SymbolDecoder Symbols { get; } = new();

        public Av1TileScratch Scratch { get; }

        public Av1InterScratch? InterScratch { get; }

        public Av1PooledArray<ushort> Context { get; }

        public void Dispose()
        {
            Scratch?.Dispose();
            InterScratch?.Dispose();
            Context?.Dispose();
        }
    }
}
