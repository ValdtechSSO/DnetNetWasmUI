namespace Dnet.Image.Drawing;

public sealed partial class DrawingCanvas
{
    /// <summary>Fill a rectangle with a brush.</summary>
    public void FillRectangle(double x, double y, double width, double height, DrawingBrush brush) =>
        FillPath(DrawingPath.Rectangle(x, y, width, height, 0), brush);

    /// <summary>Fill a rectangle with circular corners, clamping the radius to half the shortest side.</summary>
    public void FillRoundedRectangle(double x, double y, double width, double height, double radius, DrawingBrush brush) =>
        FillPath(DrawingPath.Rectangle(x, y, width, height, radius), brush);

    /// <summary>Fill an ellipse with positive horizontal and vertical radii.</summary>
    public void FillEllipse(double x, double y, double rx, double ry, DrawingBrush brush)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ry);
        FillPath(new DrawingPath().Ellipse(x, y, rx, ry), brush);
    }

    /// <summary>Fill a closed polygon with at least three vertices.</summary>
    public void FillPolygon(ReadOnlySpan<DrawingPoint> vertices, DrawingBrush brush, FillRule rule = FillRule.NonZero)
    {
        if (vertices.Length < 3) throw new ArgumentException("Expected at least three points.", nameof(vertices));
        var path = new DrawingPath().MoveTo(vertices[0].X, vertices[0].Y);
        for (int i = 1; i < vertices.Length; i++) path.LineTo(vertices[i].X, vertices[i].Y);
        FillPath(path, brush, rule);
    }

    /// <summary>Fill all contours together, implicitly closing open contours.</summary>
    public void FillPath(DrawingPath path, DrawingBrush brush, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(brush);
        Rasterize(path, rule, brush, null);
    }

    /// <summary>Stroke a path in user units with round caps and joins. Overlaps composite once.</summary>
    public void DrawPath(DrawingPath path, double width, DrawingBrush brush)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!double.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        double r = width / 2;
        var outline = new DrawingPath();
        foreach (var contour in path.Contours)
        {
            if (contour.Count < 2) continue;
            var a = contour[0];
            outline.Ellipse(a.X, a.Y, r, r);
            for (int i = 1; i < contour.Count; i++)
            {
                var b = contour[i];
                if (b == a) continue;
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double scale = r / Math.Sqrt(dx * dx + dy * dy);
                double nx = -dy * scale, ny = dx * scale;
                // Consistent winding makes the nonzero fill a union of quads and round joins.
                outline.MoveTo(a.X - nx, a.Y - ny).LineTo(b.X - nx, b.Y - ny)
                    .LineTo(b.X + nx, b.Y + ny).LineTo(a.X + nx, a.Y + ny);
                if (b != contour[0]) outline.Ellipse(b.X, b.Y, r, r);
                a = b;
            }
        }
        FillPath(outline, brush);
    }
}
