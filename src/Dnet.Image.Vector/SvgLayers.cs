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

        private static RgbaImage MultiplyAlpha(RgbaImage image, double alpha)
        {
            var bytes = image.Pixels.ToArray();
            for (int i = 3; i < bytes.Length; i += 4) bytes[i] = (byte)Math.Round(bytes[i] * alpha);
            return RgbaImage.TakeOwnership(bytes, image.Width, image.Height);
        }

        private RgbaImage Mask(RgbaImage image, Node mask, SceneTransform m, bool clip)
        {
            if (mask.Get("maskContentUnits", "userSpaceOnUse") != "userSpaceOnUse")
                throw new NotSupportedException("Expected user-space mask content.");
            var layer = Layer();
            foreach (var child in mask.Children) Visit(layer, child, new Style().Child(mask), m.Append(mask.Transform));
            var map = layer.Finish().Render().Pixels;
            var bytes = image.Pixels.ToArray();
            bool luminance = !clip && mask.Get("mask-type", "luminance") == "luminance";
            for (int i = 0; i < map.Length; i += 4)
            {
                double a = map[i + 3] / 255d;
                if (luminance) a *= (.2126 * map[i] + .7152 * map[i + 1] + .0722 * map[i + 2]) / 255;
                bytes[i + 3] = (byte)Math.Round(bytes[i + 3] * a);
            }
            return RgbaImage.TakeOwnership(bytes, width, height);
        }

        private RgbaImage Filter(RgbaImage image, Node filter, SceneTransform m)
        {
            if (filter.Children.Count > 16) throw new InvalidDataException("Too many filter primitives.");
            var source = image;
            foreach (var n in filter.Children)
            {
                Reserve(width, height);
                if (n.Get("in") == "SourceGraphic") image = source;
                if (n.Get("in") is not ("" or "SourceGraphic") || n.A.ContainsKey("result"))
                    throw new NotSupportedException("Only sequential SVG filters and SourceGraphic are supported.");
                if (n.Name is "feGaussianBlur" or "feDropShadow")
                {
                    double sigma = n.Value("stdDeviation", n.Name == "feDropShadow" ? 2 : 0);
                    if (sigma < 0) throw new FormatException("Invalid blur deviation.");
                    var blurred = Blur(image, sigma * Math.Sqrt(m.A * m.A + m.B * m.B));
                    if (n.Name == "feGaussianBlur") { image = blurred; continue; }
                    var bytes = blurred.Pixels.ToArray();
                    var c = Fade(Colour(n.Get("flood-color", "black")) ?? default, Alpha(n, "flood-opacity"));
                    for (int i = 0; i < bytes.Length; i += 4)
                    {
                        bytes[i] = c.Red; bytes[i + 1] = c.Green; bytes[i + 2] = c.Blue;
                        bytes[i + 3] = (byte)((bytes[i + 3] * c.Alpha + 127) / 255);
                    }
                    var canvas = Offset(RgbaImage.TakeOwnership(bytes, width, height), n, m, 2);
                    canvas.DrawImage(image, 0, 0);
                    image = canvas.Snapshot();
                }
                else if (n.Name == "feOffset") image = Offset(image, n, m, 0).Snapshot();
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
            }
            return image;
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
