# ADR-0019. Dnet.Photon as the default editor engine

Accepted on 2026-12-11. Updates the Photon distribution decision in [ADR-0014](ADR-0014-image-editor-browser-package-and-photon.md).

## Decision

Keep the browser package and the Canvas editing model. Both `AddDnetImageEditor()` and `new ImageEditorBrowser()`
use Dnet.Photon in the app's NetWasm instance. Size-limited exports pass the selected region to the C#
Lanczos3 resampler and PNG, JPEG or WebP encoder. Unchanged images keep their bytes. Native-size edits use Canvas.

The [workflow and startup measurements](../performance.md#default-image-editor-size-and-startup-2026-12-11)
cover pixel and file parity, the size of the application and the first visit to the editor. The original engine
required a second download on the first image even if the user cancelled.

## Deployment and compatibility

The editor depends on the Dnet.Photon package. Only the test harness and standalone Photon Lab comparison publish the original 0.3.3 assets.
Their licence, attribution and checksums remain with the reference tests. The C# port retains its own notices.
Use a fresh publish directory when upgrading. Existing explicit `ImageEditorEngine.Photon` callers must
[host the files themselves](../compatibility.md#dnetimageeditor-imageeditorcontent-imageeditortooltiptext).
The default registration performs no preload and never falls back to the original module.

## Removing the compatibility path

At the next breaking API change, move the reference loader and `encodePhoton` from the browser module into the
benchmark host. Remove the Showcase engine switch, original engine branch and the `PreloadPhotonWasm` hook from
the browser interface, interop, component and fakes together. Keep the cross-engine fixture comparisons and
the deployment checks that reject original assets in the package and in a consumer publish.
