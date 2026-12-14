using Dnet.Image.Drawing;
using Dnet.Image.Scene;
using Affine = Dnet.Image.Scene.SceneTransform;

namespace Dnet.Image.Vector;

public sealed partial class SvgDocument
{
    private sealed partial class Compiler
    {
        private int expandedCommands;

        // A single, fully opaque white luminance mask (or opaque alpha shape) can
        // stay vector. Partial opacity and overlapping shapes need an isolated layer.
        private static bool VectorMask(SceneRecorder target, Node mask, Affine parent)
        {
            if (mask.Get("maskContentUnits", "userSpaceOnUse") != "userSpaceOnUse" || mask.Children.Count != 1)
                return false;
            var shape = mask.Children[0];
            if (shape.Name is not ("rect" or "circle" or "ellipse" or "polygon" or "path" or "polyline") ||
                shape.Get("display") == "none" || Alpha(shape, "opacity") != 1 ||
                shape.Get("clip-path", "none") != "none" || shape.Get("mask", "none") != "none" ||
                shape.Get("filter", "none") != "none") return false;
            var s = new Style().Child(mask).Child(shape);
            if (s.Stroke != "none" || s.FillAlpha != 1 || s.Visibility != "visible" ||
                s.Fill.StartsWith("url(", StringComparison.Ordinal) ||
                Colour(s.Fill == "currentColor" ? s.Colour : s.Fill) is not { Alpha: 255 } ink ||
                mask.Get("mask-type") != "alpha" && (ink.Red != 255 || ink.Green != 255 || ink.Blue != 255)) return false;
            var matrix = parent.Append(mask.Transform).Append(shape.Transform);
            target.Transform(matrix);
            target.ClipPath(Geometry(shape.Name, new(shape.A)), Rule(s.Rule));
            target.Transform(matrix.Inverse());
            return true;
        }

        private static (double X, double Y, double Right, double Bottom) Bounds(string path, Affine transform)
        {
            double x = double.PositiveInfinity, y = x, right = double.NegativeInfinity, bottom = right;
            foreach (var contour in DrawingPath.ParseSvg(path).Contours)
            foreach (var point in contour)
            {
                var p = transform.Map(point.X, point.Y);
                x = Math.Min(x, p.X); y = Math.Min(y, p.Y);
                right = Math.Max(right, p.X); bottom = Math.Max(bottom, p.Y);
            }
            return (x, y, right, bottom);
        }

        private void Pattern(SceneRecorder target, Node pattern, Style style, string path)
        {
            if (!active.Add(pattern) || active.Count >= 48) throw new InvalidDataException("Cyclic pattern.");
            try
            {
                var map = pattern.A.TryGetValue("patternTransform", out var transform)
                    ? TransformList(Affine.Identity, transform) : Affine.Identity;
                var box = Bounds(path, Affine.Identity);
                double w = box.Right - box.X, h = box.Bottom - box.Y;
                if (w <= 0 || h <= 0) return;
                bool boxed = pattern.Get("patternUnits", "objectBoundingBox") switch
                {
                    "userSpaceOnUse" => false, "objectBoundingBox" => true,
                    _ => throw new NotSupportedException("Invalid pattern units.")
                };
                double Extent(string key, double length, double viewport)
                {
                    string value = pattern.Get(key, "0");
                    return Ratio(value) * (boxed ? length : value.EndsWith('%') ? viewport : 1);
                }
                var view = ViewBox(doc.root);
                double tw = Extent("width", w, view?[2] ?? doc.Width), th = Extent("height", h, view?[3] ?? doc.Height);
                double x = Extent("x", w, view?[2] ?? doc.Width) + (boxed ? box.X : 0);
                double y = Extent("y", h, view?[3] ?? doc.Height) + (boxed ? box.Y : 0);
                if (!(tw > 0 && th > 0 && double.IsFinite(tw + th))) throw new InvalidDataException("Invalid pattern size.");
                var bounds = Bounds(path, map.Inverse());
                double firstX = Math.Floor((bounds.X - x) / tw), firstY = Math.Floor((bounds.Y - y) / th);
                double cols = Math.Ceiling((bounds.Right - x) / tw) - firstX;
                double rows = Math.Ceiling((bounds.Bottom - y) / th) - firstY;
                if (!(cols >= 1 && rows >= 1 && cols * rows <= 4096))
                    throw new InvalidDataException("Pattern exceeds 4096 tiles.");
                Affine content = pattern.Get("patternContentUnits", "userSpaceOnUse") switch
                {
                    "userSpaceOnUse" => Affine.Identity,
                    "objectBoundingBox" => new(w, 0, 0, h, 0, 0),
                    _ => throw new NotSupportedException("Invalid pattern content units.")
                };
                if (ViewBox(pattern) is double[] v) content = Fit(v[0], v[1], v[2], v[3], tw, th, pattern);
                var tile = new SceneRecorder(width, height);
                tile.ClipPath($"M0 0H{N(tw)}V{N(th)}H0Z");
                var inherited = new Style().Child(pattern);
                foreach (var child in pattern.Children) Visit(tile, child, inherited, content);
                var scene = tile.Finish();
                int count = (int)(cols * rows);
                if (scene.Count > (20000 - expandedCommands) / count) throw new InvalidDataException("Pattern command budget exceeded.");
                expandedCommands += count * scene.Count;
                target.Save();
                target.ClipPath(path, Rule(style.Rule));
                target.Transform(map);
                for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    target.Save();
                    target.Translate(x + (firstX + i) * tw, y + (firstY + j) * th);
                    target.DrawScene(scene);
                    target.Restore();
                }
                target.Restore();
            }
            finally { active.Remove(pattern); }
        }
    }
}
