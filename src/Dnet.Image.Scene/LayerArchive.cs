using Dnet.Image.Typography;

namespace Dnet.Image.Scene;

public sealed partial class SceneLayers
{
    private const int ProjectVersion = 0x0152594c; // LYR + version
    private const int ProjectLimit = 128 * 1024 * 1024;

    /// <summary>Save the background, editable layer stack and masks. Fonts use the scene archive family references.</summary>
    public byte[] Serialize()
    {
        if (Count > 256) throw new InvalidDataException("Too many layers.");
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(ProjectVersion);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(Count);
        writer.Write(background != null);
        if (background != null) writer.Write(background.Pixels);
        void WriteScene(ImageScene scene)
        {
            var bytes = scene.Serialize();
            if (buffer.Position + bytes.Length + 4 > ProjectLimit) throw new InvalidDataException("Project exceeds 128 MiB.");
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
        foreach (var layer in layers)
        {
            writer.Write(layer.X);
            writer.Write(layer.Y);
            writer.Write(layer.Visible);
            writer.Write(layer.Opacity);
            writer.Write((byte)layer.Blend);
            writer.Write(layer.Mask != null);
            WriteScene(layer.Scene);
            if (layer.Mask != null) WriteScene(layer.Mask);
        }
        return buffer.ToArray();
    }

    /// <summary>Open a versioned project within byte, layer and viewport limits. The first Update renders the frame.</summary>
    public static SceneLayers Deserialize(ReadOnlySpan<byte> data, Func<string, FontFace?>? resolveFont = null,
        int maxPixels = 16777216, int maxBytes = ProjectLimit)
    {
        static InvalidDataException Invalid() => new("Invalid or oversized layer project.");
        if (data.Length > Math.Min(maxBytes, ProjectLimit) || data.Length < 17) throw Invalid();
        using var buffer = new MemoryStream(data.ToArray(), false);
        using var reader = new BinaryReader(buffer);
        bool Flag() => reader.ReadByte() switch { 0 => false, 1 => true, _ => throw Invalid() };
        ImageScene ReadScene()
        {
            int length = reader.ReadInt32();
            if (length <= 0 || length > buffer.Length - buffer.Position) throw Invalid();
            return ImageScene.Deserialize(reader.ReadBytes(length), resolveFont);
        }
        try
        {
            if (reader.ReadInt32() != ProjectVersion) throw Invalid();
            int w = reader.ReadInt32(), h = reader.ReadInt32(), count = reader.ReadInt32();
            if (w <= 0 || h <= 0 || (long)w * h > Math.Min(maxPixels, 16777216) || (uint)count > 256) throw Invalid();
            bool photo = Flag();
            if (photo && buffer.Length - buffer.Position < w * h * 4) throw Invalid();
            var items = new SceneLayer[count];
            var image = photo ? RgbaImage.TakeOwnership(reader.ReadBytes(w * h * 4), w, h) : null;
            for (int i = 0; i < count; i++)
            {
                int x = reader.ReadInt32(), y = reader.ReadInt32();
                bool visible = Flag();
                byte opacity = reader.ReadByte();
                var blend = (SceneBlendMode)reader.ReadByte();
                bool masked = Flag();
                items[i] = new SceneLayer(ReadScene(), x, y, visible)
                {
                    Opacity = opacity, Blend = blend, Mask = masked ? ReadScene() : null
                };
                items[i].Validate();
            }
            if (buffer.Position != buffer.Length) throw Invalid();
            var project = new SceneLayers(w, h);
            project.SetBackground(image);
            foreach (var item in items) project.Add(item);
            return project;
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("Invalid layer project.", e);
        }
    }
}
