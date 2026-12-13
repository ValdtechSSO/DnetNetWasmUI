// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal abstract class HeifDecodeObserver : IImageDecodeObserver
{
    public abstract void OnHeaderComplete(HeifStructureParser structure);

    public abstract void OnImageData(HeifStructureParser structure);

    public abstract void OnSequenceSample(HeifStructureParser structure, WebPPayloadBuffer color, WebPPayloadBuffer? alpha);

    public virtual void OnSequenceEnd(HeifStructureParser structure)
    {
    }

    public abstract bool TryWriteSequenceFrame(HeifStructureParser structure, FrameDuration duration, out bool proceed);

    public virtual bool TrySkipSequenceFrame(HeifStructureParser structure, out bool proceed)
        => throw new InvalidOperationException("The format does not read the edit lists that leave images out.");

    public abstract DecodedResult GetResult();

    protected static Rectangle GetOutputArea(ImageDecodeRequest request, Rectangle crop, ImageFormat format)
    {
        ArgumentNullException.ThrowIfNull(request);
        var area = request.GetRegion(crop.Size, format);
        return new Rectangle(crop.X + area.X, crop.Y + area.Y, area.Width, area.Height);
    }

    protected static HeifGridWindow GetGridWindow(HeifImagePlan plan, Rectangle area)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var color = plan.Color;
        if (plan.Alpha is { } alpha && (alpha.IsGrid != color.IsGrid || alpha.Columns != color.Columns || alpha.Rows != color.Rows || alpha.TileSize != color.TileSize))
            return HeifGridWindow.All(color);

        return HeifGridWindow.Create(color, area);
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}
