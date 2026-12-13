// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class JpegXlCodestreamWalker : IDisposable
{
    private readonly AllocationScope _scope;
    private readonly InputResourceTracker _tracker;
    private readonly JpegXlCodestreamBuffer _pending;
    private readonly JpegXlBitReader _reader = new();
    private Phase _phase;
    private bool _previewPending;
    private bool _attemptNeeded;
    private long _payloadRemaining;
    private long[] _checkpoints = [];
    private int _nextCheckpoint;
    private bool _bufferPayload;

    public JpegXlCodestreamWalker(AllocationScope scope, InputResourceTracker tracker)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(tracker);
        _scope = scope;
        _tracker = tracker;
        _pending = new JpegXlCodestreamBuffer(scope);
    }

    private enum Phase
    {
        ImageHeader,
        FrameHeader,
        FramePayload,
        End,
    }

    public JpegXlImageHeader? ImageHeader { get; private set; }

    public byte[]? IccProfile { get; private set; }

    public JpegXlFrameHeader? FrameHeader { get; private set; }

    public JpegXlToc? Toc { get; private set; }

    public bool IsPreviewFrame { get; private set; }

    public WebPPayloadBuffer? Payload { get; private set; }

    public bool IsComplete => _phase == Phase.End;

    public bool HasPendingBytes => _pending.Length > 0;

    public void BeginPayload(bool buffer)
    {
        if (_phase != Phase.FramePayload || Toc is null)
            throw new InvalidOperationException("No frame header was reported.");

        _bufferPayload = buffer;
        _checkpoints = [];
        _nextCheckpoint = 0;
        Payload?.Dispose();
        Payload = buffer ? new WebPPayloadBuffer(_scope, Toc.TotalLength) : null;
    }

    public void SetPayloadCheckpoints(long[] checkpoints)
    {
        ArgumentNullException.ThrowIfNull(checkpoints);
        if (_phase != Phase.FramePayload || !_bufferPayload)
            throw new InvalidOperationException("The payload of no frame is being buffered.");

        _checkpoints = checkpoints;
        _nextCheckpoint = 0;
    }

    public void ReleasePayload()
    {
        Payload?.Dispose();
        Payload = null;
    }

    public JpegXlCodestreamEvent Feed(ReadOnlySpan<byte> data, out int consumed)
    {
        consumed = 0;
        switch (_phase)
        {
            case Phase.ImageHeader:
                Take(data, ref consumed);
                if (!TryParseImageHeader())
                    return JpegXlCodestreamEvent.None;

                _phase = Phase.FrameHeader;
                _previewPending = ImageHeader!.PreviewSize is not null;
                _attemptNeeded = _pending.Length > 0;
                return JpegXlCodestreamEvent.ImageHeader;

            case Phase.FrameHeader:
                Take(data, ref consumed);
                if (!TryParseFrameHeader())
                    return JpegXlCodestreamEvent.None;

                _phase = Phase.FramePayload;
                _payloadRemaining = Toc!.TotalLength;
                return JpegXlCodestreamEvent.FrameHeader;

            case Phase.FramePayload:
                return FeedPayload(data, ref consumed);

            default:
                return JpegXlCodestreamEvent.None;
        }
    }

    public void Dispose()
    {
        Payload?.Dispose();
        Payload = null;
        _pending.Dispose();
    }

    private void Take(ReadOnlySpan<byte> data, ref int consumed)
    {
        if (data.IsEmpty)
            return;

        _pending.Append(data);
        consumed = data.Length;
        _attemptNeeded = true;
    }

    private JpegXlCodestreamEvent FeedPayload(ReadOnlySpan<byte> data, ref int consumed)
    {
        // The payload is taken up to the next checkpoint, then up to its end
        var total = Toc!.TotalLength;
        var limit = _nextCheckpoint < _checkpoints.Length ? _checkpoints[_nextCheckpoint] : total;
        var allowed = limit - (total - _payloadRemaining);

        // The bytes received with the headers come first
        if (_pending.Length > 0 && allowed > 0)
        {
            var count = (int)Math.Min(_pending.Length, allowed);
            if (_bufferPayload)
            {
                Payload!.Append(_pending.Span[..count]);
            }

            _pending.Discard(count);
            _payloadRemaining -= count;
            allowed -= count;
        }

        if (allowed > 0 && !data.IsEmpty)
        {
            var count = (int)Math.Min(data.Length, allowed);
            if (_bufferPayload)
            {
                Payload!.Append(data[..count]);
            }

            consumed = count;
            _payloadRemaining -= count;
            allowed -= count;
        }

        if (allowed == 0 && limit < total)
        {
            _nextCheckpoint++;
            return JpegXlCodestreamEvent.PayloadCheckpoint;
        }

        if (_payloadRemaining > 0)
            return JpegXlCodestreamEvent.None;

        _phase = !IsPreviewFrame && FrameHeader!.IsLast ? Phase.End : Phase.FrameHeader;
        _attemptNeeded = _pending.Length > 0;
        return JpegXlCodestreamEvent.FrameComplete;
    }

    private bool TryParseImageHeader()
    {
        if (!_attemptNeeded)
            return false;

        _attemptNeeded = false;
        _reader.Reset(_pending.Data, 0, _pending.Length);
        JpegXlImageHeader header;
        byte[]? icc = null;
        try
        {
            header = JpegXlImageHeader.Read(_reader);
            if (header.ColorEncoding.WantIcc)
            {
                var limits = _tracker.Limits;
                icc = JpegXlIccDecoder.Read(_reader, _scope, limits.MaxMetadataBytes - _tracker.MetadataBytes, limits);
            }

            _reader.ZeroPadToByte();
        }
        catch (ImageException) when (_reader.IsOverrun)
        {
            // The bits that are missing were read as zeros: what failed is not what the file says
            return false;
        }

        if (_reader.IsOverrun)
            return false;

        if (icc is not null)
        {
            _tracker.ChargeMetadataBytes(icc.Length);
        }

        ImageHeader = header;
        IccProfile = icc;
        _pending.Discard((int)_reader.BytesConsumed);
        return true;
    }

    private bool TryParseFrameHeader()
    {
        if (!_attemptNeeded)
            return false;

        _attemptNeeded = false;
        _reader.Reset(_pending.Data, 0, _pending.Length);
        JpegXlFrameHeader header;
        JpegXlToc toc;
        try
        {
            header = JpegXlFrameHeader.Read(_reader, ImageHeader!, _previewPending);
            toc = JpegXlToc.Read(_reader, header.SectionCount, _scope);
        }
        catch (ImageException) when (_reader.IsOverrun)
        {
            return false;
        }

        if (_reader.IsOverrun)
            return false;

        IsPreviewFrame = _previewPending;
        _previewPending = false;
        FrameHeader = header;
        Toc = toc;
        ReleasePayload();
        _pending.Discard((int)_reader.BytesConsumed);
        return true;
    }
}
