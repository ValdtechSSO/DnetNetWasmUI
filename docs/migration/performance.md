# Performance and size

## Method

- Release publish (`dotnet publish -c Release`: NetWasm AOT, `wasm-opt -Oz`, NetWasm GC), measured with
  `node tools/size-report.mjs <publish dir>`: raw, gzip -9 and Brotli q11 per file, `.d.mts` and
  `.type-symbols` excluded (not downloaded; `NetWasmTypeNames=false`). Same machine and toolchain as
  environment.md.
- These are first measurements to set budgets from, not targets met. Start-up, interaction latency and
  memory need the repeated-run protocol of the plan (≥ 20 runs, median and p95) and are **not measured
  yet** (see "Pending").

## Download size (2026-12-06, NwUi 0.19.0, NetWasm.Sdk 0.16.0)

| Scenario | `.wasm` Brotli | Dnet CSS Brotli | Total Brotli | Total raw |
|---|---:|---:|---:|---:|
| Phase 1 spike (template app + JSON source generation + interop experiments, no Dnet) | — | — | 293.4 KiB | 1233.0 KiB |
| `samples/Dnet.NetWasm.Minimal` — one `DnetButton` from the **package**, `AddDnet()` | 58.7 KiB | 42.9 KiB | **156.0 KiB** | 834.5 KiB |
| `samples/Dnet.NetWasm.Showcase` — 5 pages, sample catalog (1555 keys × 2), Bootstrap, 6 themes | 224.7 KiB | 42.9 + 21.9 (themes) KiB | 370.1 KiB | 2244.0 KiB |
| `samples/Dnet.NetWasm.Minimal` after the whole Phase 3 batch (still one Button) | 58.7 KiB | 42.9 KiB | 158.6 KiB¹ | 843.9 KiB |
| `samples/Dnet.NetWasm.Showcase` — 14 pages | 312.5 KiB | 42.9 + 21.9 KiB | 464.3 KiB | 2786.8 KiB |

¹ The extra 2.6 KiB are `dnet.mjs` and the two custom-element scripts, served but only downloaded by
apps that link `dnet.mjs`. The Minimal wasm did not grow: AOT keeps only reachable code, so components an
app does not use cost nothing.

Observations:

- The Dnet stylesheet (343 KiB raw, 42.9 KiB Brotli) is the same bundle Dnet.Blazor ships; it is loaded
  whole whatever components an app uses, as in Dnet.Blazor. Splitting it per component is possible later
  (the sources are per component) but would change how consumers link styles; not done.
- The NetWasm runtime modules (`netwasm.runtime.*.mjs`, ~45 KiB Brotli) are a fixed cost of every app.
- Themes cost nothing unless the app references `Dnet.NetWasm.Themes`.
- Most of the showcase's wasm is the demo's own copy (the sample catalog and its reverse lookup), not the
  library.

## Proposed budgets (to be approved)

Alert thresholds from plan §8.3, applied per scenario against the numbers above: investigate a Brotli
increase of more than 5 % or 10 KiB, whichever comes first.

| Scenario | Budget (Brotli total) |
|---|---:|
| Minimal (Button only) | 165 KiB |
| Showcase | grows with each ported page; track per page added |

## Pending

- Start-up (FCP, app ready) cold/warm, local network and mobile profile, ≥ 20 runs.
- Granular updates: node/listener counts per interaction (the route-cycling test already checks that 50
  round trips leave the DOM node count unchanged).
- Interaction latency medians/p95 and comparison with the same scenarios on Blazor WebAssembly
  (interpreted and AOT).
- Memory: 100 mount/unmount cycles after GC (Phase 4 gate for overlays).
