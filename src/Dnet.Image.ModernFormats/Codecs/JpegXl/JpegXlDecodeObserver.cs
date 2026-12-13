// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class JpegXlDecodeObserver : IImageDecodeObserver
{
    public abstract void OnHeaderComplete(JpegXlStructureParser structure);

    public abstract bool OnFrame(JpegXlStructureParser structure, JpegXlFrameHeader frame, JpegXlToc toc, WebPPayloadBuffer sections);

    public virtual long[] GetPayloadCheckpoints(JpegXlStructureParser structure, JpegXlFrameHeader frame, JpegXlToc toc) => [];

    public virtual void OnFramePartial(JpegXlStructureParser structure, JpegXlFrameHeader frame, JpegXlToc toc, WebPPayloadBuffer sections, int checkpoint)
    {
    }

    public virtual bool WantsFrames => true;

    public virtual bool EndsAtHeader(JpegXlStructureParser structure) => false;

    public virtual bool WantsFrame(JpegXlStructureParser structure, JpegXlFrameHeader frame) => WantsFrames;

    public virtual bool OnFrameSkipped(JpegXlStructureParser structure, JpegXlFrameHeader frame) => false;

    public virtual bool WantsJpegReconstructionData => false;

    public virtual void OnJpegReconstructionData(ReadOnlySpan<byte> payload)
    {
    }

    public virtual void OnMetadataBox(uint type, ReadOnlySpan<byte> payload)
    {
    }

    public virtual void OnEnd(JpegXlStructureParser structure)
    {
    }

    public abstract DecodedResult GetResult();

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}
