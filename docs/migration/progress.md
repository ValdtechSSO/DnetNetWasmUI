# Progress

Newest first. Every claim links to evidence produced in the same session; nothing is marked done
because it compiles.

## 2026-12-06 (later) — Phase 3 completed: the rest of the basic batch

Ported, each with unit tests, a showcase page that mirrors the Blazor sample, browser tests and
computed-style parity in four themes: `DnetChip`/`DnetChipList`, `DnetSpoiler`, `DnetTimeline`/
`DnetTimelineItem`, `DnetExpansionPanel`/`DnetExpansionPanelItem`, `DnetTabGroup`/`DnetTab`,
`DnetPillTabs<TValue>`, `DnetInputCheckbox`, `DnetInputRadioGroup<TValue>`/`DnetInputRadioButton<TValue>`
and `DnetSlider`. With the first five, all 14 families of Phase 3 are `implemented-unverified` (Firefox
and Linux pixel goldens pending, B-04/B-06).

Runs:

- Unit tests: **109/109** (40 new).
- Browser tests (`DNET_NETWASM_SMOKE_BROWSERS=chromium,webkit`, Blazor sample at `127.0.0.1:5101`):
  **109/109** in 3 min 5 s — 28 route smoke tests (14 routes × 2 engines), 56 parity comparisons
  (14 pages × light/dark/liquid-glass/liquid-glass-dark, 59 component selectors), component
  interactions (8 new tests: chips, spoiler, timeline, expansion, tabs, pill tabs, checkbox/radio, slider).
- `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings. Styles: 73 vendored files unchanged, lint 0
  violations, bundle unchanged and byte-identical. Generator check current. `tools/check-package.sh` ok.

Decisions and findings:

- Spoiler and PillTabs reuse Dnet.Blazor's light-DOM custom elements unchanged, loaded by
  `assets/dnet.mjs` as `dnet-blazor.js` does for Blazor apps (ADR-0006); library JS modules are only
  bundled when a `[JSImport]` uses them (B-09).
- Verified in the running Blazor sample and fixed deliberately: single-open expansion panels cannot
  reopen the last panel (B-07); Tabs/Chips render empty ARIA booleans (ADR-0007, B-08).
- `DnetTab.HeaderTemplate` is a factory instead of a component `Type` (no reflection).
- Event names follow Dnet.Blazor (`ValueChanged`, `ExpandedChanged`); `DnetSlideToggle.OnValueChange`
  was renamed accordingly before any release.
- The parity test now gives the showcase's content area the Blazor sample's content width (the sample
  has a navigation column), keeping the viewport — and so the media queries — identical.

## 2026-12-06 — Phases 0–2 and first part of batch 3 (preview 0.1.0-preview.1, local only)

### Phase 0 — inventory and baseline (done)

- Source pinned: DnetBlazor `5f06e78` (6.2.1). Work branch `migration/netwasm-ui` in the approved target
  repository; the DnetBlazor checkout was only read, and builds ran in a separate clone.
- `docs/migration/component-matrix.md` and `dependency-scan.md` are generated from source by
  `tools/inventory/build-matrix.mjs` (39 families, parameters via DnetBlazor's own extractor, tokens,
  JS, reflection/expression/forms/resx/cascading/render-tree matches, samples, upstream tests).
- Baseline (`baseline/README.md`): CSS lint 0 violations, contrast pass, bundle reproducible, Release
  build ok, unit tests 284/284, browser tests 184/234 — the 50 failures are all macOS visual goldens
  (stale darwin set; the official goldens are Linux), every functional browser test passed.

### Phase 1 — toolchain spike (gate passed, except Firefox in this sandbox)

Spike from `NwUi.Templates::0.19.0` (`netwasm-ui`, `netwasm-ui-lib`), Release publish, static server,
Chromium:

| Experiment | Result |
|---|---|
| Button + signal | updates in place |
| Controlled input | user typing raises the callback; a programmatic write updates the DOM without raising it |
| Keyed list (generic `TypedList<TItem>` with `Slot<T>`) | reverse moves the same DOM nodes |
| Interop measurement (`GetRect`) | exact (123×45) |
| Overlay: `Portal("body")` in a `When` branch | rendered at the end of body, removed with the branch; focus in on open, Escape closes and restores focus to the trigger, outside click closes |
| JSON source generation | round-trips |
| `CultureInfo("es-ES")` | **throws** (invariant mode) → ADR-0003 |
| Embedded resources | **none deployed** → ADR-0003 |
| Console errors | none |

Real repository: `dotnet publish samples/Dnet.NetWasm.Showcase -c Release` (AOT, `wasm-opt -Oz`), zero
warnings with `TreatWarningsAsErrors`. Local packages `Dnet.NetWasm` and `Dnet.NetWasm.Themes` packed and
consumed by `samples/Dnet.NetWasm.Minimal` through a package source (no project reference): the
stylesheet is linked and served automatically, the button works in the browser, no console errors
(`tools/check-package.sh`).

### Phase 2 — styles, themes, localization (done for what batch 3 needs)

- Stylesheets, token layers, themes, token linter and contrast gate vendored with provenance
  (`styles.upstream.json`, 62 files). `npm run build:css` output is **byte-identical** to
  `dnet-blazor-styles.css` (`cmp`, SHA-256 `46d60d9b…`). `npm run lint:css`: 0 violations;
  `npm run check:contrast`: pass. Webpack's warnings (autoprefixer `color-adjust`, size limit) are the same
  ones the Blazor build prints.
- Themes as an opt-in package; switching via `data-dnet-theme` verified in the browser.
- Localization: generated catalog (141 keys, es/en complete) and 15 cultures; `DnetCulture` formatting
  equals desktop .NET for every culture × 4 dates × 15 date formats and 9 numbers × 3 number formats
  (unit tests; they caught and fixed Indian digit grouping and .NET's genitive-month rule).
- Reactive language change verified in the browser: texts change in place, component state kept.

### Phase 3 — batch 1 (5 of 14 families implemented; gate not closed)

| Component | Unit tests | Showcase page | Browser tests (AOT publish) | Blazor parity (computed styles) | Status |
|---|---|---|---|---|---|
| DnetButton | 8 | `/Buttons` | heights for 3 sizes × 3 shapes × 3 themes, variants differ, hover changes the fill, clicks count once, disabled ignores clicks, disable switch | 4 themes, 0 differences | `implemented-unverified` |
| DnetBadge | 12 | `/Badge` | counter and description, zero shown as "0", hidden, overlap, language change in place keeping state, logical positions in LTR/RTL | 4 themes, 0 differences | `implemented-unverified` |
| DnetSkeleton | 3 | `/Skeleton` | covered content inert (cannot take focus) and kept, typed value and counter survive toggling, circle ignores width, static placeholders | 4 themes, 0 differences | `implemented-unverified` |
| DnetSpinner | 4 | `/Spinner` | debounce, fixed mask, single and coordinated requests share one spinner, leaving mid-operation releases it | 4 themes, 0 differences | `implemented-unverified` |
| DnetSlideToggle | 5 | `/SlideToggle` | label click and Space toggle, aria-checked, disabled ignores clicks | 4 themes, 0 differences | `implemented-unverified` |

Final runs (2026-12-06):

- `npm run check:upstream-css` ok (62 files) · `lint:css` 0 violations · `check:contrast` pass ·
  `build:css` unchanged and byte-identical to `dnet-blazor-styles.css`.
- Localization generator `--check`: current. `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings,
  0 errors (`TreatWarningsAsErrors` on library, samples and tests).
- Unit tests: **69/69 passed**.
- Browser tests, `DNET_NETWASM_SMOKE_BROWSERS=chromium,webkit`, Blazor sample at `127.0.0.1:5101`:
  **47/47 passed** in 1 min 14 s (TRX in `artifacts/e2e`, not committed): 10 route smoke tests
  (Chromium + WebKit × 5 routes: no console errors, no failed requests, no Blazor on the page), deep
  link + reload + client navigation, 50 route round trips leave the DOM node count unchanged, 16
  component tests, 20 parity comparisons (5 pages × light/dark/liquid-glass/liquid-glass-dark; 11
  component selectors × 17 computed properties, plus widths of intrinsically sized parts).
- Package: `tools/check-package.sh` ok; the minimal consumer works in the browser (2 clicks → "2",
  Dnet fill applied, no console errors).

Why `implemented-unverified` and not `verified`: Firefox was not run (it cannot start inside the agent's
macOS sandbox, B-06) and no pixel comparison against the official Linux goldens has run (B-04). Both
run in `.github/workflows/build-test.yml`, which has not been executed (nothing was pushed).

Debugging notes from the runs, so they are not repeated: the Python static server needs a larger
listen backlog (the page preloads ~15 modules at once); parallel browsers starve the Wasm start-up, so
the E2E collection runs serially; the Blazor sample applies light as `data-dnet-theme=""`; measure
only after `document.fonts.ready` (Roboto loads from Google Fonts).

### Not started (as of this entry)

Phase 3 remainder — done in the later entry above. Phases 4–9 remain.
