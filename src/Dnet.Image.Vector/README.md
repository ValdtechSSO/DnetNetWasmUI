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

- Groups, paths, rectangles with optional corner radii, lines, circles, ellipses, polylines, polygons, centred viewBox fit, translation, scale, rotation, skew and affine matrices. Strokes have round joins and caps. Use unitless lengths or px.
- Local defs, use and symbol instances, including forward references. No scripts, DTDs or external resources. PNG data URLs are supported on image elements.
- Element, class and ID rules, presentation attributes, inline paint declarations, inherited paints, currentColor, group opacity, solid hexadecimal colours, numeric rgb() and basic named colours. Compound CSS selectors, external stylesheets and at-rules are unsupported.
- Linear and centred radial gradients in object or user coordinates, transformed gradients and strictly increasing stops. Use numeric or percentage offsets.
- User-space clip paths and masks. Masks use luminance by default or alpha with mask-type="alpha". Multi-shape clips, masks, group opacity and filtered layers use intermediate viewport rasters. Filter and mask regions are bounded by the viewport.
- Sequential feGaussianBlur (isotropic, up to 32 device pixels of deviation), feOffset, feColorMatrix (4×5 matrix) and feDropShadow. Named filter graphs are unsupported.
- Single-line, solid-fill text with start, middle or end anchors. Roboto is the default. Use `document.RegisterFont("Example", FontFace.Load(bytes))` from Dnet.Image.Typography to supply a local TrueType font. Font files are not embedded into exported SVG. Text stays selectable in vector PDF output unless an isolated raster layer contains it. The inherited direction property accepts ltr (default), rtl and auto. Start and end anchors follow the resolved direction. Text uses the bidirectional and OpenType subset of Typography. The tspan element is unsupported.

## Boolean fill geometry

```csharp
string cutout = PathBoolean.Combine("M0 0H64V64H0Z", "M16 16H48V48H16Z", PathOperation.Difference);
document.AddPath(cutout, new Rgba(255, 255, 255, 255));
```

Union, intersection, difference and exclusive-or split flattened edges at crossings. Results are SVG fill paths made of adjacent trapezoids. Stroking them exposes internal edges. Limits include 2,048 non-horizontal edges and 8,192 distinct vertical levels.

## Resource limits

The parser accepts up to 10,000 elements, depth 32, 262,144 characters per path and 16,777,216 pixels per surface. Expansion and intermediate layers have separate limits. Apply tighter application-specific budgets for untrusted input. Unsupported constructs can be rejected or rendered differently from a full browser SVG implementation.

Licensed under Apache-2.0. See LICENSE.md and the notices in Dnet.Image.
