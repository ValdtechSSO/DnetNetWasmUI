using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Dnet.Image.Vector;

namespace Dnet.Image.EditorLayers;

// Each editor owns a lazy module. Only non-normal blends require a copy of the photo.
public static class EditorLayers
{
    private static SceneLayers layers = null!;
    private static readonly List<SceneLayer> pending = new();
    private static readonly Dictionary<(string, bool, int), ImageScene> assets = new();
    private static byte[] patch = [];

    [JSImport("paint", "overlay")]
    private static extern void Paint(int x, int y, int width, int height,
        [JSMarshalAs<JSType.MemoryView>] ReadOnlySpan<byte> rgba);

    [JSExport("startLayers")]
    public static void Initialize(int width, int height) => layers = new SceneLayers(width, height);

    [JSExport("begin")]
    public static void Begin()
    {
        pending.Clear();
        assets.Clear();
    }

    private static ImageScene Build(string source, bool text, int width)
    {
        ImageScene original;
        if (text)
        {
            if (source.Length > 120) throw new ArgumentException("Label too long.");
            var style = new TextStyle(48, new Rgba(255, 255, 255, 255));
            var layout = Paragraph.Layout(source, 16384, style, new ParagraphOptions { Wrap = TextWrap.None });
            var label = new SceneRecorder((int)Math.Ceiling(layout.Lines[0].Width) + 32, layout.Height + 12);
            label.FillRectangle(0, 0, label.Width, label.Height, new Rgba(12, 21, 39, 210));
            label.DrawText(source, 16, layout.Lines[0].Baseline + 6, style.FontSize, style.Colour);
            original = label.Finish();
        }
        else original = SvgDocument.Parse(source).ToScene();
        double scale = (double)width / original.Width;
        int height = Math.Max(1, checked((int)Math.Ceiling(original.Height * scale)));
        if ((long)width * height > 4194304) throw new ArgumentException("Layer exceeds four megapixels.");
        var recorder = new SceneRecorder(width, height);
        recorder.Scale(scale, scale);
        recorder.DrawScene(original);
        return recorder.Finish();
    }

    private static readonly Dictionary<(string, bool, int), ImageScene> previous = new();

    [JSExport("add")]
    public static void Add(string data, bool text, int x, int y, int width, bool visible, int opacity, int blend, bool ellipse)
    {
        if (pending.Count >= 16 || data.Length > 65536 || width is < 1 or > 8192)
            throw new ArgumentException("Invalid layer.");
        var key = (data, text, width);
        if (!assets.TryGetValue(key, out var item) && !previous.TryGetValue(key, out item))
            item = Build(data, text, width);
        assets[key] = item;
        if ((uint)opacity > 100 || (uint)blend > 3) throw new ArgumentException("Invalid layer settings.");
        ImageScene? mask = null;
        if (ellipse)
        {
            var recorder = new SceneRecorder(item.Width, item.Height);
            recorder.FillEllipse(item.Width / 2d, item.Height / 2d, item.Width / 2d, item.Height / 2d, new Rgba(0,0,0,255));
            mask = recorder.Finish();
        }
        pending.Add(new SceneLayer(item, x - item.Width / 2, y - item.Height / 2, visible)
        {
            Mask = mask, Opacity = (byte)((opacity * 255 + 50) / 100), Blend = (SceneBlendMode)blend
        });
    }

    [JSExport("background")]
    public static void Background(byte[] photo) => layers.SetBackground(photo.Length == 0 ? null :
        RgbaImage.TakeOwnership(photo, layers.Width, layers.Height));

    [JSExport("redraw")]
    public static void Redraw()
    {
        layers.Invalidate(new SceneRegion(0, 0, layers.Width, layers.Height));
        Draw();
    }

    [JSExport("commit")]
    public static void Commit()
    {
        // Parse and measure every new asset before changing the retained frame.
        while (layers.Count > pending.Count) layers.RemoveAt(layers.Count - 1);
        for (int i = 0; i < pending.Count; i++)
            if (i == layers.Count) layers.Add(pending[i]);
            else layers[i] = pending[i];
        Draw();
        previous.Clear();
        foreach (var pair in assets) previous.Add(pair.Key, pair.Value);
    }

    [JSExport("hit")]
    public static int[] Hit(int x, int y, int selected)
    {
        bool Contains(SceneLayer item) => item.Visible && item.Opacity > 0 && x >= item.X && y >= item.Y &&
            x < item.X + item.Scene.Width && y < item.Y + item.Scene.Height;
        int index = selected;
        if ((uint)index >= layers.Count || !Contains(layers[index]))
        {
            index = layers.Count - 1;
            while (index >= 0 && !Contains(layers[index])) index--;
        }
        if (index < 0) return [];
        var layer = layers[index];
        return [index, layer.X + layer.Scene.Width / 2, layer.Y + layer.Scene.Height / 2];
    }

    [JSExport("move")]
    public static void Move(int index, int x, int y)
    {
        var item = layers[index];
        layers[index] = item with { X = x - item.Scene.Width / 2, Y = y - item.Scene.Height / 2 };
        Draw();
    }

    private static void Draw()
    {
        var area = layers.Update();
        if (area.Width == 0) return;
        int stride = area.Width * 4;
        int length = stride * area.Height;
        if (patch.Length < length) patch = new byte[length];
        for (int row = 0; row < area.Height; row++)
            layers.Pixels.Slice(((row + area.Y) * layers.Width + area.X) * 4, stride)
                .CopyTo(patch.AsSpan(row * stride));
        Paint(area.X, area.Y, area.Width, area.Height, patch.AsSpan(0, length));
        if (patch.Length > 4194304) patch = [];
    }
}
