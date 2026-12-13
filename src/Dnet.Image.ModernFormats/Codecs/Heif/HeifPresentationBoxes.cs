// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal static class HeifPresentationBoxes
{
    public static PixelAspectRatio ReadPixelAspectRatio(ref HeifBoxReader reader)
    {
        var binding = reader.Binding;
        var horizontalSpacing = reader.ReadUInt32();
        var verticalSpacing = reader.ReadUInt32();
        if (horizontalSpacing is 0 || verticalSpacing is 0)
            throw binding.Invalid("the pixel aspect ratio is not valid.");

        return new PixelAspectRatio(horizontalSpacing, verticalSpacing);
    }

    public static ContentLightLevel ReadContentLightLevel(ref HeifBoxReader reader)
    {
        var maxContentLightLevel = reader.ReadUInt16();
        var maxPictureAverageLightLevel = reader.ReadUInt16();
        return new ContentLightLevel(maxContentLightLevel, maxPictureAverageLightLevel);
    }

    public static MasteringDisplayColorVolume ReadMasteringDisplay(ref HeifBoxReader reader)
    {
        var greenX = reader.ReadUInt16();
        var greenY = reader.ReadUInt16();
        var blueX = reader.ReadUInt16();
        var blueY = reader.ReadUInt16();
        var redX = reader.ReadUInt16();
        var redY = reader.ReadUInt16();
        var whitePointX = reader.ReadUInt16();
        var whitePointY = reader.ReadUInt16();
        var maxLuminance = reader.ReadUInt32();
        var minLuminance = reader.ReadUInt32();
        return new MasteringDisplayColorVolume(redX, redY, greenX, greenY, blueX, blueY, whitePointX, whitePointY, maxLuminance, minLuminance);
    }

    public static void Write(HeifBoxWriter writer, PixelAspectRatio ratio)
    {
        var box = writer.BeginBox(HeifFormat.Pasp);
        writer.WriteUInt32(ratio.HorizontalSpacing);
        writer.WriteUInt32(ratio.VerticalSpacing);
        writer.EndBox(box);
    }

    public static void Write(HeifBoxWriter writer, ContentLightLevel level)
    {
        var box = writer.BeginBox(HeifFormat.Clli);
        writer.WriteUInt16(level.MaxContentLightLevel);
        writer.WriteUInt16(level.MaxPictureAverageLightLevel);
        writer.EndBox(box);
    }

    public static void Write(HeifBoxWriter writer, MasteringDisplayColorVolume display)
    {
        var box = writer.BeginBox(HeifFormat.Mdcv);
        writer.WriteUInt16(display.GreenX);
        writer.WriteUInt16(display.GreenY);
        writer.WriteUInt16(display.BlueX);
        writer.WriteUInt16(display.BlueY);
        writer.WriteUInt16(display.RedX);
        writer.WriteUInt16(display.RedY);
        writer.WriteUInt16(display.WhitePointX);
        writer.WriteUInt16(display.WhitePointY);
        writer.WriteUInt32(display.MaxLuminance);
        writer.WriteUInt32(display.MinLuminance);
        writer.EndBox(box);
    }
}
