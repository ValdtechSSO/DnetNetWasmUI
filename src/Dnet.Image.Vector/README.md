# Dnet.Image.Vector

Read, render and export a static SVG subset on .NET 10 or NetWasm. This package references Dnet.Image, Drawing, Scene and Typography. It uses no browser DOM.

```csharp
using Dnet.Image;
using Dnet.Image.Vector;

var document = SvgDocument.Parse("""
    <svg viewBox="0 0 64 64">
      <defs>
        <linearGradient id="sky">
          <stop offset="0" stop-color="#142030"/>
          <stop offset="100%" stop-color="#0592ab"/>
        </linearGradient>
        <symbol id="disc" viewBox="0 0 64 64">
          <circle cx="32" cy="32" r="30" fill="url(#sky)"/>
        </symbol>
      </defs>
      <use href="#disc" width="64" height="64"/>
    </svg>
    """);
document.AddPath("M16 32L28 44L48 20", null, new Rgba(255, 255, 255, 255), 4);
RgbaImage preview = document.Render(256, 256);
string svg = document.ToSvg();
var recording = document.ToScene();
string replayable = SvgDocument.FromScene(recording).ToSvg();
```

Use `new SvgDocument(width, height)` for a blank scene. `SvgDocument.FromImage(image)` takes a snapshot and embeds a PNG. ToSvg retains the document's SVG primitives and writes resolved styles. ToScene freezes the drawing at the document size. Use Render(width, height) on the SVG document to recompile at a different resolution. Scene export preserves paths, gradients, text, transforms and path clips. Images and isolated layers are embedded PNGs.

## Static SVG subset

- Groups, paths, rectangles with optional corner radii, lines, circles, ellipses, polylines, polygons, viewBox alignment (none, meet, slice and all nine positions), translation, scale, rotation, skew and affine matrices. Nested SVG viewports clip to their bounds and respect viewBox alignment. Use unitless lengths or px for geometry. Strokes have round joins. Solid strokes retain the default round caps. Dashed strokes default to butt caps. Set stroke-linecap explicitly for butt, square or round caps.
- Numeric stroke-dasharray and stroke-dashoffset inherit through groups and CSS rules. Odd patterns repeat twice, all-zero patterns become solid, each contour restarts the phase and a positive pathLength calibrates dash distances. The compiler expands these strokes to vector outlines, with a limit of 256 pattern values and 262,144 characters per expanded path. Percentage dash lengths and miter joins are unsupported.
- Local defs, use and symbol instances, including forward references. No scripts, DTDs or external resources. PNG data URLs are supported on image elements.
- Element, class and ID rules with compound selectors such as `rect.panel.hot#main`, presentation attributes, inline paint declarations, inherited paints, currentColor, group opacity, solid hexadecimal colours, numeric rgb() and basic named colours. Specificity and source order resolve conflicts. Combinators, pseudo-classes, external stylesheets and at-rules are unsupported.
- Linear and centred radial gradients in object or user coordinates, transformed gradients and strictly increasing stops. Use numeric or percentage offsets.
- User-space clip paths and masks. Masks use luminance by default or alpha with mask-type="alpha". A single opaque white shape (any opaque solid colour for alpha masks) becomes a vector clip. Multi-shape clips, other masks, group opacity and filtered layers use intermediate viewport rasters. Filter and mask regions are bounded by the viewport.
- Named inputs and results with SourceGraphic, SourceAlpha, feFlood, feBlend, feComposite, feMerge, feGaussianBlur (isotropic, up to 32 device pixels of deviation), feOffset, feColorMatrix (4×5 matrix) and feDropShadow. Inputs must precede their consumers. The graph is limited to 16 primitives and 16 inputs per merge. Blending uses sRGB channels with normal, multiply, screen, darken, lighten and difference modes. Composite operators include over, in, out, atop and xor.
- Single-line, solid-fill text with start, middle or end anchors. Roboto is the default. Use `document.RegisterFont("Example", FontFace.Load(bytes))` from Dnet.Image.Typography to supply a local TrueType font. Font files are not embedded into exported SVG. Text stays selectable in vector PDF output unless an isolated raster layer contains it. The inherited direction property accepts ltr (default), rtl and auto. Start and end anchors follow the resolved direction. Text uses the bidirectional and OpenType subset of Typography. Nested tspan elements keep their own styles and single x, y, dx and dy positions. Each span is shaped separately. Character-position lists, per-character rotation and cross-span shaping are unsupported.

Pattern fills support userSpaceOnUse and objectBoundingBox units, viewBox, patternTransform and repeated clipped scene commands. Each fill is limited to 4,096 tiles within a shared budget of 20,000 expanded commands. Pattern strokes and external patterns are unsupported.

## Distance along a curve

```csharp
var path = new PathMeasure("M0 10Q50 80 100 10 M120 20H170");
var (point, tangent) = path.Sample(path.Length / 2);
```

Length and sampling use the drawing engine's adaptive line subdivision in user coordinates. Closing edges contribute to distance. Moves between contours add zero. Sampling clamps to the path ends and returns the incoming tangent at an exact join. A path containing only moves has no tangent.

## Boolean fill geometry

```csharp
string cutout = PathBoolean.Combine("M0 0H64V64H0Z", "M16 16H48V48H16Z", PathOperation.Difference);
document.AddPath(cutout, new Rgba(255, 255, 255, 255));
```

Union, intersection, difference and exclusive-or split flattened edges at crossings. Results are SVG fill paths made of adjacent trapezoids. Stroking them exposes internal edges. Limits include 2,048 non-horizontal edges and 8,192 distinct vertical levels.

Use `PathBoolean.CombineContours(first, second, operation)` for a strokeable outline. It splits Béziers at extrema and intersections, evaluates the winding on both sides of each section, and joins the exposed edges. Quadratics are converted to cubics and elliptical arcs use cubic approximations. The numeric tolerance scales with coordinate magnitude. Coincident or nearly tangent curves can be ambiguous. The operation rejects over-budget inputs and open results. Limits include 1,024 monotone spans, 4,096 output edges and a bounded subdivision budget. The existing `Combine` remains available for fill-only geometry.

## Resource limits

The parser accepts up to 10,000 elements, depth 32, 262,144 characters per path and 16,777,216 pixels per surface. Expansion and intermediate layers have separate limits. Apply tighter application-specific budgets for untrusted input. Unsupported constructs can be rejected or rendered differently from a full browser SVG implementation.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
