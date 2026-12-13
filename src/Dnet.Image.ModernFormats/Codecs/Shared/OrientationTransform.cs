// Adapted from Meziantou.Framework.Imaging (MIT), © Gérald Barré. See THIRD-PARTY-NOTICES.md.
namespace Dnet.Image.ModernFormats.Codecs;

internal readonly record struct OrientationTransform(bool Transpose, bool FlipX, bool FlipY)
{
    public static OrientationTransform Identity => default;

    public bool IsIdentity => !Transpose && !FlipX && !FlipY;

    public static OrientationTransform ForRotation(RotateMode mode) => mode switch
    {
        RotateMode.None => Identity,

        // dest(x, y) = src(y, H - 1 - x): the bottom-left source pixel becomes the top-left one
        RotateMode.Rotate90 => new(Transpose: true, FlipX: false, FlipY: true),
        RotateMode.Rotate180 => new(Transpose: false, FlipX: true, FlipY: true),

        // dest(x, y) = src(W - 1 - y, x): the top-right source pixel becomes the top-left one
        RotateMode.Rotate270 => new(Transpose: true, FlipX: true, FlipY: false),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The rotation is not valid."),
    };

    public static OrientationTransform ForFlip(FlipMode mode) => mode switch
    {
        FlipMode.Horizontal => new(Transpose: false, FlipX: true, FlipY: false),
        FlipMode.Vertical => new(Transpose: false, FlipX: false, FlipY: true),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "The flip mode is not valid."),
    };

    public static OrientationTransform ForOrientation(ExifOrientation orientation) => orientation switch
    {
        ExifOrientation.TopLeft => Identity,
        ExifOrientation.TopRight => ForFlip(FlipMode.Horizontal),
        ExifOrientation.BottomRight => ForRotation(RotateMode.Rotate180),
        ExifOrientation.BottomLeft => ForFlip(FlipMode.Vertical),

        // 5: stored row r is displayed as column r and stored column c as row c (transpose)
        ExifOrientation.LeftTop => new(Transpose: true, FlipX: false, FlipY: false),
        ExifOrientation.RightTop => ForRotation(RotateMode.Rotate90),

        // 7: stored row r is displayed as column W' - 1 - r and stored column c as row H' - 1 - c (transverse)
        ExifOrientation.RightBottom => new(Transpose: true, FlipX: true, FlipY: true),
        ExifOrientation.LeftBottom => ForRotation(RotateMode.Rotate270),
        _ => throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation must be between 1 and 8."),
    };

    public OrientationTransform Then(OrientationTransform next)
    {
        // A transposition exchanges the axes that the flips of the next transform act on
        return new OrientationTransform(
            Transpose ^ next.Transpose,
            FlipX ^ (Transpose ? next.FlipY : next.FlipX),
            FlipY ^ (Transpose ? next.FlipX : next.FlipY));
    }

    public ExifOrientation ToExifOrientation() => (Transpose, FlipX, FlipY) switch
    {
        (false, false, false) => ExifOrientation.TopLeft,
        (false, true, false) => ExifOrientation.TopRight,
        (false, true, true) => ExifOrientation.BottomRight,
        (false, false, true) => ExifOrientation.BottomLeft,
        (true, false, false) => ExifOrientation.LeftTop,
        (true, false, true) => ExifOrientation.RightTop,
        (true, true, true) => ExifOrientation.RightBottom,
        (true, true, false) => ExifOrientation.LeftBottom,
    };

    public Size GetOutputSize(Size source) => Transpose ? new Size(source.Height, source.Width) : source;

    public Rectangle MapRectangleToSource(Size source, Rectangle destination)
    {
        // The columns of the result are the rows of the source when the transform transposes
        var (u, uLength) = Transpose ? (destination.Y, destination.Height) : (destination.X, destination.Width);
        var (v, vLength) = Transpose ? (destination.X, destination.Width) : (destination.Y, destination.Height);
        var x = FlipX ? source.Width - (u + uLength) : u;
        var y = FlipY ? source.Height - (v + vLength) : v;
        return new Rectangle(x, y, uLength, vLength);
    }

    public Point MapPoint(Size source, Point point)
    {
        var u = FlipX ? source.Width - 1 - point.X : point.X;
        var v = FlipY ? source.Height - 1 - point.Y : point.Y;
        return Transpose ? new Point(v, u) : new Point(u, v);
    }
}
