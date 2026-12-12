namespace Dnet.Photon;

/// <summary>Sampling kernels exposed by Photon 0.3.3, with the original numeric identifiers.</summary>
public enum SamplingFilter
{
    /// <summary>Nearest source pixel.</summary>
    Nearest = 1,
    /// <summary>Linear interpolation with radius one.</summary>
    Triangle = 2,
    /// <summary>Catmull–Rom cubic spline with radius two.</summary>
    CatmullRom = 3,
    /// <summary>Gaussian with standard deviation 0.5 and radius three.</summary>
    Gaussian = 4,
    /// <summary>Windowed sinc with radius three.</summary>
    Lanczos3 = 5
}
