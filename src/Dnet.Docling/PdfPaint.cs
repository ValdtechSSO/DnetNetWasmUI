namespace Dnet.Docling;

internal sealed partial class PdfText
{
    private readonly List<(double X, double Y, double X2, double Y2, bool Rectangle)> path = [];
    private (double X, double Y)? pen, startPoint;
    private const int MaxShapes = 50000;

    private void Paint(string op)
    {
        double N(int back) => Number(args[^back]);
        int Color(int back) => (int)Math.Round(255 * Math.Clamp(N(back), 0, 1));
        (double X, double Y) Point(double x, double y) =>
            (x * matrix.A + y * matrix.C + matrix.E, pageHeight - x * matrix.B - y * matrix.D - matrix.F);
        void Line((double X, double Y) to)
        {
            if (pen is { } p && path.Count < MaxShapes) path.Add((p.X, p.Y, to.X, to.Y, false));
            pen = to;
        }
        switch (op)
        {
            case "rg" or "RG" when args.Count >= 3:
                int rgb = Color(3) << 16 | Color(2) << 8 | Color(1);
                if (op == "rg") state.Fill = rgb; else state.Stroke = rgb;
                break;
            case "g" or "G" when args.Count >= 1:
                if (op == "g") state.Fill = Color(1) * 0x010101; else state.Stroke = Color(1) * 0x010101;
                break;
            case "k" or "K" when args.Count >= 4:
                int Component(int i) => (255 - Color(i)) * (255 - Color(1)) / 255;
                int value = Component(4) << 16 | Component(3) << 8 | Component(2);
                if (op == "k") state.Fill = value; else state.Stroke = value;
                break;
            case "w" when args.Count > 0: state.Pen = Math.Abs(N(1)); break;
            case "m" when args.Count >= 2: pen = startPoint = Point(N(2), N(1)); break;
            case "l" when args.Count >= 2: Line(Point(N(2), N(1))); break;
            case "h" when startPoint.HasValue: Line(startPoint.Value); break;
            case "c" or "v" or "y" when args.Count >= 2: pen = Point(N(2), N(1)); break;
            case "re" when args.Count >= 4 && path.Count < MaxShapes:
                var a = Point(N(4), N(3));
                var b = Point(N(4) + N(2), N(3) + N(1));
                if (matrix.B == 0 && matrix.C == 0 || matrix.A == 0 && matrix.D == 0)
                    path.Add((a.X, a.Y, b.X, b.Y, true));
                pen = startPoint = a;
                break;
            case "s" or "S" or "f" or "f*" or "F" or "B" or "B*" or "b" or "b*" or "n":
                if (op is "s" or "b" or "b*" && startPoint.HasValue) Line(startPoint.Value);
                if (op != "n") CommitPath(op is not ("s" or "S"), op is not ("f" or "F" or "f*"));
                path.Clear();
                pen = startPoint = null;
                break;
        }
    }

    private void CommitPath(bool fill, bool stroke)
    {
        double width = state.Pen * Math.Sqrt(matrix.A * matrix.A + matrix.B * matrix.B);
        if (!double.IsFinite(width)) return;
        foreach (var (x, y, x2, y2, rectangle) in path)
        {
            if (shapes.Count >= MaxShapes) break;
            if (!double.IsFinite(x + y + x2 + y2)) continue;
            if (rectangle && fill) shapes.Add(new(x, y, x2, y2, state.Fill, 0, true));
            if (!stroke) continue;
            if (!rectangle) shapes.Add(new(x, y, x2, y2, state.Stroke, width, false));
            else
            {
                shapes.Add(new(x, y, x2, y, state.Stroke, width, false));
                shapes.Add(new(x2, y, x2, y2, state.Stroke, width, false));
                shapes.Add(new(x2, y2, x, y2, state.Stroke, width, false));
                shapes.Add(new(x, y2, x, y, state.Stroke, width, false));
            }
        }
    }
}
