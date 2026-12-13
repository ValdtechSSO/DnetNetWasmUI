# ADR-0019. Dnet.Image as the default editor engine

Accepted on 2026-12-11. Updates the Photon distribution decision in [ADR-0014](ADR-0014-image-editor-browser-package-and-photon.md).

## Decision

Keep the browser package and the Canvas editing model. Both `AddDnetImageEditor()` and `new ImageEditorBrowser()`
use Dnet.Image in a separately published NetWasm module. Size-limited exports pass the selected region to the C#
Lanczos3 resampler and PNG, JPEG or WebP encoder. Unchanged images keep their bytes. Native-size edits use Canvas.

The [workflow and startup measurements](../performance.md#default-image-editor-size-and-startup-2026-12-11)
cover pixel and file parity, the size of the application and the first visit to the editor. The original engine
required a second download on the first image even if the user cancelled.

## On-demand processing, 2026-12-13

The editor ships an AOT build of the C# resampler, encoders and photo adjustments. Presets and reduced exports load it in dedicated workers on demand. One worker applies a preset to the complete RGBA8 image. Larger reductions can use multiple workers. Each worker receives transferable
RGBA bands with the filter support needed at both ends. Browsers without worker support load the same module on the page. The main application no longer needs to link the processing kernels. The [package guide](../../../src/Dnet.NetWasm.ImageEditor/README.md#large-selections)
documents memory limits, deployment and worker lifetime.

## Deployment and compatibility

The editor bundles the compiled processor. Applications calling Dnet.Image APIs directly should declare the dependency explicitly. Only the test harness and standalone DnetImageLab comparison publish the original 0.3.3 assets.
Their licence, attribution and checksums remain with the reference tests. The C# port retains its own notices.
Use a fresh publish directory when upgrading. Existing explicit `ImageEditorEngine.Photon` callers must
[host the files themselves](../compatibility.md#dnetimageeditor-imageeditorcontent-imageeditortooltiptext).
Opening an image performs no processor preload. The first flip, rotation or crop that requires reduction can start one worker. The editor never falls back to the original module. The SDK bundles the processor JavaScript at publish time. The deployment manifest, adapter, metadata and Wasm remain separate.

## Removing the compatibility path

At the next breaking API change, move the reference loader and `encodePhoton` from the browser module into the
benchmark host. Remove the Showcase engine switch, original engine branch and the `PreloadPhotonWasm` hook from
the browser interface, interop, component and fakes together. Keep the cross-engine fixture comparisons and
the deployment checks that reject original assets in the package and in a consumer publish.
