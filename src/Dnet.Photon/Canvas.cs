// Adapted from photon-rs 0.3.3 transform.rs. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

/// <summary>Browser operations supplied by the host. TCanvas can be a canvas or a handle to one.</summary>
public interface IPhotonCanvas<TCanvas>
{
    /// <summary>Create an empty canvas with the specified backing dimensions.</summary>
    TCanvas Create(int width, int height);

    /// <summary>Draw a source rectangle at the target origin, at its original size, using Canvas 2D drawImage.</summary>
    void DrawImage(TCanvas target, TCanvas source, double left, double top, double width, double height);

    /// <summary>Create a cropped canvas. Browser hosts can combine allocation and drawing in a single call.</summary>
    TCanvas CreateCrop(TCanvas source, int pixelWidth, int pixelHeight, double left, double top, double width, double height)
    {
        var target = Create(pixelWidth, pixelHeight);
        DrawImage(target, source, left, top, width, height);
        return target;
    }

    /// <summary>Write RGBA pixels at the target origin using Canvas 2D putImageData.</summary>
    void PutImageData(TCanvas target, PhotonImage image);
}

public static partial class Transform
{
    /// <summary>Crop a canvas with fractional source coordinates, truncating only the backing dimensions.</summary>
    public static TCanvas CropImageBrowser<TCanvas>(IPhotonCanvas<TCanvas> host, TCanvas source,
        double width, double height, double left, double top)
    {
        return host.CreateCrop(source, checked((int)Math.Max(0, width)), checked((int)Math.Max(0, height)),
            left, top, width, height);
    }

    /// <summary>Resize into a square canvas of side width, including Photon 0.3.3's clipping or transparent rows.</summary>
    public static TCanvas ResizeImageBrowser<TCanvas>(IPhotonCanvas<TCanvas> host, PhotonImage image,
        int width, int height, SamplingFilter filter)
    {
        var resized = Resize(image, width, height, filter);
        var target = host.Create(width, width);
        host.PutImageData(target, resized);
        return target;
    }
}
