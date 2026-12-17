using Dnet.Image.Drawing;

namespace Dnet.Image.Scene;

/// <summary>A rectangular region in destination pixels. Right and bottom edges are exclusive.</summary>
public readonly record struct SceneRegion(int X, int Y, int Width, int Height)
{
    internal SceneRegion Intersect(SceneRegion other)
    {
        int x = Math.Max(X, other.X), y = Math.Max(Y, other.Y);
        long r = Math.Min((long)X + Width, (long)other.X + other.Width);
        long b = Math.Min((long)Y + Height, (long)other.Y + other.Height);
        return r <= x || b <= y ? default : new(x, y, (int)(r - x), (int)(b - y));
    }

    internal SceneRegion Union(SceneRegion other)
    {
        if (Width == 0) return other;
        if (other.Width == 0) return this;
        int x = Math.Min(X, other.X), y = Math.Min(Y, other.Y);
        return new(x, y, Math.Max(X + Width, other.X + other.Width) - x, Math.Max(Y + Height, other.Y + other.Height) - y);
    }
}

/// <summary>Colour mixing applied to an isolated group before source-over composition.</summary>
public enum SceneBlendMode
{
    /// <summary>Use the group colour.</summary>
    Normal,
    /// <summary>Multiply the source and backdrop channels.</summary>
    Multiply,
    /// <summary>Multiply complementary colours and invert.</summary>
    Screen,
    /// <summary>Absolute channel distance.</summary>
    Difference
}

/// <summary>A reusable immutable scene clipped to its logical dimensions and placed on a pixel grid.</summary>
public sealed record SceneLayer(ImageScene Scene, int X = 0, int Y = 0, bool Visible = true)
{
    /// <summary>Group opacity from 0 to 255, applied once after rendering the layer.</summary>
    public byte Opacity { get; init; } = 255;
    /// <summary>Optional same-sized scene whose alpha multiplies the layer opacity.</summary>
    public ImageScene? Mask { get; init; }
    /// <summary>How the isolated layer mixes with previously painted pixels.</summary>
    public SceneBlendMode Blend { get; init; }
    internal bool Isolated => Opacity != 255 || Mask != null || Blend != SceneBlendMode.Normal;
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Scene);
        if (Mask != null && (Mask.Width != Scene.Width || Mask.Height != Scene.Height))
            throw new ArgumentException("Mask and layer must have identical dimensions.");
        if ((uint)Blend > (uint)SceneBlendMode.Difference) throw new ArgumentOutOfRangeException(nameof(Blend));
    }

    internal SceneRegion Bounds => Visible && Opacity != 0 ? new(X, Y, Scene.Width, Scene.Height) : default;
}

/// <summary>Ordered scene layers with a retained RGBA8 frame and incremental redraw.</summary>
public sealed partial class SceneLayers
{
    private readonly List<SceneLayer> layers = [];
    private readonly SceneRegion viewport;
    private readonly byte[] pixels;
    private DrawingCanvas? scratch;
    private RgbaImage? background;

    /// <summary>Replace the optional base photo. The caller retains ownership and must invalidate any changed pixels.</summary>
    public void SetBackground(RgbaImage? image)
    {
        if (image != null && (image.Width != Width || image.Height != Height))
            throw new ArgumentException("Expected a viewport-sized background.", nameof(image));
        background = image;
        Invalidate(viewport);
    }

    /// <summary>Create an initially transparent frame.</summary>
    public SceneLayers(int width, int height)
    {
        SceneRecorder.CheckSize(width, height);
        viewport = new(0, 0, width, height);
        pixels = new byte[width * height * 4];
    }

    /// <summary>Width of the retained frame.</summary>
    public int Width => viewport.Width;
    /// <summary>Height of the retained frame.</summary>
    public int Height => viewport.Height;
    /// <summary>Number of layers, including hidden ones.</summary>
    public int Count => layers.Count;
    /// <summary>Borrow the last rendered frame. Call Update after changes.</summary>
    public ReadOnlySpan<byte> Pixels => pixels;
    /// <summary>Bounding rectangle of all changes since the last update.</summary>
    public SceneRegion DirtyRegion { get; private set; }

    /// <summary>Append a layer on top of existing content.</summary>
    public void Add(SceneLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        layer.Validate();
        layers.Add(layer);
        Invalidate(layer.Bounds);
    }

    /// <summary>Read or replace a layer. Replacement invalidates both its original and new bounds.</summary>
    public SceneLayer this[int index]
    {
        get => layers[index];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            var prior = layers[index];
            if (prior == value) return;
            layers[index] = value;
            Invalidate(prior.Bounds);
            Invalidate(value.Bounds);
        }
    }

    /// <summary>Remove a layer, revealing underlying content on the next update.</summary>
    public void RemoveAt(int index)
    {
        Invalidate(layers[index].Bounds);
        layers.RemoveAt(index);
    }

    /// <summary>Change stacking order without copying any geometry.</summary>
    public void Move(int from, int to)
    {
        var item = layers[from];
        if ((uint)to >= layers.Count) throw new ArgumentOutOfRangeException(nameof(to));
        if (from == to) return;
        layers.RemoveAt(from);
        layers.Insert(to, item);
        Invalidate(item.Bounds);
    }

    /// <summary>Request repaint of a clipped rectangle on the next update.</summary>
    public void Invalidate(SceneRegion region) => DirtyRegion = DirtyRegion.Union(viewport.Intersect(region));

    /// <summary>Redraw intersecting layers over the background or transparent black inside the pending region and return that region.</summary>
    public SceneRegion Update()
    {
        var area = DirtyRegion;
        if (area.Width == 0) return default;
        if (scratch == null || scratch.Width != area.Width || scratch.Height != area.Height)
            scratch = new DrawingCanvas(area.Width, area.Height);
        else scratch.ClearTile();
        var tile = scratch;
        if (background != null)
            for (int y = 0; y < area.Height; y++)
                background.Pixels.Slice(((y + area.Y) * Width + area.X) * 4, area.Width * 4)
                    .CopyTo(tile.TilePixels.Slice(y * area.Width * 4));
        foreach (var layer in layers)
        {
            var part = layer.Bounds.Intersect(area);
            if (part.Width == 0) continue;
            if (layer.Isolated)
            {
                Composite(layer, part, tile, area);
                continue;
            }
            tile.Save();
            if (part != area)
                tile.ClipTile(part.X - area.X, part.Y - area.Y, part.Width, part.Height);
            tile.Translate(layer.X - area.X, layer.Y - area.Y);
            layer.Scene.Replay(tile);
            tile.Restore();
        }
        var patch = tile.Pixels8;
        for (int row = 0; row < area.Height; row++)
            patch.Slice(row * area.Width * 4, area.Width * 4)
                .CopyTo(pixels.AsSpan(((area.Y + row) * Width + area.X) * 4));
        DirtyRegion = default;
        return area;
    }

    private static void Composite(SceneLayer layer, SceneRegion part, DrawingCanvas tile, SceneRegion area)
    {
        DrawingCanvas Draw(ImageScene scene)
        {
            var canvas = new DrawingCanvas(part.Width, part.Height);
            canvas.Translate(layer.X - part.X, layer.Y - part.Y);
            scene.Replay(canvas);
            return canvas;
        }
        var src = Draw(layer.Scene).Pixels8;
        var mask = layer.Mask == null ? default : Draw(layer.Mask).Pixels8;
        var dst = tile.TilePixels;
        for (int y = 0; y < part.Height; y++)
        for (int x = 0; x < part.Width; x++)
        {
            int s = (y * part.Width + x) * 4;
            int a = (src[s + 3] * layer.Opacity * (mask.IsEmpty ? 255 : mask[s + 3]) + 32512) / 65025;
            if (a == 0) continue;
            int d = ((y + part.Y - area.Y) * area.Width + x + part.X - area.X) * 4;
            int b = dst[d + 3], total = a * 255 + b * (255 - a);
            for (int c = 0; c < 3; c++)
            {
                int u = src[s + c], v = dst[d + c];
                int blend = layer.Blend switch
                {
                    SceneBlendMode.Multiply => (u * v + 127) / 255,
                    SceneBlendMode.Screen => 255 - ((255 - u) * (255 - v) + 127) / 255,
                    SceneBlendMode.Difference => Math.Abs(u - v),
                    _ => u
                };
                dst[d + c] = (byte)((u * a * (255 - b) + blend * a * b + v * b * (255 - a) + total / 2) / total);
            }
            dst[d + 3] = (byte)((total + 127) / 255);
        }
    }

    /// <summary>Update and copy the entire frame to a new independently owned image.</summary>
    public RgbaImage Render()
    {
        Update();
        return new RgbaImage(pixels, Width, Height);
    }

    private static string Rectangle(ImageScene scene) => $"M0 0H{scene.Width}V{scene.Height}H0Z";

    /// <summary>Flatten visible layers for export. Isolated effects use a raster snapshot to preserve composition.</summary>
    public ImageScene Finish()
    {
        var recorder = new SceneRecorder(Width, Height);
        if (layers.Exists(layer => layer.Visible && layer.Isolated))
        {
            recorder.DrawOwnedImage(Render());
            return recorder.Finish();
        }
        if (background != null) recorder.DrawImage(background);
        foreach (var layer in layers)
        {
            if (layer.Bounds.Intersect(viewport).Width == 0) continue;
            recorder.Save();
            recorder.Translate(layer.X, layer.Y);
            recorder.ClipPath(Rectangle(layer.Scene));
            recorder.DrawScene(layer.Scene);
            recorder.Restore();
        }
        return recorder.Finish();
    }
}
