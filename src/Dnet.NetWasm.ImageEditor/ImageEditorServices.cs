using System;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;
using NetWasm.UI;

namespace Dnet.NetWasm.ImageEditor;

/// <summary>Engine for exports that require reducing the dimensions of the selection.</summary>
public enum ImageEditorEngine
{
    /// <summary>Use a separately hosted Photon 0.3.3 module under _content/Dnet.NetWasm.ImageEditor/photon/.</summary>
    Photon,
    /// <summary>Use the C# Lanczos3 resampler and encoders with on-demand workers for adjustments and reductions.</summary>
    DnetImage
}

/// <summary>App registration for the image editor's browser side.</summary>
public static class ImageEditorServices
{
    /// <summary>
    /// Registers <see cref="IImageEditorBrowser"/>, which <c>DnetImageEditor</c> needs to decode, edit and export images. Call it
    /// after <c>AddDnet()</c>. Presets and reductions load Dnet.Image on demand.
    /// </summary>
    public static Services AddDnetImageEditor(this Services services) => AddDnetImageEditor(services, ImageEditorEngine.DnetImage);

    /// <summary>Register the editor with the selected export engine. The original engine requires separately hosted assets.</summary>
    public static Services AddDnetImageEditor(this Services services, ImageEditorEngine engine)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services.Add<IImageEditorBrowser>(new ImageEditorBrowser(engine));
    }
}
