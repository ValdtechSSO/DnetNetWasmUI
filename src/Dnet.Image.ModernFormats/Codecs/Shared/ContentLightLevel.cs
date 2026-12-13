// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats;

/// <summary>Content light levels in candelas per square metre. Zero indicates an unknown level.</summary>
public sealed class ContentLightLevel : IEquatable<ContentLightLevel>
{
    /// <summary>Initializes a new instance of the <see cref="ContentLightLevel"/> class.</summary>
    /// <param name="maxContentLightLevel">The light level of the brightest pixel of the content, in candelas per square meter, or 0 when unknown.</param>
    /// <param name="maxPictureAverageLightLevel">The largest average light level of a picture of the content, in candelas per square meter, or 0 when unknown.</param>
    public ContentLightLevel(ushort maxContentLightLevel, ushort maxPictureAverageLightLevel)
    {
        MaxContentLightLevel = maxContentLightLevel;
        MaxPictureAverageLightLevel = maxPictureAverageLightLevel;
    }

    /// <summary>Gets the light level of the brightest pixel of the content (MaxCLL), in candelas per square meter, or 0 when unknown.</summary>
    public ushort MaxContentLightLevel { get; }

    /// <summary>Gets the largest average light level of a picture of the content (MaxPALL or MaxFALL), in candelas per square meter, or 0 when unknown.</summary>
    public ushort MaxPictureAverageLightLevel { get; }

    /// <inheritdoc />
    public bool Equals([NotNullWhen(true)] ContentLightLevel? other) => other is not null && MaxContentLightLevel == other.MaxContentLightLevel && MaxPictureAverageLightLevel == other.MaxPictureAverageLightLevel;

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as ContentLightLevel);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(MaxContentLightLevel, MaxPictureAverageLightLevel);

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"MaxCLL {MaxContentLightLevel} cd/m2, MaxPALL {MaxPictureAverageLightLevel} cd/m2");
}
