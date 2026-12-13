// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats;

/// <summary>SMPTE ST 2086 mastering display metadata. Chromaticities use units of 0.00002 and luminances use 0.0001 cd/m².</summary>
public sealed class MasteringDisplayColorVolume : IEquatable<MasteringDisplayColorVolume>
{
    private const double ChromaticityUnit = 0.00002;
    private const double LuminanceUnit = 0.0001;

    /// <summary>Initializes a new instance of the <see cref="MasteringDisplayColorVolume"/> class.</summary>
    /// <param name="redX">The x chromaticity coordinate of the red primary, in units of 0.00002.</param>
    /// <param name="redY">The y chromaticity coordinate of the red primary, in units of 0.00002.</param>
    /// <param name="greenX">The x chromaticity coordinate of the green primary, in units of 0.00002.</param>
    /// <param name="greenY">The y chromaticity coordinate of the green primary, in units of 0.00002.</param>
    /// <param name="blueX">The x chromaticity coordinate of the blue primary, in units of 0.00002.</param>
    /// <param name="blueY">The y chromaticity coordinate of the blue primary, in units of 0.00002.</param>
    /// <param name="whitePointX">The x chromaticity coordinate of the white point, in units of 0.00002.</param>
    /// <param name="whitePointY">The y chromaticity coordinate of the white point, in units of 0.00002.</param>
    /// <param name="maxLuminance">The nominal maximum luminance of the display, in units of 0.0001 candela per square meter.</param>
    /// <param name="minLuminance">The nominal minimum luminance of the display, in units of 0.0001 candela per square meter.</param>
    public MasteringDisplayColorVolume(ushort redX, ushort redY, ushort greenX, ushort greenY, ushort blueX, ushort blueY, ushort whitePointX, ushort whitePointY, uint maxLuminance, uint minLuminance)
    {
        RedX = redX;
        RedY = redY;
        GreenX = greenX;
        GreenY = greenY;
        BlueX = blueX;
        BlueY = blueY;
        WhitePointX = whitePointX;
        WhitePointY = whitePointY;
        MaxLuminance = maxLuminance;
        MinLuminance = minLuminance;
    }

    /// <summary>Gets the x chromaticity coordinate of the red primary, in units of 0.00002.</summary>
    public ushort RedX { get; }

    /// <summary>Gets the y chromaticity coordinate of the red primary, in units of 0.00002.</summary>
    public ushort RedY { get; }

    /// <summary>Gets the x chromaticity coordinate of the green primary, in units of 0.00002.</summary>
    public ushort GreenX { get; }

    /// <summary>Gets the y chromaticity coordinate of the green primary, in units of 0.00002.</summary>
    public ushort GreenY { get; }

    /// <summary>Gets the x chromaticity coordinate of the blue primary, in units of 0.00002.</summary>
    public ushort BlueX { get; }

    /// <summary>Gets the y chromaticity coordinate of the blue primary, in units of 0.00002.</summary>
    public ushort BlueY { get; }

    /// <summary>Gets the x chromaticity coordinate of the white point, in units of 0.00002.</summary>
    public ushort WhitePointX { get; }

    /// <summary>Gets the y chromaticity coordinate of the white point, in units of 0.00002.</summary>
    public ushort WhitePointY { get; }

    /// <summary>Gets the nominal maximum luminance of the display, in units of 0.0001 candela per square meter.</summary>
    public uint MaxLuminance { get; }

    /// <summary>Gets the nominal minimum luminance of the display, in units of 0.0001 candela per square meter.</summary>
    public uint MinLuminance { get; }

    /// <summary>Gets the nominal maximum luminance of the display, in candelas per square meter.</summary>
    public double MaxLuminanceCandelasPerSquareMeter => MaxLuminance * LuminanceUnit;

    /// <summary>Gets the nominal minimum luminance of the display, in candelas per square meter.</summary>
    public double MinLuminanceCandelasPerSquareMeter => MinLuminance * LuminanceUnit;

    /// <inheritdoc />
    public bool Equals([NotNullWhen(true)] MasteringDisplayColorVolume? other)
    {
        return other is not null
            && RedX == other.RedX
            && RedY == other.RedY
            && GreenX == other.GreenX
            && GreenY == other.GreenY
            && BlueX == other.BlueX
            && BlueY == other.BlueY
            && WhitePointX == other.WhitePointX
            && WhitePointY == other.WhitePointY
            && MaxLuminance == other.MaxLuminance
            && MinLuminance == other.MinLuminance;
    }

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => Equals(obj as MasteringDisplayColorVolume);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(RedX);
        hash.Add(RedY);
        hash.Add(GreenX);
        hash.Add(GreenY);
        hash.Add(BlueX);
        hash.Add(BlueY);
        hash.Add(WhitePointX);
        hash.Add(WhitePointY);
        hash.Add(MaxLuminance);
        hash.Add(MinLuminance);
        return hash.ToHashCode();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"R({RedX * ChromaticityUnit}, {RedY * ChromaticityUnit}) G({GreenX * ChromaticityUnit}, {GreenY * ChromaticityUnit}) B({BlueX * ChromaticityUnit}, {BlueY * ChromaticityUnit}) W({WhitePointX * ChromaticityUnit}, {WhitePointY * ChromaticityUnit}), {MinLuminanceCandelasPerSquareMeter} to {MaxLuminanceCandelasPerSquareMeter} cd/m2");
    }
}
