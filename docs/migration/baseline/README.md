# Phase 0 baseline: Dnet.Blazor 6.2.1

Run on 2026-12-06 in a **separate clone** of the DnetBlazor checkout (`5f06e78`), so the owner's working
tree was not touched. Commands from DnetBlazor's README and `AGENTS.md`; raw step timings in `summary.txt`.

| Step | Result |
|---|---|
| `npm ci --ignore-scripts` | ok |
| `npm run lint:css` | ok — `CSS token audit: 0 violation(s), 0 new` |
| `npm run check:contrast` | ok — gate passes |
| `npm run buildDnetBlazor` | ok — no tracked file changed (the committed bundle is reproducible) |
| `dotnet restore` / `dotnet build -c Release` | ok |
| `install-playwright.sh chromium` | ok |
| `run-with-sample.sh` (all tests, sample on `127.0.0.1:5101`) | **unit 284/284 passed; browser 184/234 passed, 50 failed** |

## The 50 browser failures are pre-existing and environmental

All 50 are visual-golden checks; every functional browser test passed.

- 49 × `VisualBaselineTests.Visual_baseline` and 1 × `VisualGoldenIntegrityTests` fail on macOS.
  The official goldens are the Linux ones captured on the CI runner (`goldens/linux`, last updated
  `fb2e422`, 2026-11-14). The `goldens/darwin` set is stale (last updated `b9f2e0f`, 2026-08-30) and
  one file is missing (`tooltip-default-mobile.png`): sizes such as `tabs/default/desktop` changed from
  600×69 to 1022×327 since then. `visual-failures-darwin.txt` lists every message.
- They say nothing about the port and are not used as its reference. No golden was modified.

Consequence for parity claims: the Linux goldens can only be compared on the CI runner's Linux image.
Until that runs, this port measures parity against the **live Blazor sample** (computed styles of every
component, same browser, theme and viewport; `BlazorParityTests`), which is stricter than pixels for
cascade errors and independent of fonts and antialiasing. Pixel comparison against the Linux goldens is
pending (blockers.md, B-04).

## Reference facts

- `src/Dnet.Blazor/wwwroot/dnet-blazor-styles.css` SHA-256
  `46d60d9b7d7b87fcd8f73d040443daf2cc8cb601d38bfb97804fc2aa4a23c7dd` (351 598 bytes). The NetWasm build
  produces the same bytes (progress.md).
- The Blazor sample opens in the Liquid Glass theme and Spanish, honours `?theme=` and `?lang=`, and
  loads Roboto and Bootstrap 4.3.1 as its page base.
