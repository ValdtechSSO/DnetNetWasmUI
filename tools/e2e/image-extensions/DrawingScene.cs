using Dnet.Image;
using Dnet.Image.Drawing;

namespace ImageExtensions;

// Shared between the desktop reference and the AOT module. No browser drawing APIs.
internal static class DrawingScene
{
    internal static byte[] Render()
    {
        var canvas = new DrawingCanvas(640, 360);
        var white = new Rgba(255, 249, 216, 255);
        var ink = new Rgba(16, 29, 57, 255);
        canvas.FillRectangle(0, 0, 640, 360, ink);
        canvas.Save();
        canvas.ClipPath(DrawingPath.ParseSvg(
            "M48 16 H592 a32 32 0 0 1 32 32 V312 a32 32 0 0 1-32 32 H48 a32 32 0 0 1-32-32 V48 A32 32 0 0 1 48 16Z"));
        canvas.FillRectangle(0, 0, 640, 220, DrawingBrush.Linear(0, 16, 0, 210,
            new(0, new Rgba(45, 50, 121, 255)), new(.56, new Rgba(220, 100, 133, 255)),
            new(1, new Rgba(255, 195, 115, 255))));
        var tile = new DrawingCanvas(93, 65);
        tile.FillCircle(12, 12, 1, white);
        tile.FillCircle(76, 51, .7, white);
        tile.FillCircle(56, 27, .5, white);
        var stars = new DrawingCanvas(640, 108);
        stars.FillRectangle(0, 0, 640, 108, DrawingBrush.Pattern(tile.Snapshot()));
        var fade = new DrawingCanvas(640, 108);
        fade.FillRectangle(0, 0, 640, 108, DrawingBrush.Linear(0, 12, 0, 105, new(0, white), new(1, default)));
        canvas.DrawLayer(stars, opacity: .8, mask: fade.Snapshot());
        canvas.FillEllipse(397, 149, 139, 139, DrawingBrush.Radial(397, 149, 139,
            new(0, new Rgba(255, 194, 104, 255)), new(1, default)));
        var sun = new DrawingCanvas(90, 90);
        sun.FillEllipse(45, 45, 45, 45, white);
        var disc = sun.Snapshot();
        canvas.DrawShadow(disc, 352, 104, 12, new Rgba(255, 220, 113, 169));
        canvas.DrawImage(disc, 352, 104);
        canvas.FillPath(DrawingPath.ParseSvg("M0 104 l117 50 66-26 99 53 53-19 96 24 96-66 113 41 V220 H0Z"),
            new Rgba(158, 75, 120, 255));
        canvas.FillPath(DrawingPath.ParseSvg("M0 167 Q80 128 165 176 T349 191 C431 220 508 160 640 128 V220 H0Z"),
            new Rgba(89, 61, 113, 255));
        canvas.FillPolygon([new(0, 87), new(162, 181), new(274, 209), new(0, 216)], new Rgba(49, 48, 92, 255));
        canvas.FillRectangle(0, 209, 640, 151, DrawingBrush.Linear(0, 209, 0, 344,
            new(0, new Rgba(248, 154, 131, 255)), new(.45, new Rgba(136, 88, 146, 255)),
            new(1, new Rgba(43, 61, 109, 255))));
        for (int i = 0; i < 13; i++)
        {
            int w = 88 - i * 5 + i * 11 % 17;
            canvas.FillRoundedRectangle(397 - w / 2 + i * 23 % 31 - 15, 211 + i * 5, w, 2.5, 1.25,
                new Rgba(255, 225, 146, (byte)(230 - i * 14)));
        }
        var birds = DrawingPath.ParseSvg("m0 0q6-2 1.1e1 5c1-5 5-8 10-9");
        canvas.Save();
        canvas.Translate(265, 99);
        canvas.Rotate(-8);
        canvas.DrawPath(birds, 2, ink);
        canvas.Translate(29, -9);
        canvas.Scale(.68, .68);
        canvas.DrawPath(birds, 2, ink);
        canvas.Restore();
        canvas.FillPath(DrawingPath.ParseSvg("M0 248 Q120 242 212 305 C389 365 502 252 640 232 V360 H0Z"),
            new Rgba(35, 40, 78, 255));
        var pine = DrawingPath.ParseSvg("M0 0 l-11 38 5-2-11 22 7-2-13 25 21-4 v13 h4 v-13 l21 4-13-25 7 2-11-22 5 2Z");
        for (int i = 0; i < 16; i++)
        {
            canvas.Save();
            int x = i < 8 ? 25 + i * 21 : 610 - (i - 8) * 22;
            double size = (.6 + i * 37 % 13 * .065) * (1 - (i % 8) * .075);
            canvas.Translate(x, 278 + i % 8 * 8 - size * 87);
            canvas.Scale(size, size);
            canvas.FillPath(pine, ink);
            canvas.Restore();
        }
        canvas.FillPath(DrawingPath.ParseSvg("M0 254 C155 278 234 358 333 340 S527 257 640 252 V360 H0Z"), ink);
        canvas.Restore();
        return canvas.Snapshot().Pixels.ToArray();
    }
}
