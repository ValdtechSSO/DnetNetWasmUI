// Adapted from photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Photon;

/// <summary>Canvas and DOM bindings. TData identifies a browser ImageData object.</summary>
public interface IPhotonBrowser<TCanvas, TData> : IPhotonCanvas<TCanvas>
{
    /// <summary>Append a paragraph to the document body.</summary>
    void AppendParagraph(string text);

    /// <summary>Read the full canvas backing store.</summary>
    TData Read(TCanvas canvas);

    /// <summary>Copy ImageData into a new RGBA byte array.</summary>
    byte[] CopyPixels(TData data);

    /// <summary>Copy all RGBA bytes into an existing image. The destination is borrowed only for this call.</summary>
    void CopyPixels(TData data, Span<byte> destination)
    {
        var pixels = CopyPixels(data);
        if (pixels.Length != destination.Length) throw new ArgumentException("Expected matching image dimensions.");
        pixels.AsSpan().CopyTo(destination);
    }

    /// <summary>Get the backing width of an ImageData object.</summary>
    int Width(TData data);

    /// <summary>Get the backing height of an ImageData object.</summary>
    int Height(TData data);

    /// <summary>Create an independent ImageData object from RGBA pixels.</summary>
    TData CreateImageData(byte[] pixels, int width, int height);

    /// <summary>Copy a borrowed view synchronously into a new ImageData. Hosts can avoid a temporary array.</summary>
    TData CreateImageData(ReadOnlySpan<byte> pixels, int width, int height) =>
        CreateImageData(pixels.ToArray(), width, height);

    /// <summary>Create an independent snapshot. The caller gives up the previous output and all its views.
    /// Hosts may transfer that storage exclusively to the new output or allocate fresh storage.</summary>
    TData CreateImageData(ReadOnlySpan<byte> pixels, int width, int height, TData released) =>
        CreateImageData(pixels, width, height);
}

/// <summary>Photon's browser helpers with host-owned Canvas and ImageData lifetimes.</summary>
public sealed class PhotonBrowser<TCanvas, TData>(IPhotonBrowser<TCanvas, TData> host)
{
    /// <summary>Append the Photon WASM startup message to the document.</summary>
    public void Run() => host.AppendParagraph("You're successfully running WASM!");

    /// <summary>Read the entire canvas as ImageData.</summary>
    public TData GetImageData(TCanvas canvas) => host.Read(canvas);

    /// <summary>Write an image into a canvas of matching dimensions at the origin.</summary>
    public void PutImageData(TCanvas canvas, PhotonImage image) => host.PutImageData(canvas, image);

    /// <summary>Read the entire canvas as an independently owned image.</summary>
    public PhotonImage OpenImage(TCanvas canvas) => LoadImageData(GetImageData(canvas));

    /// <summary>Read ImageData, overwriting the optional destination when its dimensions match. The source remains independent.</summary>
    public PhotonImage LoadImageData(TData data, PhotonImage? destination = null)
    {
        var width = host.Width(data);
        var height = host.Height(data);
        if (destination == null || destination.Width != width || destination.Height != height)
            return PhotonImage.TakeOwnership(host.CopyPixels(data), width, height);
        host.CopyPixels(data, destination.Buffer);
        return destination;
    }

    /// <summary>Copy the RGBA bytes of an ImageData object.</summary>
    public byte[] ToRawPixels(TData data) => host.CopyPixels(data);

    /// <summary>Copy the image into a browser ImageData object.</summary>
    public TData ToImageData(PhotonImage image) => host.CreateImageData(image.Pixels, image.Width, image.Height);

    /// <summary>Copy the image into an independent snapshot, relinquishing one unused output from this host.
    /// The released output and its pixel views must no longer be used. Other snapshots stay valid.</summary>
    public TData ToImageData(PhotonImage image, TData released) =>
        host.CreateImageData(image.Pixels, image.Width, image.Height, released);
}
