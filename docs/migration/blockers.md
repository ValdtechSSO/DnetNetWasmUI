# Blockers and risks

Each entry: reproduction, impact, alternative, owner, status. None blocks the first batch.

## Blockers

### B-01 — NetWasm has no named cultures (globalization-invariant only)

- **Repro:** `CultureInfo.GetCultureInfo("es-ES")` in a NetWasm 0.16 page app throws
  `CultureNotFoundException: Only the invariant culture is supported in globalization-invariant mode`
  (Phase 1 spike, `scratchpad/spike/SpikeApp/Spike.cs`, Chromium).
- **Impact:** every culture-aware format in Dnet.Blazor (badges, sliders, date and time pickers, grid
  filters).
- **Alternative (in place):** generated culture tables and `DnetCulture` formatting (ADR-0003), tested
  against desktop .NET.
- **Owner:** upstream NetWasm (roadmap: "selected-culture and full-data modes"). **Status:** worked around.

### B-02 — No embedded resources in NetWasm apps

- **Repro:** `typeof(X).Assembly.GetManifestResourceNames()` returns 0 entries in the published app.
- **Impact:** `ResourceManager`/`IStringLocalizer` catalogs.
- **Alternative (in place):** generated static catalog. **Owner:** upstream. **Status:** worked around.

### B-03 — Component attributes cannot be split or inspected

- **Repro:** `Component.Attributes` is `Content[]`; `Attr.Name` and `Content.Inner` are internal, so a
  component cannot apply only `class`/`style` to one element and the rest to another.
- **Impact:** SlideToggle, Checkbox and RadioButton mirror class/style to their host in Dnet.Blazor.
- **Alternative (in place):** `HostClass`/`HostStyle` props (ADR-0005).
- **Proposal upstream:** a public `Html.Splat(attributes, filter)` or read-only attribute names.
- **Owner:** NetWasm.UI. **Status:** open, non-blocking.

### B-04 — Pixel comparison against the official Linux goldens not run yet

- **Repro:** Dnet.Blazor's official goldens are captured on `ubuntu-24.04` CI; this machine is macOS, where
  even Dnet.Blazor fails 49 golden checks against its own stale darwin set (baseline/README.md).
- **Impact:** visual parity is currently proven by computed-style equality with the live Blazor sample
  (`BlazorParityTests`), not by pixels.
- **Alternative:** run `run.sh --with-blazor` on the Linux CI image and add a screenshot diff of both apps
  in the same run (same fonts, same renderer). **Owner:** this port. **Status:** open.

### B-05 — `DnetButton.InitialFocus` does not focus (upstream behaviour)

- Dnet.Blazor 6.2.1 documents focus-on-render but only adds a class. The port matches the behaviour.
  Fixing it belongs in DnetBlazor first. **Owner:** DnetBlazor maintainers. **Status:** reported here.

### B-06 — Firefox could not be launched in the sandboxed agent session

- **Repro:** Playwright Firefox 1532 exits with `sandbox_extension_issue_file_to_process failed …
  plugin-container.app: Operation not permitted` inside the agent's macOS sandbox; Chromium and WebKit run.
- **Impact:** the Firefox smoke run of this preview is not recorded. CI (`.github/workflows/build-test.yml`)
  runs all three browsers.
- **Next step:** run `tests/Dnet.NetWasm.BrowserTests/run.sh` outside the sandbox or in CI.
  **Status:** open (environment).

### B-07 — Single-open expansion panels cannot reopen the last panel (upstream bug, fixed in the port)

- **Repro (Dnet.Blazor 6.2.1 sample, `/Expansion`, "Account preferences"):** open Profile, close it, open
  it again → it stays closed (`aria-expanded` false) until another panel is opened. Cause:
  `CloseLastOpenedPanel` collapses `lastOpenedPanel` even when it is the panel that was just reopened.
- **Port:** skips that collapse when the last opened panel is the same item, so the panel reopens.
  Covered by `ExpansionPanelTests` and `Batch3Tests.Expansion_expands_all_and_single_mode_reopens`.
- **Owner:** DnetBlazor maintainers (fix upstream). **Status:** deliberate deviation, documented.

### B-08 — Empty ARIA boolean attributes in Tabs and Chips (upstream, fixed in the port)

- Dnet.Blazor renders `aria-selected=""` / `aria-disabled=""` (ADR-0007). The port writes `true`/`false`.
  **Owner:** DnetBlazor maintainers. **Status:** deliberate deviation, documented.

### B-09 — Library JavaScript modules are only bundled when a `[JSImport]` uses them

- **Repro:** `<NwUiAsset Include="x.js" Module="dnet.spoiler" />` in a `netstandard2.1` library with no
  `[JSImport]` referencing `dnet.spoiler`: the module is absent from the published app (NetWasm.Sdk 0.16).
- **Impact:** renderer-independent behaviour scripts (custom elements) cannot ride along automatically.
- **Alternative (in place):** a served entry script the app links (ADR-0006), like `dnet-blazor.js`.
- **Proposal upstream:** a side-effect module asset kind, or `NwUi.Browser` linking `.mjs` assets like it
  links stylesheets. **Owner:** NetWasm.UI / NetWasm. **Status:** open, non-blocking.

## Risks

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| NwUi 0.x minor releases change public API | high | medium | Exact pins, library range `[0.19.0, 0.20.0)`, upgrades in their own change with the full validation. |
| NetWasm Community License does not fit the owner's organisation size | unknown | high | Owner confirms before production (environment.md). |
| Overlay positioning needs browser APIs the framework lacks (scroll parents, scroll lock) | medium | high | ADR-0004: small `[JSImport]` module in a `net10.0-netwasm` browser project, kept out of apps without overlays. |
| Forms: DataAnnotations rely on reflection | high | high | Explicit validators and accessors over NwUi `Form`/`Field<T>` (Phase 5). |
| Grid: reflection-generated columns, expression trees, dynamic filters | high | high | Typed column descriptors with accessors; optional source generator (Phase 7). |
| ImageEditor: Photon WASM + RxJS beside NetWasm | medium | medium | Lazy-loaded optional assets, separate measurement (Phase 8). |
| Culture data drifts with the build machine's ICU | low | low | Generated files are committed; regenerating shows the diff. |
| Showcase sample catalog adds ~100 KiB to the demo's wasm | certain | low | Demo only; the package cost is measured with `samples/Dnet.NetWasm.Minimal`. |
