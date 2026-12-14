using Dnet.Image.Scene;

namespace Dnet.Image.Animation;

/// <summary>Temporal interpolation to the next keyframe. Control points use normalized time and progress.</summary>
public readonly record struct Easing(double X1, double Y1, double X2, double Y2, bool Hold = false)
{
    /// <summary>Constant speed.</summary>
    public static Easing Linear => new(0,0,1,1);

    /// <summary>Map normalized time through a cubic timing curve.</summary>
    public double Evaluate(double progress)
    {
        if (!double.IsFinite(progress) || !double.IsFinite(X1) || !double.IsFinite(X2) ||
            !double.IsFinite(Y1) || !double.IsFinite(Y2) || X1 is < 0 or > 1 || X2 is < 0 or > 1)
            throw new ArgumentException("Invalid timing curve.");
        if (progress >= 1) return 1;
        if (Hold || progress <= 0) return 0;
        if (X1 == Y1 && X2 == Y2) return progress;
        static double Bezier(double t, double a, double b) => t*(3*(1-t)*((1-t)*a+t*b)+t*t);
        double lo = 0, hi = 1;
        for (int i = 0; i < 32; i++)
        {
            double mid = (lo+hi)/2;
            if (Bezier(mid,X1,X2) < progress) lo = mid;
            else hi = mid;
        }
        return Bezier((lo+hi)/2,Y1,Y2);
    }
}

/// <summary>Position in pixels, rotation in degrees and signed scale factors about a scene's origin.</summary>
public readonly record struct SceneKeyframe(double Frame, double X, double Y, double Rotation = 0,
    double ScaleX = 1, double ScaleY = 1, Easing? Easing = null);

/// <summary>Reuse immutable scenes on independent tracks. Frames before or after a track hold the nearest pose.</summary>
public sealed class SceneTimeline
{
    private readonly List<(ImageScene Scene, SceneKeyframe[] Keys)> tracks = [];
    private readonly int width, height;

    /// <summary>Create an animation viewport.</summary>
    public SceneTimeline(int width, int height)
    {
        _ = new SceneRecorder(width, height);
        this.width = width;
        this.height = height;
    }

    /// <summary>Append a track in back-to-front order. Keys must be in strictly increasing order.</summary>
    public void Add(ImageScene scene, params SceneKeyframe[] keys)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Length is 0 or > 65536 || tracks.Count == 1024) throw new ArgumentException("Invalid track size.");
        double previous = double.NegativeInfinity;
        foreach (var k in keys)
        {
            if (k.Frame <= previous || !double.IsFinite(k.Frame) || !double.IsFinite(k.X) || !double.IsFinite(k.Y)
                || !double.IsFinite(k.Rotation) || !double.IsFinite(k.ScaleX) || !double.IsFinite(k.ScaleY))
                throw new ArgumentException("Invalid keyframe.");
            k.Easing?.Evaluate(0);
            previous = k.Frame;
        }
        tracks.Add((scene, (SceneKeyframe[])keys.Clone()));
    }

    /// <summary>Sample the timeline at a fractional frame.</summary>
    public ImageScene Frame(double frame)
    {
        if (!double.IsFinite(frame)) throw new ArgumentOutOfRangeException(nameof(frame));
        var target = new SceneRecorder(width,height);
        foreach (var (scene, keys) in tracks)
        {
            int lo = 0, hi = keys.Length;
            while (lo < hi)
            {
                int mid = (lo+hi)/2;
                if (keys[mid].Frame <= frame) lo = mid+1;
                else hi = mid;
            }
            var a = keys[Math.Max(0,lo-1)];
            var b = keys[Math.Min(lo,keys.Length-1)];
            double t = a.Frame == b.Frame ? 0 : (a.Easing ?? Easing.Linear).Evaluate((frame-a.Frame)/(b.Frame-a.Frame));
            double Mix(double x, double y) => x + (y-x)*t;
            double sx = Mix(a.ScaleX,b.ScaleX), sy = Mix(a.ScaleY,b.ScaleY);
            if (sx == 0 || sy == 0) continue;
            target.Save();
            target.Translate(Mix(a.X,b.X),Mix(a.Y,b.Y));
            target.Rotate(Mix(a.Rotation,b.Rotation));
            target.Scale(sx,sy);
            target.DrawScene(scene);
            target.Restore();
        }
        return target.Finish();
    }
}
