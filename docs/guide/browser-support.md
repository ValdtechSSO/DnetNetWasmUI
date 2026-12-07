# Browsers, deployment and limitations

## Browsers

NetWasm needs WebAssembly exception handling (`exnref`) and SIMD: Chromium 137, Firefox 131 or Safari 18.4 and later. Dnet.NetWasm's
tests run the AOT publish in Chromium and WebKit. The CI workflow adds Firefox, which cannot start in the agent's sandbox
(B-06); that workflow has not run yet.

## Deployment

Publish with `dotnet publish -c Release` and serve the `publish` folder: `index.html`, `app.mjs`, the `browser/` folder and
`_content/`. The host needs the right MIME types (`.mjs` as JavaScript, `.wasm` as `application/wasm`) and should answer
extension-less paths with `index.html` so that deep links work. Compress with Brotli or gzip: the sizes in
[performance.md](../migration/performance.md) are Brotli.

## Content Security Policy

This policy works with every component, the image editor and Photon included (browser tests `SecurityTests` on the showcase and
`ExternalConsumerTests` on the guides' examples):

```
default-src 'self';
script-src 'self' 'wasm-unsafe-eval' blob:;
style-src 'self' 'unsafe-inline';
img-src 'self' data: blob:;
object-src 'none';
base-uri 'self';
frame-ancestors 'none';
require-trusted-types-for 'script';
trusted-types nwui
```

It is NetWasm.UI's strict policy with an `img-src`:

- `data:` in `img-src`: the stylesheet, Dnet.Blazor's unchanged, draws its icons as `data:` SVG images.
- `blob:` in `img-src`: the image editor decodes a picture through a `blob:` image when `createImageBitmap` cannot.
- `'unsafe-inline'` in `style-src`: components set inline `style` attributes for geometry and per-instance tokens.
- `'wasm-unsafe-eval'` compiles NetWasm's WebAssembly and Photon's; it does not allow JavaScript `eval`.

## Known limitations

| | |
|---|---|
| B-13 | Select and Autocomplete lists render every row (no scroll position API for virtualization). |
| B-14 | Generic Dnet components cannot be used from an app's `.nwui` templates: write them in C#. |
| B-15 | `DnetInputBase<TValue>` is not a public base class: compose a Dnet input instead of subclassing. |
| B-17 | Spanish 12-hour times use a narrow no-break space where Blazor WebAssembly uses a no-break space. |
| B-18 | Dates are UTC unless the app ships time zone data. |
| — | `DnetFloatingDoubleList` is not ported yet. |

All of them, with repros and alternatives: [blockers.md](../migration/blockers.md). Differences from Dnet.Blazor's API:
[compatibility.md](../migration/compatibility.md).
