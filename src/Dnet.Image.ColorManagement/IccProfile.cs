namespace Dnet.Image.ColorManagement;

/// <summary>An immutable ICC v2 or v4 RGB matrix profile with a D50 XYZ connection space.</summary>
public sealed partial class IccProfile
{
    private readonly MatrixProfile profile;

    private IccProfile(MatrixProfile profile) => this.profile = profile;

    internal double[] Matrix => profile.Matrix;
    internal double[] Inverse => profile.Inverse;
    internal ToneCurve Red => profile.Red;
    internal ToneCurve Green => profile.Green;
    internal ToneCurve Blue => profile.Blue;

    /// <summary>The original profile payload, ready to embed in an image.</summary>
    public ReadOnlySpan<byte> Bytes => profile.Bytes;

    /// <summary>ICC major version, either 2 or 4.</summary>
    public int MajorVersion => profile.MajorVersion;

    /// <summary>First profile description, or an empty string if none can be read.</summary>
    public string Description => profile.Description;

    /// <summary>Copy and parse a standalone RGB matrix profile of up to 4 MiB.</summary>
    public static IccProfile Load(ReadOnlySpan<byte> bytes) => new(MatrixProfile.Load(bytes));

    /// <summary>Read the embedded ICC profile. Only an absent profile uses the fallback, which defaults to sRGB.</summary>
    public static IccProfile FromMetadata(ImageMetadata metadata, IccProfile? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        return metadata.Icc.IsEmpty ? fallback ?? Srgb : Load(metadata.Icc);
    }
}
