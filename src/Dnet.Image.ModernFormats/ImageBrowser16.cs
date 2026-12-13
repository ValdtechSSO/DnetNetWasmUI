// Adapted from Dnet.Image and photon-rs 0.3.3. Copyright 2023 Silvia O'Dwyer. Apache-2.0.
namespace Dnet.Image.ModernFormats;

/// <summary>Host storage for full-range unsigned RGBA16 samples. Keep this backing store separate from a canvas preview.</summary>
public interface IImageBrowser16<TCanvas, TData>
{
    /// <summary>Create a transparent surface.</summary>
    TCanvas Create(int width, int height);
    /// <summary>Read an independent snapshot of the entire surface.</summary>
    TData Read(TCanvas canvas);
    /// <summary>Get the snapshot width.</summary>
    int Width(TData data);
    /// <summary>Get the snapshot height.</summary>
    int Height(TData data);
    /// <summary>Fill the destination with interleaved RGBA samples synchronously.</summary>
    void CopyPixels(TData data, Span<ushort> destination);
    /// <summary>Copy borrowed samples into a new independent snapshot.</summary>
    TData CreateImageData(ReadOnlySpan<ushort> pixels, int width, int height);
    /// <summary>Copy samples at the origin, clipping to the destination bounds.</summary>
    void PutImageData(TCanvas canvas, ReadOnlySpan<ushort> pixels, int width, int height);
}

/// <summary>Transfer unsigned RGBA16 pixels synchronously. The host owns the handles. Transfers carry pixels only.</summary>
public sealed class ImageBrowser16<TCanvas, TData>(IImageBrowser16<TCanvas, TData> host)
{
    /// <summary>Read an independent host snapshot.</summary>
    public TData GetImageData(TCanvas canvas) => host.Read(canvas);

    /// <summary>Copy a frame to the host without an intermediate RGBA8 image.</summary>
    public void PutImageData(TCanvas canvas, ImageFrame16 frame) =>
        host.PutImageData(canvas, frame.Pixels, frame.Width, frame.Height);

    /// <summary>Create an independent host snapshot of a frame.</summary>
    public TData ToImageData(ImageFrame16 frame) => host.CreateImageData(frame.Pixels, frame.Width, frame.Height);

    /// <summary>Read an entire surface into a new still image.</summary>
    public ImageDocument16 OpenImage(TCanvas canvas) => LoadImageData(GetImageData(canvas));

    /// <summary>Copy a host snapshot into a new still image.</summary>
    public ImageDocument16 LoadImageData(TData data)
    {
        int width = host.Width(data), height = host.Height(data);
        return new([new ImageFrame16(width, height, Copy(data, width, height), 0, 1000)]);
    }

    /// <summary>Copy interleaved RGBA samples into a new array.</summary>
    public ushort[] ToRawPixels(TData data) => Copy(data, host.Width(data), host.Height(data));

    private ushort[] Copy(TData data, int width, int height)
    {
        ImageDocument16.ValidateSize(width, height, 1);
        var samples = new ushort[width * height * 4];
        host.CopyPixels(data, samples);
        return samples;
    }

    /// <summary>Copy a nonempty integer rectangle into a new surface without display conversion.</summary>
    public TCanvas CropImageBrowser(TCanvas source, int width, int height, int left, int top)
    {
        var crop = OpenImage(source).Crop(left, top, checked(left + width), checked(top + height));
        var target = host.Create(width, height);
        PutImageData(target, crop[0]);
        return target;
    }

    /// <summary>Resize into Photon 0.3.3's square canvas of side width, clipping or leaving transparent rows.</summary>
    public TCanvas ResizeImageBrowser(ImageFrame16 frame, int width, int height, SamplingFilter filter)
    {
        ImageDocument16.ValidateSize(width, width, 1);
        var result = new ImageDocument16([frame]).Resize(width, height, filter);
        var target = host.Create(width, width);
        PutImageData(target, result[0]);
        return target;
    }
}
