using Dnet.Image.Drawing;
using Dnet.Image.Scene;

namespace Dnet.Image.Vector;

public sealed partial class SvgDocument
{
    private sealed partial class Compiler
    {
        private void Reserve(int w, int h)
        {
            SceneRecorder.CheckSize(w, h);
            layerPixels += (long)w * h;
            if (layerPixels > 67108864) throw new InvalidDataException("SVG layer budget exceeded.");
        }

        private SceneRecorder Layer()
        {
            Reserve(width, height);
            return new SceneRecorder(width, height);
        }

        // A layer image belongs to this compilation alone until it is recorded,
        // so its alpha is scaled and masked in place.
        private static RgbaImage MultiplyAlpha(RgbaImage image, double alpha)
        {
            var bytes = DrawingCanvas.PixelsOf(image);
            for (int i = 3; i < bytes.Length; i += 4) bytes[i] = (byte)Math.Round(bytes[i] * alpha);
            return image;
        }

        private RgbaImage Mask(RgbaImage image, Node mask, SceneTransform m, bool clip)
        {
            if (mask.Get("maskContentUnits", "userSpaceOnUse") != "userSpaceOnUse")
                throw new NotSupportedException("Expected user-space mask content.");
            var layer = Layer();
            foreach (var child in mask.Children) Visit(layer, child, new Style().Child(mask), m.Append(mask.Transform));
            var map = layer.Finish().Render().Pixels;
            var bytes = DrawingCanvas.PixelsOf(image);
            bool luminance = !clip && mask.Get("mask-type", "luminance") == "luminance";
            for (int i = 0; i < map.Length; i += 4)
            {
                double a = map[i + 3] / 255d;
                if (luminance) a *= (.2126 * map[i] + .7152 * map[i + 1] + .0722 * map[i + 2]) / 255;
                bytes[i + 3] = (byte)Math.Round(bytes[i + 3] * a);
            }
            return image;
        }

        private RgbaImage Filter(RgbaImage image, Node filter, SceneTransform m)
        {
            if (filter.Children.Count > 16) throw new InvalidDataException("Too many filter primitives.");
            var source = image;
            var results = new Dictionary<string, RgbaImage> { ["SourceGraphic"] = source };
            RgbaImage Input(string name, RgbaImage previous)
            {
                if (name.Length == 0) return previous;
                if (results.TryGetValue(name, out var saved)) return saved;
                if (name != "SourceAlpha") throw new InvalidDataException("Unknown SVG filter input.");
                Reserve(width, height);
                var pixels = new byte[source.Pixels.Length];
                for (int i = 3; i < pixels.Length; i += 4) pixels[i] = source.Pixels[i];
                return results[name] = RgbaImage.TakeOwnership(pixels, width, height);
            }
            foreach (var n in filter.Children)
            {
                Reserve(width, height);
                var previous = image;
                image = Input(n.Get("in"), previous);
                if (n.Name == "feFlood")
                {
                    var canvas = new DrawingCanvas(width, height);
                    canvas.FillRectangle(0, 0, width, height,
                        Fade(Colour(n.Get("flood-color", "black")) ?? default, Alpha(n, "flood-opacity")));
                    image = canvas.Release();
                }
                else if (n.Name == "feMerge")
                {
                    var canvas = new DrawingCanvas(width, height);
                    if (n.Children.Count > 16) throw new InvalidDataException("Too many merge inputs.");
                    foreach (var child in n.Children)
                    {
                        if (child.Name != "feMergeNode") throw new InvalidDataException("Invalid merge input.");
                        canvas.DrawImage(Input(child.Get("in"), previous), 0, 0);
                    }
                    image = canvas.Release();
                }
                else if (n.Name is "feBlend" or "feComposite")
                    image = Combine(image, Input(n.Get("in2"), previous), n);
                else if (n.Name is "feGaussianBlur" or "feDropShadow")
                {
                    double sigma = n.Value("stdDeviation", n.Name == "feDropShadow" ? 2 : 0);
                    if (sigma < 0) throw new FormatException("Invalid blur deviation.");
                    var blurred = Blur(image, sigma * Math.Sqrt(m.A * m.A + m.B * m.B));
                    if (n.Name == "feGaussianBlur") image = blurred;
                    else image = DropShadow(image, blurred, n, m);
                }
                else if (n.Name == "feOffset") image = Offset(image, n, m, 0).Release();
                else if (n.Name == "feColorMatrix" && n.Get("type", "matrix") == "matrix")
                {
                    var matrix = Numbers(n.Get("values"));
                    if (matrix.Length != 20) throw new FormatException("Expected a 4 by 5 colour matrix.");
                    var src = image.Pixels;
                    var bytes = new byte[src.Length];
                    for (int i = 0; i < bytes.Length; i += 4)
                        for (int c = 0; c < 4; c++)
                        {
                            int k = c * 5;
                            double v = matrix[k+4] * 255;
                            for (int j = 0; j < 4; j++) v += src[i+j] * matrix[k+j];
                            bytes[i+c] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                        }
                    image = RgbaImage.TakeOwnership(bytes, width, height);
                }
                else throw new NotSupportedException("Unsupported SVG filter primitive.");
                if (n.A.TryGetValue("result", out string? name))
                {
                    if (name is "" or "SourceGraphic" or "SourceAlpha" || name.Length > 256)
                        throw new InvalidDataException("Invalid filter result name.");
                    results[name] = image;
                }
            }
            return image;
        }

        private RgbaImage DropShadow(RgbaImage image, RgbaImage blurred, Node n, SceneTransform m)
        {
            // A blur too small to apply returns its input, which is still drawn over the shadow.
            var bytes = ReferenceEquals(blurred, image) ? image.Pixels.ToArray() : DrawingCanvas.PixelsOf(blurred);
            var c = Fade(Colour(n.Get("flood-color", "black")) ?? default, Alpha(n, "flood-opacity"));
            for (int i = 0; i < bytes.Length; i += 4)
            {
                bytes[i] = c.Red; bytes[i + 1] = c.Green; bytes[i + 2] = c.Blue;
                bytes[i + 3] = (byte)((bytes[i + 3] * c.Alpha + 127) / 255);
            }
            var canvas = Offset(RgbaImage.TakeOwnership(bytes, width, height), n, m, 2);
            canvas.DrawImage(image, 0, 0);
            return canvas.Release();
        }

        private RgbaImage Combine(RgbaImage source, RgbaImage backdrop, Node node)
        {
            string mode = node.Name == "feBlend" ? node.Get("mode", "normal") : "normal";
            string op = node.Name == "feComposite" ? node.Get("operator", "over") : "over";
            if (mode is not ("normal" or "multiply" or "screen" or "darken" or "lighten" or "difference"))
                throw new NotSupportedException("Unsupported SVG blend mode.");
            var a = source.Pixels;
            var b = backdrop.Pixels;
            var output = new byte[a.Length];
            for (int i = 0; i < output.Length; i += 4)
            {
                int sa = a[i+3], da = b[i+3];
                var (fa, fb) = op switch
                {
                    "over" => (255, 255-sa), "in" => (da, 0), "out" => (255-da, 0),
                    "atop" => (da, 255-sa), "xor" => (255-da, 255-sa),
                    _ => throw new NotSupportedException("Unsupported SVG composite operator.")
                };
                int wa = sa*fa, wb = da*fb, sum = wa+wb;
                if (sum == 0) continue;
                output[i+3] = (byte)((sum + 127) / 255);
                for (int k = i; k < i+3; k++)
                {
                    int s = a[k], d = b[k];
                    int mixed = mode switch
                    {
                        "multiply" => (s*d+127)/255, "screen" => 255-((255-s)*(255-d)+127)/255,
                        "darken" => Math.Min(s,d), "lighten" => Math.Max(s,d), "difference" => Math.Abs(s-d),
                        _ => s
                    };
                    int ink = (s*(255-da) + mixed*da + 127)/255;
                    output[k] = (byte)((ink*wa + d*wb + sum/2)/sum);
                }
            }
            return RgbaImage.TakeOwnership(output, width, height);
        }

        private DrawingCanvas Offset(RgbaImage image, Node node, SceneTransform m, int fallback)
        {
            double x = node.Value("dx", fallback), y = node.Value("dy", fallback);
            var canvas = new DrawingCanvas(width, height);
            canvas.DrawImage(image, checked((int)Math.Round(x * m.A + y * m.C)), checked((int)Math.Round(x * m.B + y * m.D)));
            return canvas;
        }

        // Two separable passes in premultiplied colour, with transparent pixels outside the viewport.
        private RgbaImage Blur(RgbaImage image, double sigma)
        {
            if (sigma < 0.01) return image;
            if (sigma > 32) throw new NotSupportedException("SVG blur deviation exceeds 32 pixels.");
            int r = (int)Math.Ceiling(3 * sigma);
            var kernel = new double[2*r+1];
            double norm = 0;
            for (int i = -r; i <= r; i++) norm += kernel[i+r] = Math.Exp(-.5 * i * i / (sigma * sigma));
            for (int pass = 0; pass <= 1; pass++)
            {
                var src = image.Pixels;
                var dst = new byte[src.Length];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        double a = 0, red = 0, green = 0, blue = 0;
                        for (int i = -r; i <= r; i++)
                        {
                            int sx = pass == 0 ? x+i : x, sy = pass == 0 ? y : y+i;
                            if ((uint)sx >= width || (uint)sy >= height) continue;
                            int p = (sy * width + sx) * 4;
                            double w = src[p+3] * kernel[i+r];
                            a += w; red += w * src[p]; green += w * src[p+1]; blue += w * src[p+2];
                        }
                        if (a == 0) continue;
                        int k = (y * width + x) * 4;
                        dst[k] = (byte)Math.Round(red/a); dst[k+1] = (byte)Math.Round(green/a);
                        dst[k+2] = (byte)Math.Round(blue/a); dst[k+3] = (byte)Math.Round(a/norm);
                    }
                image = RgbaImage.TakeOwnership(dst, width, height);
            }
            return image;
        }
    }
}
