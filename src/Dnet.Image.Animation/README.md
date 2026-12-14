# Dnet.Image.Animation

A seekable 2D animation player for .NET 10 and NetWasm AOT. The package references Dnet.Image and Scene. Scene brings in Drawing and Typography. An application supplies the clock. Each sample produces an independent scene that can be drawn, exported or passed to a GPU surface.

## Animate a scene

```csharp
using Dnet.Image;
using Dnet.Image.Animation;
using Dnet.Image.Scene;

var badge = new SceneRecorder(32, 32);
badge.FillEllipse(16, 16, 12, 12, new Rgba(240, 80, 60, 255));
var timeline = new SceneTimeline(320, 180);
timeline.Add(badge.Finish(),
    new SceneKeyframe(0, 0, 70, Easing: new Easing(.42, 0, .58, 1)),
    new SceneKeyframe(60, 280, 70));
RgbaImage halfway = timeline.Frame(30).Render();
```

Frame numbers may be fractional. A track holds its first and last pose outside the key range. A key controls the interval that follows it. Set `Hold` on its easing to jump to the next pose at the interval boundary. Translation, rotation in degrees and signed scale use the scene origin. A zero scale hides the track.

## Sample Lottie JSON

```csharp
var animation = LottieAnimation.Parse(json);
var frame = animation.AtTime(elapsedSeconds, loop: true);
var rgba = frame.Render();
```

`AtTime` counts from the composition in point. `Frame` takes absolute frame numbers in the half-open interval from `Start` to `End`. This is a subset of [Lottie](https://lottie.github.io/lottie-spec/). Use trusted, tested compositions.

- The reader supports solid and shape layers, nested groups, ellipses, rounded rectangles, cubic paths with matching morph topology, flat fills, round strokes, position, anchor, scale, rotation and opacity. Numeric properties support static values, hold, linear and cubic timing. Spatial position curves use 32 samples for distance interpolation.
- Shape styles apply to preceding paths in the same group. Linear and centred radial gradients work for fills and strokes, including animated coordinates, colour stops and independent opacity stops. Offsets must strictly increase within each track. Group opacity multiplies each paint.
- Inline precompositions use their own viewport, start time and positive time stretch. Text layers use embedded Roboto, support multiline point text, left, right and centre alignment, source text keyframes and animated layer transforms. Document properties hold until the next keyframe. The reader does not load external fonts.
- Add, subtract and intersect masks accept animated Bézier paths, inversion and opacity. Masks and layer opacity isolate the affected layer as a bitmap at composition resolution. Time remapping, feathering, expansion, per-character animators, text boxes, advanced stroke styles, modifiers, layer parenting, mattes, effects, external assets, scripts and 3D are outside this subset. Unsupported constructs can throw or render differently. No expressions are evaluated and no files are fetched.
- Limits include 4 million UTF-16 code units, 512 expanded layers, 12 precomposition levels, 32 masks per layer, a cumulative budget of 67,108,864 layer and mask pixels per frame, 10,000 shape items, 24 group levels and 4,096 vertices per animated path. The Scene viewport limit is 16,777,216 pixels. Sampling parses individual properties on demand, so invalid properties can fail at playback.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
