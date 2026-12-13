// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
using System.Runtime.InteropServices;

namespace Dnet.Image.ModernFormats.Codecs;

[StructLayout(LayoutKind.Auto)]
internal readonly struct Rectangle : IEquatable<Rectangle>
{
    public Rectangle(int x, int y, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if ((long)x + width > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width), width, "The right bound of the rectangle overflows Int32.");

        if ((long)y + height > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(height), height, "The bottom bound of the rectangle overflows Int32.");

        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public Rectangle(Point location, Size size)
        : this(location.X, location.Y, size.Width, size.Height)
    {
    }

    public static Rectangle Empty => default;

    public int X { get; }

    public int Y { get; }

    public int Width { get; }

    public int Height { get; }

    public int Left => X;

    public int Top => Y;

    public int Right => X + Width;

    public int Bottom => Y + Height;

    public Point Location => new(X, Y);

    public Size Size => new(Width, Height);

    public bool IsEmpty => Width == 0 || Height == 0;

    public static Rectangle FromLTRB(int left, int top, int right, int bottom)
    {
        var width = (long)right - left;
        var height = (long)bottom - top;
        if (width is < 0 or > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(right), right, "The right bound must be greater than or equal to the left bound.");

        if (height is < 0 or > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(bottom), bottom, "The bottom bound must be greater than or equal to the top bound.");

        return new Rectangle(left, top, (int)width, (int)height);
    }

    public static Rectangle Intersect(Rectangle a, Rectangle b)
    {
        var left = Math.Max(a.Left, b.Left);
        var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        if (right <= left || bottom <= top)
            return Empty;

        return new Rectangle(left, top, right - left, bottom - top);
    }

    public bool Contains(Point point) => point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;

    public bool Contains(Rectangle rectangle) => rectangle.Left >= Left && rectangle.Right <= Right && rectangle.Top >= Top && rectangle.Bottom <= Bottom;

    public bool IntersectsWith(Rectangle rectangle) => !IsEmpty && !rectangle.IsEmpty && rectangle.Left < Right && Left < rectangle.Right && rectangle.Top < Bottom && Top < rectangle.Bottom;

    public bool Equals(Rectangle other) => X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;

    public override bool Equals([NotNullWhen(true)] object? obj) => obj is Rectangle other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y, Width, Height);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{X},{Y} {Width}x{Height}");

    public static bool operator ==(Rectangle left, Rectangle right) => left.Equals(right);

    public static bool operator !=(Rectangle left, Rectangle right) => !left.Equals(right);
}
