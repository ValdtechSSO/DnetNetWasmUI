# Photon Lab

Standalone side-by-side comparison of the original Photon 0.3.3 Rust WASM and [Dnet.Photon](../../src/Dnet.Photon/README.md)
compiled with NetWasm AOT. The interface opens in Spanish with a local sample. Choose EN to switch languages without discarding the image or history. Drop a PNG, JPEG or WebP to run on
your own pixels. Files stay in the browser. The lab accepts images up to 32 MiB, 12 megapixels and 16,384 px per side.

## Run locally

```sh
dotnet publish samples/Dnet.NetWasm.PhotonLab -c Release
python3 tools/e2e/serve_static.py samples/Dnet.NetWasm.PhotonLab/bin/Release/net10.0-netwasm/publish 8768
```

Open [Photon Lab](http://127.0.0.1:8768/). Dockerfile.showcase also serves this independent publish under
`/netwasm/photon-lab/`. Only this lab and the reference benchmarks need the [pinned module and notices](../../tools/e2e/photon/reference/THIRD-PARTY-NOTICES.md).
The editor and the main Showcase keep their C# default.

## Review a comparison

- [Spanish interface](http://127.0.0.1:8768/?lang=es) and [English interface](http://127.0.0.1:8768/?lang=en)
- [Spanish methodology](http://127.0.0.1:8768/?lang=es#method) and [English methodology](http://127.0.0.1:8768/?lang=en#method)
- [Measurement protocol and reproducible capture](METHODOLOGY.md)
- [Browser results and limitations](RESULTS.md)

**Compare** runs the selected operation. **Run all 148 functions** uses one default configuration per exported function. The lab checks the names against the original module and the C# exports at startup. The five sampling filters and 22 presets are parameter choices. PNG, JPEG and WebP encoders are additional methods and can be compared individually.

**Side by side** shows both outputs. **Slider** reveals them underneath a movable divider. **Differences** displays the largest absolute channel difference per pixel in magenta, amplified eight times. The preview retains the first failing pair or the last measured output. Encoded files are checked before decoding them for display. Downloads contain the encoded file or a PNG of the canvas.

The two timing modes share a single classification rule across the result cards, history, suite summary and CSV. Switch metrics without rerunning. The table keeps excluded timings visible. The CSV uses English headers and operation labels in both languages and includes individual block times, call counts and verification counts by round. Clearing history before a run gives one self-contained export.

## Tests

Run `samples/Dnet.NetWasm.PhotonLab/test.sh` with the Playwright browsers installed. The tests cover the scoring rules, AOT builds under the deployment CSP, the two locales, all export names, transparent pixels, additional encoders, per-round validation and output downloads. A fault injection test uses a separate browser context to verify that an early mismatch cannot disappear.

## Sample asset

[Dolomitas.jpg](wwwroot/dolomitas.jpg) was created for this sample with the built-in image generation tool.
The generation prompt was

> A single photorealistic landscape photograph, wide horizontal 16:9 composition, full bleed. Morning in the Italian Dolomites. A majestic rugged jagged pale limestone massif in glowing peach-orange alpenglow dominates the upper center, with dramatic shadow detail, a thin scattering of pale peach wispy clouds in clear light blue sky. Dense layered pine forests, warm yellow larches and rich dark green spruce along both banks. A tranquil deep luminous turquoise alpine lake fills the lower half, mirroring the summit and the golden light. A single vivid vermilion red wood canoe seen from the side at a slight diagonal, empty and floating in the lower right third with its reflection and gentle ripples, about one fifth the image width. Clean photographic realism with fine textures for an image-processing test chart, punchy natural colors, crisp clear light, spectacular depth. No people, no graphics, no border, no text, no watermark, no frame.
