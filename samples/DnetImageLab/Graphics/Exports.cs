using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Dnet.Image;
using Dnet.Image.Animation;
using Dnet.Image.Drawing;
using Dnet.Image.Gpu;
using Dnet.Image.Scene;
using Dnet.Image.Typography;
using Dnet.Image.Vector;

public static class Exports
{
    private static RgbaImage? backdrop, photo;
    private static SceneTimeline? flight;
    private static FontFace face = FontFace.Default;
    private static byte[] fontBytes = [];
    private static readonly Dictionary<string, float> Coordinates = new();
    private static bool gpu;

    [JSExport("landscape")]
    public static string LandscapeSvg(int palette, int altitude, bool forest, bool reflections) =>
        Landscape.Build(palette, altitude, forest, reflections);

    [JSExport("raster")]
    public static byte[] Raster(string svg) => Landscape.Render(svg).Pixels.ToArray();

    [JSExport("frame")]
    public static byte[] Frame(double seconds)
    {
        backdrop ??= SvgDocument.Parse(Landscape.Build(1, 53, true, true)).Render(640, 360);
        flight ??= Flight();
        var canvas = new DrawingCanvas(backdrop);
        flight.Frame(seconds).Replay(canvas);
        return canvas.Snapshot().Pixels.ToArray();
    }

    private static SceneTimeline Flight()
    {
        var timeline = new SceneTimeline(640, 360);
        var ease = new Easing(0.42, 0, 0.58, 1);
        for (int i = 0; i < 3; i++)
        {
            var balloon = new SceneRecorder(112, 160);
            var ink = new Rgba(34, 29, 72, 255);
            var linen = new Rgba(255, 242, 188, 255);
            var stripe = i == 0 ? new Rgba(123, 80, 196, 255) : new Rgba(250, 81, 72, 255);
            balloon.DrawPath("M-12 43L-7 70H7L12 43", 2, ink);
            balloon.FillPath("M-10 67H10L8 81H-8Z", ink);
            balloon.FillRectangle(-8, 69, 16, 5, stripe);
            balloon.FillPath("M-12 51C-23 32 -51 14 -51 -16C-51 -84 51 -84 51 -16C51 14 23 32 12 51Z", stripe);
            balloon.FillPath("M-8 51C-17 30 -33 15 -33 -16C-33 -84 33 -84 33 -16C33 15 17 30 8 51Z", linen);
            balloon.FillPath("M-4 51C-9 24 -13 8 -13 -16C-13 -84 13 -84 13 -16C13 8 9 24 4 51Z", stripe);
            balloon.FillPath("M-12 51Q36 1 19 -63C73 -43 47 7 12 51Z", new Rgba(65, 26, 91, 60));
            balloon.FillRectangle(-12, 48, 24, 6, ink);
            double scale = i == 2 ? 1 : i == 1 ? 0.34 : 0.59;
            double x = i == 2 ? 194 : i == 1 ? 493 : 382;
            double y = i == 2 ? 166 : i == 1 ? 75 : 126;
            var keys = new SceneKeyframe[5];
            for (int j = 0; j < keys.Length - 1; j++)
            {
                double phase = (j + i) * Math.PI / 2;
                keys[j] = new(j * 2, x + 70 * scale * Math.Cos(phase), y + 44 * scale * Math.Sin(phase),
                    7 * Math.Sin(phase), scale, scale, ease);
            }
            // Share the exact start pose to avoid subpixel drift at the loop boundary.
            keys[^1] = keys[0] with { Frame = 8 };
            timeline.Add(balloon.Finish(), keys);
        }
        return timeline;
    }

    [JSExport("loadFont")]
    public static int LoadFont(byte[] bytes)
    {
        face = bytes.Length == 0 ? FontFace.Default : FontFace.Load(bytes);
        fontBytes = bytes;
        Coordinates.Clear();
        return face.Axes.Length;
    }

    [JSExport("axisTag")]
    public static string AxisTag(int index) => face.Axes[index].Tag;

    [JSExport("axisValue")]
    public static double AxisValue(int index, int field)
    {
        var axis = face.Axes[index];
        return field switch { 0 => axis.Minimum, 1 => axis.Default, _ => axis.Maximum };
    }

    [JSExport("setAxis")]
    public static void SetAxis(int index, double value) => Coordinates[AxisTag(index)] = (float)value;

    [JSExport("poster")]
    public static byte[] Poster(string text, int size, int spacing, int alignment)
    {
        var typeface = Coordinates.Count == 0 ? face : FontFace.Load(fontBytes, Coordinates);
        var style = new TextStyle(size, new Rgba(255, 244, 212, 255))
        {
            Font = typeface, LetterSpacing = spacing, Fallback = FontFace.Default
        };
        var layout = Paragraph.Layout(text, 820, style, new ParagraphOptions
        {
            Alignment = (TextAlignment)alignment, MaxLines = Math.Min(5, 340 / size), Ellipsis = true
        });
        var canvas = new DrawingCanvas(960, 540);
        canvas.FillRectangle(0, 0, 960, 540, new Rgba(37, 28, 89, 255));
        canvas.FillCircle(896, 0, 290, new Rgba(90, 62, 177, 255));
        canvas.FillCircle(864, 16, 192, new Rgba(244, 116, 117, 255));
        canvas.FillCircle(830, 26, 102, new Rgba(255, 184, 109, 255));
        for (int i = 0; i < 9; i++)
            canvas.DrawLine(0, 272 + i * 32, 464 - i * 36, 540, 4, new Rgba(125, 94, 210, 255));
        canvas.DrawImage(layout.Render(), 70, (540 - layout.Height) / 2);
        return canvas.Snapshot().Pixels.ToArray();
    }

    [JSExport("source")]
    public static void Source(byte[] pixels, int width, int height) =>
        photo = RgbaImage.TakeOwnership(pixels, width, height);

    [JSExport("filter")]
    public static async Task<byte[]> Filter(bool cpu, int contrast, int saturation, int sepia)
    {
        var pipeline = new GpuPipeline().Contrast(contrast).Saturation(saturation).Sepia((byte)(sepia * 255 / 100));
        var run = await pipeline.RunAsync(photo!, cpu ? GpuBackend.Cpu : GpuBackend.Auto);
        gpu = run.Backend == GpuBackend.WebGpu;
        return run.Image.Pixels.ToArray();
    }

    [JSExport("usedGpu")]
    public static bool UsedGpu() => gpu;
}
