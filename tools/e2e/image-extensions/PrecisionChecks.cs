using System;
using System.Runtime.InteropServices;
using Dnet.Image;
using Dnet.Image.Drawing;
using Dnet.Image.ModernFormats;
using Dnet.Image.Typography;

namespace ImageExtensions;

internal static class PrecisionChecks
{
    internal static byte[] Compose(byte[] ttf)
    {
        var font = FontFace.Load(ttf);
        var style = new TextStyle(36, default)
        {
            Font = font, OpenTypeKerning = true, Colour16 = new Rgba64(45678, 123, 62371, 50001)
        };
        var layout = Paragraph.Layout("AVATAR To", 200, style);
        var layer = DrawingCanvas.Create16(200, 60);
        layout.Draw16(layer.Pixels16, 200, 60);
        var image = DrawingCanvas.Create16(208, 68);
        image.DrawShadow16(layer, 5, 6, 2, new Rgba64(1001, 2001, 3001, 32517));
        image.DrawImage16(layer.Pixels16, 200, 60, 2, 1, .9);
        var hdr = new ImageDocument16([new ImageFrame16(image.Pixels16, 208, 68)], cicp: new(9, 18, 0, true));
        var result = ImageDocumentFloat.FromHdr(hdr).Adjust(.25).ToHdr16(16);
        return MemoryMarshal.AsBytes(result[0].Pixels).ToArray();
    }
}
