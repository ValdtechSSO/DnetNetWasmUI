// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal sealed class PixelAspectRatio : IEquatable<PixelAspectRatio>
{
    public PixelAspectRatio(uint horizontalSpacing, uint verticalSpacing)
    {
        ArgumentOutOfRangeException.ThrowIfZero(horizontalSpacing);
        ArgumentOutOfRangeException.ThrowIfZero(verticalSpacing);

        HorizontalSpacing = horizontalSpacing;
        VerticalSpacing = verticalSpacing;
    }

    public uint HorizontalSpacing { get; }

    public uint VerticalSpacing { get; }

    public double Ratio => (double)HorizontalSpacing / VerticalSpacing;

    public bool IsSquare => HorizontalSpacing == VerticalSpacing;

    internal PixelAspectRatio Transpose() => IsSquare ? this : new PixelAspectRatio(VerticalSpacing, HorizontalSpacing);

    public bool Equals([NotNullWhen(true)] PixelAspectRatio? other) => other is not null && HorizontalSpacing == other.HorizontalSpacing && VerticalSpacing == other.VerticalSpacing;

    public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as PixelAspectRatio);

    public override int GetHashCode() => HashCode.Combine(HorizontalSpacing, VerticalSpacing);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{HorizontalSpacing}:{VerticalSpacing}");
}
