using System.Text;
using Dnet.Image.Drawing;
using Dnet.Image.Scene;

namespace Dnet.Image.Pdf;

public sealed partial class PdfDocument
{
    private sealed partial class Writer
    {
        private static string Matrix(SceneTransform m) =>
            $"{Number(m.A)} {Number(m.B)} {Number(m.C)} {Number(m.D)} {Number(m.E)} {Number(m.F)}";

        private static string Colour(Rgba c) => $"{Number(c.Red/255d)} {Number(c.Green/255d)} {Number(c.Blue/255d)}";

        private static void Path(StringBuilder stream, Geometry geometry, SceneTransform map)
        {
            foreach (var contour in geometry.Contours)
            {
                for (int i = 0; i < contour.Count; i++)
                {
                    if (i > 0 && i == contour.Count - 1 && contour[i] == contour[0])
                    {
                        stream.Append("h\n");
                        break;
                    }
                    var p = map.Map(contour[i].X, contour[i].Y);
                    stream.Append(Number(p.X)).Append(' ').Append(Number(p.Y)).Append(i == 0 ? " m\n" : " l\n");
                }
            }
        }

        private sealed class Resources
        {
            internal readonly HashSet<int> Fonts = [];
            internal readonly HashSet<int> Images = [];
            internal readonly HashSet<int> States = [];
            internal readonly HashSet<int> Patterns = [];

            internal string Encode()
            {
                var resources = new StringBuilder();
                void Add(string group, string prefix, HashSet<int> ids)
                {
                    if (ids.Count == 0) return;
                    resources.Append($"/{group} << ");
                    foreach (int id in ids) resources.Append($"/{prefix}{id} {id} 0 R ");
                    resources.Append(">> ");
                }
                Add("Font", "F", Fonts);
                Add("XObject", "Im", Images);
                Add("ExtGState", "Gs", States);
                Add("Pattern", "P", Patterns);
                return resources.ToString();
            }
        }

        private readonly Dictionary<byte, int> alphaStates = [];
        private readonly Dictionary<RgbaImage, int> images = [];

        private void Opacity(StringBuilder stream, Resources resources, byte alpha)
        {
            if (alpha == 255) return;
            if (!alphaStates.TryGetValue(alpha, out int id))
            {
                string a = Number(alpha / 255d);
                alphaStates.Add(alpha, id = Dictionary($"/Type /ExtGState /ca {a} /CA {a}"));
            }
            resources.States.Add(id);
            stream.Append($"/Gs{id} gs\n");
        }

        private void VectorPage(ImageScene scene, Sheet sheet)
        {
            var page = sheet.Size;
            double scale = Math.Min((page.Width - 2*page.Margin) / scene.Width, (page.Height - 2*page.Margin) / scene.Height);
            double w = scene.Width * scale, h = scene.Height * scale;
            double left = (page.Width - w) / 2, top = (page.Height + h) / 2;
            var fit = new SceneTransform(scale, 0, 0, -scale, left, top);
            var resources = new Resources();
            var stream = new StringBuilder();
            stream.Append($"q\n{Number(left)} {Number(top-h)} {Number(w)} {Number(h)} re W n\n");
            foreach (var cmd in scene.Commands)
            {
                var g = cmd.Geometry;
                var map = fit.Append(g.Matrix);
                stream.Append("q\n");
                foreach (var clip in cmd.Clips)
                {
                    Path(stream, clip, fit.Append(clip.Matrix));
                    stream.Append(clip.Rule == FillRule.NonZero ? "W n\n" : "W* n\n");
                }

                if (cmd.Label is { } label)
                {
                    Opacity(stream, resources, label.Style.Colour.Alpha);
                    stream.Append($"{Matrix(map)} cm\n{Colour(label.Style.Colour)} rg\n");
                    WriteText(stream, resources, label);
                }
                else if (cmd.Raster is { } image)
                {
                    if (!images.TryGetValue(image, out int id)) images.Add(image, id = Image(image));
                    resources.Images.Add(id);
                    var placement = map.Append(new(image.Width, 0, 0, -image.Height, 0, image.Height));
                    stream.Append($"{Matrix(placement)} cm\n/Im{id} Do\n");
                }
                else
                {
                    var paint = cmd.Paint!;
                    if (paint.Type == ScenePaint.Kind.Solid)
                    {
                        var c = paint.Stops[0].Colour;
                        Opacity(stream, resources, c.Alpha);
                        stream.Append(Colour(c)).Append(cmd.Stroke > 0 ? " RG\n" : " rg\n");
                    }
                    else Gradient(stream, resources, paint, map.Append(paint.Matrix), page, cmd.Stroke > 0);
                    stream.Append($"{Matrix(map)} cm\n");
                    Path(stream, g, SceneTransform.Identity);
                    if (cmd.Stroke > 0) stream.Append($"1 J 1 j {Number(cmd.Stroke)} w S\n");
                    else stream.Append(g.Rule == FillRule.NonZero ? "f\n" : "f*\n");
                }
                stream.Append("Q\n");
            }
            stream.Append("Q\n");
            WritePage(sheet, Data("", Encoding.ASCII.GetBytes(stream.ToString())), resources.Encode());
        }

        // PDF pattern matrices map directly into default page coordinates, independent of the current CTM.
        private void Gradient(StringBuilder stream, Resources resources, ScenePaint paint, SceneTransform matrix,
            PdfPageSize page, bool stroke)
        {
            byte alpha = paint.Stops[0].Colour.Alpha;
            if (paint.Stops.All(stop => stop.Colour.Alpha == alpha)) Opacity(stream, resources, alpha);
            else
            {
                int opacity = Shading(paint, true);
                string box = $"0 0 {Number(page.Width)} {Number(page.Height)}";
                int form = Data($"/Type /XObject /Subtype /Form /BBox [{box}] /Group << /S /Transparency /CS /DeviceGray /I true >> " +
                    $"/Resources << /Shading << /Alpha {opacity} 0 R >> >> ",
                    Encoding.ASCII.GetBytes($"q\n{Matrix(matrix)} cm\n/Alpha sh\nQ\n"));
                int state = Dictionary($"/Type /ExtGState /SMask << /S /Luminosity /G {form} 0 R >>");
                resources.States.Add(state);
                stream.Append($"/Gs{state} gs\n");
            }
            int shading = Shading(paint, false);
            int pattern = Dictionary($"/Type /Pattern /PatternType 2 /Shading {shading} 0 R /Matrix [{Matrix(matrix)}]");
            resources.Patterns.Add(pattern);
            stream.Append(stroke ? $"/Pattern CS /P{pattern} SCN\n" : $"/Pattern cs /P{pattern} scn\n");
        }

        private int Shading(ScenePaint paint, bool alpha)
        {
            string Component(Rgba c) => alpha ? Number(c.Alpha / 255d) : Colour(c);
            var stops = paint.Stops.ToList();
            if (stops[0].Offset > 0) stops.Insert(0, new GradientStop(0, stops[0].Colour));
            if (stops[^1].Offset < 1) stops.Add(new GradientStop(1, stops[^1].Colour));
            var functions = new StringBuilder();
            var bounds = new StringBuilder();
            var encode = new StringBuilder();
            for (int i = 1; i < stops.Count; i++)
            {
                functions.Append($"<< /FunctionType 2 /Domain [0 1] /C0 [{Component(stops[i-1].Colour)}] " +
                    $"/C1 [{Component(stops[i].Colour)}] /N 1 >> ");
                encode.Append("0 1 ");
                if (i + 1 < stops.Count) bounds.Append(Number(stops[i].Offset)).Append(' ');
            }
            string function = stops.Count == 2 ? functions.ToString() :
                $"<< /FunctionType 3 /Domain [0 1] /Functions [{functions}] /Bounds [{bounds}] /Encode [{encode}] >>";
            string xy = $"{Number(paint.X)} {Number(paint.Y)}";
            bool radial = paint.Type == ScenePaint.Kind.Radial;
            string coords = radial ? $"{xy} 0 {xy} {Number(paint.U)}" : $"{xy} {Number(paint.U)} {Number(paint.V)}";
            return Dictionary($"/ShadingType {(radial ? 3 : 2)} /ColorSpace /{(alpha ? "DeviceGray" : "DeviceRGB")} " +
                $"/Coords [{coords}] /Function {function} /Extend [true true]");
        }
    }
}
