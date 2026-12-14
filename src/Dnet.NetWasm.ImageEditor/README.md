# Dnet.NetWasm.ImageEditor

The browser package for [DnetImageEditor](https://github.com/ValdtechSSO/DnetNetWasmUI) includes the Canvas bindings and a standalone AOT build of the Dnet.Image processor. The editor loads that build on demand. Applications that use Dnet.Image directly should reference the packages they use.

```csharp
using Dnet.NetWasm.ImageEditor;

var services = new Services().AddDnet().AddDnetImageEditor();
```

- The default registration and `new ImageEditorBrowser()` use `ImageEditorEngine.DnetImage`. The package includes the worker module. Opening an image does not download it.
- Canvas handles decoding, editing, previews and native-size exports. If `MaxOutputDimension` reduces the selection, Dnet.Image applies Lanczos3 and encodes PNG, JPEG or lossless WebP. JPEG composites onto white before resizing. Unedited images keep their original bytes.
- The NuGet package includes the processor attribution and license files under `notices/Dnet.Image/`.
- Pictures stay in the browser. The editor passes bytes between .NET and JavaScript without base64.

## Photo presets

Set the optional `Presets` list on `DnetImageEditor` to show additional toolbar buttons. Supply a localized `Label` for each `ImageEditorPreset`. For example, a warm grade can use `Exposure = 0.25`, `Temperature = 18`, `Black = 3`, `White = 249` and `Gamma = 1.08`. The RGBA8 pipeline composes these adjustments before applying optional `BlurRadius` and `Sobel` filters. Each click edits the current full image and refreshes the preview. Reset restores the original. Custom browser adapters opt in by implementing `IImageEditorProcessor`.

One worker processes a preset at a time, using an independent full-frame transfer in each direction. Very large photos can therefore require substantial temporary memory. Neither opening the dialog nor a native-size export on its own loads the processor.

### Optional WebGPU adjustments

Set `ImageEditorPreset.PreferWebGpu = true` to try GPU presentation. In the Showcase open `/ImageEditor?imageGpu=1`, upload an opaque photo and select Warm, Blur and Edges. The default stays on the managed path. A 256-pixel ramp sent to the same processor captures the composed exposure, temperature, levels and gamma. The editor uploads the source once and keeps two textures across consecutive operations. Blur runs three pairs of horizontal and vertical passes. Edges runs Sobel and then releases the surface because the output has a transparent border. The editor reads a four-byte transparency flag during upload. Transparent photos, blur radii above 16, unavailable adapters and failed dispatches use the managed path. Inspect `data-image-backend` on the working canvas for the most recent preset. WebGPU requires a secure context.

## Layers

Set `DnetImageEditor.LayerTools` to an `ImageEditorLayerTools` instance with the localized control labels and optional trusted SVG presets. The Showcase enables this for uploaded photos and re-edits on `/ImageEditor`. Custom browser adapters opt in through `IImageEditorLayers`.

- Open Layers to add a plain text label or a stamp. Select a layer in the list or drag it by its bounding box. The selected layer takes precedence when boxes overlap. X and Y specify its centre in source pixels. Width preserves the aspect ratio.
- Hide, reorder or remove layers. Undo and Redo store up to 50 layer changes per dialog. A drag adds one change. The thumbnail updates on release. Applying the dialog exports the visible composite, including any selected crop. With no visible layers or other edits the original bytes are preserved.
- Crop, rotate and flip flatten visible layers and discard hidden layers, layer history and the adjustment backup. Photo presets modify the background while preserving overlays. Reset restores the original. Reopening an exported file starts with a flat image.
- The panel is available up to 16,777,216 source pixels. Each of the 16 layers can cover up to 4,194,304 pixels at a width of up to 8,192 pixels. Text is limited to 120 UTF-16 code units and application SVG to 65,536.

The browser loads the separate `layers/` AOT module when adding the first layer or using project files. Scene and Vector run on the page. A normal overlay keeps the photo in Canvas. During a drag, Scene redraws the union of the old and new bounds, including overlapping layers. Only that rectangle crosses from Wasm into Canvas. A non-normal blend needs an extra copy of the photo in Wasm. Each 3840 × 2160 RGBA8 surface costs about 31.6 MiB before browser overhead.

## Editable photo projects

Enable `ImageEditorLayerTools.Project` with localized control labels. Custom hosts implement `IImageEditorProjects`. Use Layers to change the opacity percentage, toggle the ellipse mask, choose Normal, Multiply, Screen or Difference and edit text. Revert photo adjustments restores the photo before the first preset and retains all current layers. It works on the whole adjustment series. Undo and Redo operate on the layer stack.

Save project downloads a local `.dnetimage` file. In an open editor choose Layers → Open project to replace the working photo and recover editable text, stamps, geometry, visibility, masks and blend modes. Import starts a fresh layer history and resets the selection. Reset still returns to the image that opened the dialog. Apply exports a flat image.

The DNIM version 1 file contains a UTF-8 header of up to 4 MiB, the working RGBA8 photo and, when adjusted, one additional unadjusted frame. A project may contain pixels hidden by overlays or outside a pending crop. Share a flattened export if those pixels should stay private. The reader checks the version, exact frame sizes, up to 16,384 pixels per side, at most 16,777,216 pixels, field ranges and registered SVG sources. Staging completes before replacing the current canvas. Project files and Scene layer archives have separate readers.

## Large selections

A reduced selection of at most 524,288 pixels (2 MiB RGBA) uses the lazy
AOT processor on the page when no worker is already running. Reduction and
encoding run synchronously after loading, so a small export can still occupy
the UI thread. The editor reuses an existing worker after a smaller crop.
Above this budget a crop, rotation or flip that needs a reduced export
starts one worker when possible. The editor waits until export to allocate
the remaining workers for the selection. The SDK bundler combines the
JavaScript dependencies into `dispatch.mjs` at build time. The same file
supports the page fallback. Below 4 MP the editor uses one worker.
From 4 MP to under 12 MP it uses up to three workers for JPEG and PNG,
and up to four for WebP. Larger inputs use up to four, leaving one logical core
available when possible. Each worker reads one transferred band at a time.
The C# sampler includes neighbouring source rows and uses full-image
coordinates. It reuses Lanczos weights on both axes at the same dimensions.
The SIMD pass combines four RGBA results before narrowing to bytes.
For vertical reductions of at least 2× with source widths divisible by
four, adjacent rows share the unpacking of overlapping source pixels.
The order of floating-point additions stays the same for each result.

With at least two workers PNG and JPEG use one encoder while the others
reduce the next bands. WebP dedicates an encoder with three or four workers,
or with two workers on its output pass. An encoder-only job skips the
resize tables and source buffer. In the other configurations the first
worker also reduces its own rows. Bands arrive in order without assembling
a full RGBA result. Before sampling overlap, each large input band targets
384 KiB for PNG with at least two reducers, 768 KiB for other PNG exports,
896 KiB for WebP or 1 MiB for JPEG. Workers close on
reset, editor disposal or after 30 seconds of inactivity.

Serve the published `_content/Dnet.NetWasm.ImageEditor/worker/` directory
from the application origin. For a strict CSP, allow same-origin workers and
add `dnet-image-worker` to the Trusted Types policy names. Shared memory and
cross-origin isolation are unnecessary. If workers cannot start or fail
during export, the editor reuses the work canvas and runs C# on the page.

With two or more reducers, workers transfer consumed source bands back with their replies.
The page drops the buffers immediately so the allocating thread can reclaim
the backing stores without waiting for separate worker garbage collections.
PNG retains the previous row and drains completed bytes into private
transferable parts after 64 KiB. The editor keeps the header, IDAT parts
and trailer as private byte arrays. For managed exports each stream request
copies the encoded parts into a fresh managed array through a synchronous
memory view. Mutating a returned stream cannot affect subsequent reads.
The original file and browser-native exports use the asynchronous Blob path.
If the first scanline expands substantially, the encoder streams stored
blocks while counting the compressed length. If the final size comparison
selects the other representation, the encoder replays the private canvas.
Only one candidate payload is retained at a time. JPEG uses eight-row boundaries and pads only the
last strip. A complete strip can reuse the resize buffer. The encoder
transfers complete bytes after each strip.

WebP collects global frequencies before emitting VP8L. For a reduced
RGBA output of at most 8 MiB, a dedicated encoder can hold the transferred
bands until it writes the file. The second pass reads them in order. This
avoids a second canvas readback and resize. This storage belongs to the
worker's JavaScript heap and is released at the end of the job. For larger
outputs or when the encoder also resizes, the Wasm encoder caches complete
bands of predictor residuals up to 2.25 MiB. Replay reads this prefix
directly and resumes Lanczos at the first uncached row, using the original
scanline at the seam for prediction. Runs continue across the boundary.
A small image can fit entirely in the prefix. Large images still pay for
a second Lanczos pass over the suffix. The encoder also retains scanline
buffers, run state, reusable Huffman trees and a 128 KiB output chunk. The public RgbaImage methods still preserve source
pixels and return independent files.

The on-page path also handles outputs over 12 MP and
extreme thumbnail ratios where six source rows per output scale would exceed
8 MiB. It reads consecutive strips into a reusable buffer of up to 2 MiB or
one full scanline. The browser still holds the editable and work canvases.
Parallel jobs use extra WASM instances and a bounded group of bands.
The generic on-page fallback for extreme sizes still uses a full output frame. Temporary canvases are reset after use.

See the [large export benchmark](../Dnet.Image/README.md#large-editor-exports)
for the scope of the timing and WASM capacity measurements.

## Redistribution

The editor integration uses the commercial terms in LICENSE.txt. The embedded processor
includes the Apache-2.0 Dnet.Image port of Photon and third-party components. Keep
`notices/Dnet.Image/` with the package and the corresponding published files under
`_content/Dnet.NetWasm.ImageEditor/notices/Dnet.Image/` with the worker.
This software is based in part on the work of the Independent JPEG Group.

## Upgrading

Publish to an empty directory so files from an earlier deployment do not remain on the server.
To compare with the original engine, explicitly register `services.AddDnetImageEditor(ImageEditorEngine.Photon)`
and serve the Photon 0.3.3 files `photon_rs.js`, `photon_rs_bg.wasm` and their licence under
`_content/Dnet.NetWasm.ImageEditor/photon/` relative to the app base. The original engine requires
those files for reduced exports. The repository keeps the pinned reference and notices in
`tools/e2e/image/reference/` for tests.
