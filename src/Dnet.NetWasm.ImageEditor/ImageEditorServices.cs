using System;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;
using NetWasm.UI;

namespace Dnet.NetWasm.ImageEditor;

/// <summary>App registration for the image editor's browser side.</summary>
public static class ImageEditorServices
{
    /// <summary>
    /// Registers <see cref="IImageEditorBrowser"/>, which <c>DnetImageEditor</c> needs to decode, edit and export images. Call it
    /// after <c>AddDnet()</c>. The editor's script is bundled into the app; Photon (about 500 KiB Brotli) is only downloaded
    /// when an editor opens a picture.
    /// </summary>
    public static Services AddDnetImageEditor(this Services services)
    {
        if (services is null) throw new ArgumentNullException(nameof(services));
        return services.Add<IImageEditorBrowser>(new ImageEditorBrowser());
    }
}
