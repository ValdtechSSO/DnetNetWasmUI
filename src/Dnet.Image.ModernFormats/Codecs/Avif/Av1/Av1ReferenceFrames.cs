// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class Av1ReferenceFrames
{
    private const int NoScale = 1 << Av1Constants.RefScaleShift;

    private readonly Av1FrameBuffer?[] _frames = new Av1FrameBuffer?[Av1Constants.TotalRefsPerFrame];
    private readonly int[] _xScale = new int[Av1Constants.TotalRefsPerFrame];
    private readonly int[] _yScale = new int[Av1Constants.TotalRefsPerFrame];

    public void Clear()
    {
        Array.Clear(_frames);
        Array.Fill(_xScale, NoScale);
        Array.Fill(_yScale, NoScale);
    }

    public void Set(int refFrame, Av1FrameBuffer reference, Av1SequenceHeader sequence, Av1FrameHeader header)
    {
        var referenceSequence = reference.Sequence;
        if (referenceSequence.BitDepth != sequence.BitDepth
            || referenceSequence.SubsamplingX != sequence.SubsamplingX
            || referenceSequence.SubsamplingY != sequence.SubsamplingY
            || referenceSequence.PlaneCount != sequence.PlaneCount)
        {
            throw Av1Errors.Invalid("a reference frame does not have the format of the frame.");
        }

        // The requirements of the motion vector scaling process
        var referenceWidth = reference.Header.UpscaledWidth;
        var referenceHeight = reference.Header.FrameHeight;
        if (2 * header.FrameWidth < referenceWidth
            || 2 * header.FrameHeight < referenceHeight
            || header.FrameWidth > 16 * referenceWidth
            || header.FrameHeight > 16 * referenceHeight)
        {
            throw Av1Errors.Invalid("a reference frame does not have a size that the frame can be predicted from.");
        }

        _frames[refFrame] = reference;
        _xScale[refFrame] = (int)((((long)referenceWidth << Av1Constants.RefScaleShift) + (header.FrameWidth / 2)) / header.FrameWidth);
        _yScale[refFrame] = (int)((((long)referenceHeight << Av1Constants.RefScaleShift) + (header.FrameHeight / 2)) / header.FrameHeight);
    }

    public Av1FrameBuffer Get(int refFrame) => _frames[refFrame] ?? throw Av1Errors.Invalid("a block refers to a frame that is not available.");

    public int GetXScale(int refFrame) => _xScale[refFrame];

    public int GetYScale(int refFrame) => _yScale[refFrame];

    public bool IsScaled(int refFrame) => _xScale[refFrame] is not NoScale || _yScale[refFrame] is not NoScale;
}
