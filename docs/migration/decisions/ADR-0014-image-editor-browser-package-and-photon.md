# ADR-0014: The image editor's browser side is a separate `[JSImport]` package that ships Photon

- **Status:** accepted (2026-12-07). [ADR-0019](ADR-0019-managed-image-editor.md) supersedes the original Photon packaging and loading decision.

## Context

Dnet.Blazor's image editor (`DnetImageEditor`, `ImageEditorContent`) keeps the pixels on a `<canvas>` and the crop geometry
in the DOM. Its browser module, `dnet-image-editor.js` (1094 lines), decodes the image, draws the crop chrome's geometry
during pointer gestures, rotates, flips, crops and encodes. It reports gestures to .NET through a `DotNetObjectReference`.
The image comes in as a `DotNetStreamReference` and the result goes out as a Blob wrapped in an `IJSStreamReference`, so
nothing crosses as base64. `photon-init.js` lazily imports Photon (`@silvia-odwyer/photon` 0.3.3, Apache-2.0, a 1.8 MB
Rust/WebAssembly image library) from the app root. Photon is only used to resample an export when `MaxOutputDimension`
caps it, and the editor preloads it in the background once a picture is open. Dnet.Blazor serves Photon from its package's
`wwwroot`, so every Dnet.Blazor app publishes it (twice: `photon_rs_bg.wasm` and the identical `3802306e7b58a11862fb.wasm`).
`rxjs.min.js` is loaded by the Blazor sample but the editor does not use it.

Two things do not fit the patterns of the earlier families:

- The image must cross between .NET and the browser twice, as bytes. Custom elements (ADR-0006, ADR-0012, ADR-0013) only
  carry strings, which would mean base64. NetWasm's `[JSImport]` marshals `ArraySegment<byte>` as a memory view (read
  in place) and `Uint8Array` as `byte[]`. `[JSImport]` needs a `net10.0-netwasm` library. The component library targets
  `netstandard2.1;net10.0` so that tests and prerendering can use it (ADR-0011).
- Photon is 506 KiB Brotli. The size report and every app's publish would carry it if the main package served it:
  `samples/Dnet.NetWasm.Minimal` (one Button) would triple, against its 170 KiB budget.

## Decision

- **Components in `Dnet.NetWasm`.** `DnetImageEditor`, `ImageEditorContent`, `ImageEditorTooltipText`, their models,
  `IStyleService`/`StyleService`, `IImageEditorService`/`ImageEditorService` and `DnetImageEditorInterop` live with the other
  components, build for both targets and are unit-tested with NwUi.Testing. They render Dnet.Blazor's markup.
- **A browser interface.** `IImageEditorBrowser` is the counterpart of `window.dnetimageeditor`: every call names the
  editor, and passes elements (`Element`), numbers, `ArraySegment<byte>` in and `byte[]` out. `DnetImageEditorInterop` keeps
  Dnet.Blazor's per-editor API over it. It forwards the gesture notifications to the component and disposes the
  subscription and the browser state with the dialog.
- **A `net10.0-netwasm` package, `Dnet.NetWasm.ImageEditor`.** It implements `IImageEditorBrowser` with `[JSImport]`
  (`ImageEditorBrowser`, registered by `services.AddDnetImageEditor()`). Elements reach JavaScript through
  `BrowserDom.GetHandle`, which also flushes pending DOM updates. Results cross as number arrays (selection, view) and
  plain arrays (source data, export result) mapped by position, with no reflection. Gestures arrive through one
  `JSSubscription` per editor. Its `dnet-image-editor.mjs` is generated from Dnet.Blazor's script: the editor functions are
  unchanged except for the interop. The bytes arrive as an `IMemoryView`, copied once before the first `await`; the result
  leaves as a `Uint8Array`; notifications go to the subscribed callback; and Photon is imported from this package's served
  files. Being referenced by `[JSImport]`, the module is bundled into the app (B-09 does not apply).
- **Photon vendored unchanged, served only, loaded lazily.** `photon/photon_rs.js`, `photon_rs_bg.wasm` and `LICENSE.md`
  are the npm package's files (0.3.3, integrity `sha512-8BhUjEch4slwRe8uXnaA4vcA5uiiOTT90UMsxulOj2gN98X1p0q9Z4Ysk4DkD05uNgbR9XoSqtZ37w+33w4QKQ==`;
  SHA-256 `d51ba7a7…0c157` for the script, `06e9f6b2…fdd04` for the wasm, `c984c291…27a7` for the licence), not
  Dnet.Blazor's webpack-minified copy. They are served at `_content/Dnet.NetWasm.ImageEditor/photon/`. The module
  imports them on first use, which is the editor's background preload once a picture is open, as in Dnet.Blazor. Photon
  runs in its own WebAssembly instance and memory. The CSP it needs (`'wasm-unsafe-eval'`) is the one NetWasm already needs.
- **No RxJS and no Web Worker.** The editor never used RxJS. Its operations are single canvas copies on the main thread, as
  in Dnet.Blazor, so a worker would add a second copy of the pixels without a measured benefit.
- Without the package, `ImageEditorContent` shows its initialization error (`ImageEditor.InitializationError`) and logs
  which registration is missing.

## Consequences

- An app that does not use the editor publishes and downloads none of it. `samples/Dnet.NetWasm.Minimal` is unchanged
  (wasm 64.0 KiB, total 169.5 KiB). The showcase publishes Photon (524.1 KiB Brotli with its script and licence) and
  downloads it only after an editor opens a picture (browser test `Photon_is_downloaded_only_once_an_editor_opens_a_picture`).
- An app that uses the editor references two packages and calls `AddDnetImageEditor()` after `AddDnet()`. This
  deviates from Dnet.Blazor's single package, which ships Photon to every app.
- The component cannot be tested against the real module in NwUi.Testing: unit tests use a recorded `IImageEditorBrowser`,
  and browser tests run the AOT publish, compared step by step with the running Blazor sample.
- `ImageEditorBrowser` is the only `[JSImport]` code in the libraries. A future typed browser API (ADR-0006's
  `Dnet.NetWasm.Browser`) can absorb it.
