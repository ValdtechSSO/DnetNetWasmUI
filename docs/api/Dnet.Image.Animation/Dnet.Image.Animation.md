# Dnet.Image.Animation

Assembly `Dnet.Image.Animation`. [Index](../README.md)

## Easing

```csharp
public struct Easing : IEquatable<Easing>
```

Temporal interpolation to the next keyframe. Control points use normalized time and progress.

- `public Easing(double X1, double Y1, double X2, double Y2, bool Hold = false)`: Temporal interpolation to the next keyframe. Control points use normalized time and progress.
- `public bool Hold { get; init; }`
- `public static Easing Linear { get; }`: Constant speed.
- `public double X1 { get; init; }`
- `public double X2 { get; init; }`
- `public double Y1 { get; init; }`
- `public double Y2 { get; init; }`
- `public double Evaluate(double progress)`: Map normalized time through a cubic timing curve.

## LottieAnimation

```csharp
public sealed class LottieAnimation
```

A bounded, seekable player for 2D Lottie layers. No scripts or external assets.

- `public double Duration { get; }`: Duration in seconds.
- `public double End { get; }`: Exclusive composition out point.
- `public double FrameRate { get; }`: Frames per second.
- `public int Height { get; }`: Canvas height in pixels.
- `public double Start { get; }`: Inclusive composition in point.
- `public int Width { get; }`: Canvas width in pixels.
- `public ImageScene AtTime(double seconds, bool loop = true)`: Sample elapsed seconds relative to the in point. Playback loops by default.
- `public ImageScene Frame(double frame)`: Sample an absolute fractional frame in the composition.
- `public static LottieAnimation Parse(string json)`: Read a self-contained Lottie JSON composition of up to four million UTF-16 code units.

## SceneKeyframe

```csharp
public struct SceneKeyframe : IEquatable<SceneKeyframe>
```

Position in pixels, rotation in degrees and signed scale factors about a scene's origin.

- `public SceneKeyframe(double Frame, double X, double Y, double Rotation = 0, double ScaleX = 1, double ScaleY = 1, Easing? Easing = null)`: Position in pixels, rotation in degrees and signed scale factors about a scene's origin.
- `public Easing? Easing { get; init; }`
- `public double Frame { get; init; }`
- `public double Rotation { get; init; }`
- `public double ScaleX { get; init; }`
- `public double ScaleY { get; init; }`
- `public double X { get; init; }`
- `public double Y { get; init; }`

## SceneTimeline

```csharp
public sealed class SceneTimeline
```

Reuse immutable scenes on independent tracks. Frames before or after a track hold the nearest pose.

- `public SceneTimeline(int width, int height)`: Create an animation viewport.
- `public void Add(ImageScene scene, params SceneKeyframe[] keys)`: Append a track in back-to-front order. Keys must be in strictly increasing order.
- `public ImageScene Frame(double frame)`: Sample the timeline at a fractional frame.
