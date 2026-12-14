using Dnet.Image.Drawing;

namespace Dnet.Image.Scene;

/// <summary>Affine map (ax + cy + e, bx + dy + f) in user coordinates.</summary>
public readonly record struct SceneTransform(double A, double B, double C, double D, double E, double F)
{
    /// <summary>Identity map.</summary>
    public static SceneTransform Identity => new(1, 0, 0, 1, 0, 0);

    /// <summary>Postmultiply by the supplied transformation.</summary>
    public SceneTransform Append(SceneTransform m) => new(A * m.A + C * m.B, B * m.A + D * m.B,
        A * m.C + C * m.D, B * m.C + D * m.D, A * m.E + C * m.F + E, B * m.E + D * m.F + F);

    /// <summary>Return the inverse, rejecting singular or non-finite transforms.</summary>
    public SceneTransform Inverse()
    {
        double s = A * D - B * C;
        var m = new SceneTransform(D / s, -B / s, -C / s, A / s, (C * F - D * E) / s, (B * E - A * F) / s);
        if (!double.IsFinite(s) || !double.IsFinite(m.A) || !double.IsFinite(m.B) || !double.IsFinite(m.C)
            || !double.IsFinite(m.D) || !double.IsFinite(m.E) || !double.IsFinite(m.F))
            throw new ArgumentException("Expected an invertible, finite affine map.");
        return m;
    }

    /// <summary>Apply this map to a point.</summary>
    public DrawingPoint Map(double x, double y) => new(A * x + C * y + E, B * x + D * y + F);

    internal void Apply(DrawingCanvas canvas) => canvas.Transform(A, B, C, D, E, F);
}

/// <summary>Immutable solid or gradient paint for recorded paths.</summary>
public sealed class ScenePaint
{
    internal enum Kind { Solid, Linear, Radial }
    internal readonly Kind Type;
    internal readonly GradientStop[] Stops;
    internal readonly SceneTransform Matrix;
    internal readonly double X, Y, U, V;
    internal readonly DrawingBrush Brush;

    private ScenePaint(Kind type, double x, double y, double u, double v, GradientStop[] stops, SceneTransform matrix)
    {
        Type = type;
        (X, Y, U, V, Matrix) = (x, y, u, v, matrix);
        ArgumentNullException.ThrowIfNull(stops);
        Stops = stops.AsSpan().ToArray();
        Brush = type switch
        {
            Kind.Linear => DrawingBrush.Linear(x, y, u, v, Stops),
            Kind.Radial => DrawingBrush.Radial(x, y, u, Stops),
            _ => DrawingBrush.Solid(Stops[0].Colour)
        };
        if (matrix != SceneTransform.Identity) Brush.MapCoordinates = matrix.Inverse().Map;
    }

    /// <summary>Uniform straight-alpha colour.</summary>
    public static ScenePaint Solid(Rgba colour) => new(Kind.Solid, 0, 0, 0, 0, [new(0, colour)], SceneTransform.Identity);

    /// <summary>Use a colour as a solid paint.</summary>
    public static implicit operator ScenePaint(Rgba colour) => Solid(colour);

    /// <summary>Linear gradient in user coordinates.</summary>
    public static ScenePaint Linear(double x1, double y1, double x2, double y2, params GradientStop[] stops) =>
        new(Kind.Linear, x1, y1, x2, y2, stops, SceneTransform.Identity);

    /// <summary>Radial gradient centred at x,y.</summary>
    public static ScenePaint Radial(double x, double y, double radius, params GradientStop[] stops) =>
        new(Kind.Radial, x, y, radius, 0, stops, SceneTransform.Identity);

    /// <summary>Return a paint with an additional gradient-to-user transformation.</summary>
    public ScenePaint Transform(SceneTransform matrix) => new(Type, X, Y, U, V, Stops, matrix.Append(Matrix));
}
