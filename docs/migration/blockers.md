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
- **Impact:** Firefox runs only in CI (`.github/workflows/build-test.yml`).
- **CI, 2026-12-07:** run 47886348196 (Linux) passed `ShowcaseSmokeTests` in Firefox, Chromium and WebKit. Every showcase route
  loads from the AOT publish without errors, missing assets or Blazor. The interaction suites run in Chromium, with WebKit where
  they name it; they have not run in Firefox.
- **Status:** resolved for the smoke run. The interaction suites in Firefox remain open; they would need `DNET_NETWASM_BROWSER=firefox`
  in CI.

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

### B-10 — Toast progress bar `@onanimationend` never runs (upstream)

- **Repro (Dnet.Blazor 6.2.1 sample, `/Toast`, "Show toast stack"):** each progress bar is rendered as
  `<span class="dnet-toast__progress-bar" @onanimationend="BeginClosingAsync" @onanimationend:stoppropagation="true">`
  — literal attributes, because Blazor has no built-in `animationend` event and the library registers no
  custom event type. The handler never runs; toasts close on their timer.
- **Port:** keeps the observable behaviour (closes on the timer only) and does not render the literal
  attributes. Covered by `ToastTests.The_progress_bar_animation_end_does_not_close_the_toast_as_in_Dnet_Blazor`.
- **Owner:** DnetBlazor maintainers (register the event or drop the directive). **Status:** documented.

### B-11 — The overlay focus trap lets focus leave a dialog in WebKit (upstream, fixed in the port)

- **Repro (Dnet.Blazor 6.2.1 sample, `/Dialog`, WebKit via Playwright 1.61):** open "Edit profile", press
  Tab from the job-title field → focus moves to `<body>`, outside the modal; the next Tab brings it back.
  `dnet-overlay.js` only intercepts Tab on the last element of its own list (which includes the buttons),
  and WebKit's default tab order skips buttons, so the browser leaves the dialog from the last text field.
  Chromium is not affected.
- **Port:** `<dnet-focus-trap>` keeps the same interception and, when the browser's own move takes focus
  outside the pane, puts it back on the first (Tab) or last (Shift+Tab) element. Covered by
  `OverlayTests.Dialog_traps_focus_blocks_scroll_closes_on_escape_and_restores_focus` in Chromium and WebKit.
- **Owner:** DnetBlazor maintainers (same fix in `activateFocusTrap`). **Status:** deliberate deviation, documented.

### B-12 — A text area without `MaxCharacters` cannot be typed in (upstream, fixed in the port)

- **Repro (Dnet.Blazor 6.2.1 sample, `/InputText`, the address text area):** it renders
  `maxlength="@MaxCharacters"`, which is `maxlength="0"` when the parameter is not set; the browser then
  rejects every keystroke (typing "Calle 1" leaves the value unchanged). With `ImmediateResponse="false"`
  its input handler also cuts the text to 0 characters.
- **Port:** writes `maxlength` and cuts the text only for a positive `MaxCharacters`. Covered by
  `FormTests.A_text_area_without_a_limit_stays_editable` (unit) and the /InputText browser test.
- **Owner:** DnetBlazor maintainers. **Status:** deliberate deviation, documented.

### B-13 — No scroll position API: Select and Autocomplete lists are not virtualized

- **Repro:** Dnet.Blazor renders the options of `DnetSelectPanel` and `DnetAutocompletePanel` with Blazor's
  `Virtualize` (only the rows in view exist; /Autocomplete renders ~14 of 217 contacts). NetWasm.UI 0.19 has
  no way to read or set an element's scroll position (only `ScrollIntoView`), which windowed rendering
  needs.
- **Impact:** the port renders every option. With the sample's 217 contacts the panel opens without visible
  delay, but very large lists cost DOM nodes and opening time. The Grid (Phase 7) has the same need.
- **Alternative:** a renderer-independent custom element (ADR-0006 pattern) that reports the visible range, or an upstream
  scroll API.
  - The grid does this since Phase 7. Its `<dnet-blgrid-behaviors>` element runs Blazor's spacer observers and reports
    them to the grid (ADR-0013).
  - The Select, Autocomplete and List panels still render every row. The same element pattern could virtualize them.
- **Owner:** NetWasm.UI / this port.
- **Resolution:** `DnetVirtualize<TItem>` ports ASP.NET Core 11's `Virtualize<TItem>`. Its `<dnet-virtualize>` element in `dnet.mjs` runs
  the framework's observers and scroll anchoring (ADR-0016). The Select, Autocomplete and List panels render it with Dnet.Blazor's
  arguments. A probe against the running sample found the same rows, spacer heights, `scrollTop` and `scrollHeight` on /Autocomplete
  (14 of 217 rows at opening, after scrolling and at the bottom), and every row on /Select and /List.
- **Status:** resolved on 2026-12-07, for the grid (ADR-0013) and the list panels (ADR-0016).

### B-14 — Generic Dnet components cannot be used from a consuming app's `.nwui` templates

- **Repro:** a consuming app's `.nwui` with `<DnetPillTabs TValue="string" …>` (or `DnetSelect`,
  `DnetAutocomplete`, `DnetInputNumber`, `DnetInputDate`, `DnetInputRadioGroup`/`DnetInputRadioButton`) fails
  with CS0305. The NetWasm.UI 0.19 template generator discovers generic components only in the compilation it
  runs in. Retested with 0.21.0 on 2026-12-12 and with 0.22.0 on 2026-12-18: both `DnetPillTabs` and `DnetSelect` still fail with CS0305.
  Non-generic Dnet components work from consuming templates, with slots, `@bind-Value` and named
  slots (checked with a probe app).
- **Impact:** apps write those components in C# (`new DnetSelect<TItem, TValue> { … }`, as the showcase
  does), or wrap them in a non-generic component of their own.
- **Alternative:** an upstream generator change that reads generic components from referenced assemblies.
  **Owner:** NetWasm.UI. **Status:** open (ADR-0010).

### B-15 — `DnetInputBase<TValue>` is not a public base class in the port

- **Repro:** Dnet.Blazor's inputs, autocomplete and pickers derive from the public abstract
  `Dnet.Blazor.Infrastructure.Forms.DnetInputBase<TValue>`. A NetWasm.UI 0.19 `.nwui` template always derives
  from `NetWasm.UI.Component`, and the generator offers no `@inherits`.
- **Impact:**
  - The shared input behaviour is the internal `DnetInputCore<TValue>`, which each input composes.
  - The inputs keep every public member, so apps that use the inputs see no change.
  - An app cannot subclass `DnetInputBase<TValue>` to write its own input. It can compose a Dnet input
    inside its own component, or bind a native input to a `Field<T>`.
- **Alternative:** `@inherits` support upstream, which would let `DnetInputBase<TValue>` be public again.
  **Owner:** NetWasm.UI. **Status:** open (ADR-0010).

### B-16 — `DateOnly`/`TimeOnly` pickers need a target-framework decision

- **Repro:** Dnet.Blazor's `DnetDatePicker`, `DnetDateRangePicker`, `DnetCalendar` and `DnetTimePicker` take
  and raise `DateOnly`/`TimeOnly` (`Value`, `Min`, `Max`, `IsDateEnabled`, `TimeOptions`…). Those types exist
  from .NET 6. The library targets `netstandard2.1` (ADR-0001, the NwUi tutorial's choice), which lacks them.
  NwUi 0.19 itself ships `netstandard2.1`, `net10.0` and `net10.0-netwasm`.
- **Impact:** the date and time pickers cannot keep Dnet.Blazor's API, so they are not ported yet. `/Forms`,
  which uses them, also waits.
- **Alternatives:**
  1. Multi-target the library (`netstandard2.1;net10.0`) or move it to `net10.0`. This keeps `DateOnly`,
     `TimeOnly` and also `IReadOnlySet<T>`, and changes ADR-0001.
  2. Adapt the API to `DateTime`/`TimeSpan`, documenting the semantics (the plan allows it if documented).
- **Owner:** the user's decision. **Status:** resolved on 2026-12-06. The library multi-targets
  `netstandard2.1;net10.0`, and the pickers keep `DateOnly`/`TimeOnly` in the `net10.0` build (ADR-0011).

### B-17 — Culture tables follow the build machine's ICU, not Blazor WebAssembly's

- **Repro:** /TimePicker in Spanish. Dnet.Blazor in the browser writes the AM/PM designators as `a.\u00A0m.`
  (no-break space). The port writes `a.\u202Fm.` (narrow no-break space), because
  `tools/Dnet.NetWasm.LocalizationGen` reads `CultureInfo` on the build machine (.NET 11 on macOS, a newer
  CLDR). The browser's .NET 10 bundles an older ICU.
- **Impact:** 12-hour times in `es-ES`, `es-AR` and `es-PE` differ by one space character, which renders
  slightly narrower. The generated tables also have 30 `\u202F` values in total, most of them in time patterns
  (`h:mm\u202Ftt`) that no sample page shows. Dates, names and the 24-hour formats compared identical on
  /DatePicker and /TimePicker.
- **Alternatives:**
  1. Generate the tables from the ICU data that Blazor WebAssembly ships (`icudt*.dat` in the browser-wasm
     runtime pack), or from a run of the generator inside the Blazor sample.
  2. Keep the build machine's data and document it (the risk listed below).
- **CI:** the first CI run (Linux, 2026-12-07) generated a different `DnetCultureData.g.cs` from its own ICU, so the localization check
  failed. By the owner's choice the committed tables stay as generated on the owner's machine (alternative 2 for now). CI checks only
  the string catalogs (`--check --strings-only`), and the full check runs locally. The unit test `Date_formats_match_desktop_dotnet`
  failed on the runner for the same reason. Its oracle is now .NET formatting with the table's own data, so it checks the formatter
  on any machine.
- **Owner:** the agent, with the user's choice of source. **Status:** open. The rest of /TimePicker matches.

### B-18 — NetWasm apps compute dates in UTC unless they ship time zone data

- **Repro:** open /DatePicker between local midnight and UTC midnight (00:00–01:00 CET). Dnet.Blazor marks
  Monday 7 December as today; the port still marks Sunday 6 December. The week picker's current week and the
  inline calendars follow. `DateTime.Now`/`Today` in a NetWasm app are UTC. NetWasm.Sdk 0.16 ships time zone
  data only on request (`NetWasmTimeZone` items or `NetWasmTimeZoneMode=Full`, written as a
  `<program>.wasm.tz-info` sidecar), and `TZ` is an explicit execution setting.
- **Impact:** around midnight, and all day in time zones far from UTC, "today" in the date pickers and in apps
  differs from Dnet.Blazor, which uses the browser's zone. The /DatePicker overlay parity cases fail inside
  that window, while the components themselves match.
- **Alternatives:**
  1. The showcase opts into NetWasm time zone data and sets `TZ` from the browser's zone. Document the same
     for apps.
  2. A library clock that takes the browser's offset (needs a JavaScript call the library cannot make today).
- **Cost measured:**
  - All 598 zones (`NetWasmTimeZoneMode=Full`): 38.8 MiB raw, 12.1 MiB gzip, 1.84 MiB Brotli.
  - A selection of ten zones: 3.2 MiB raw, 1.0 MiB gzip, 177.6 KiB Brotli; each zone is about 330 KiB raw.
  - Only a browser whose zone is not UTC downloads the data. The host checks its SHA-256 and mounts it.
- **Owner:** the agent. **Status:** resolved for the showcase on 2026-12-07 (alternative 1, with a selection the
  user chose):
  - `samples/Dnet.NetWasm.Showcase` ships ten zones (`NetWasmTimeZone` items): Madrid, London, New York, Los
    Angeles, Mexico City, Bogotá, Lima, Santiago, Buenos Aires, and Kiritimati for the test.
  - `wwwroot/app.mjs` opens the program with `environment: { TZ: <the browser's zone> }`.
  - A browser in another zone falls back to UTC, with a console warning, instead of failing to start.
  - `TimeZoneTests` emulates Los Angeles, Kiritimati and Honolulu, so the check runs at any hour. Without the fix
    the Los Angeles case fails.
- **Guidance for apps:** list the zones the app's users are in as `NetWasmTimeZone` items (or set
  `NetWasmTimeZoneMode=Full`), and pass `TZ` when opening the program, as the showcase's `app.mjs` does.
  The library cannot do this for them: the data and `TZ` belong to the app.

### B-19 — The NetWasm compiler crashes intermittently while loading metadata

- **Repro:** CI run 47886360713 (pull_request, Linux, NetWasm.Sdk 0.16.0). Compiling the showcase failed with `NW1011: the compiler
  failed with System.NullReferenceException` in `ManagedAssembly.HasPreserveBaseOverridesAttribute`. It came from the parallel loop
  in `MetadataCompilationLoader.Load`.
- **Impact:** the same commit built in the push run, and in the rerun of the same job. It is one failure in five CI builds, and none
  locally. It looks like a race in the compiler, not something in this repository.
- **Workaround:** rerun the failed job.
- **Owner:** NetWasm (upstream). **Status:** open (intermittent); report it to NetWasm if it recurs.

### B-20 — A `Selector` on a `Computed` makes that computed's other observers miss changes (NetWasm.UI 0.19.0)

- **Repro (NwUi 0.19.0, desktop and `net10.0-netwasm`, no rendering needed):**

  ```csharp
  var n = new Signal<int>(0);
  var doubled = new Computed<int>(() => n.Value * 2);
  var isCurrent = new Selector<int>(doubled);
  var seen = -1;
  new Effect(() => seen = doubled.Value);   // seen == 0
  n.Value = 1;                              // seen is still 0 (expected 2); doubled.Value read directly is 2
  n.Value = 2;                              // seen == 4
  n.Value = 3;                              // seen is still 4 (expected 6)
  ```

  The same happens to an observer of a computed further up (`raw → selected → Selector`, with an effect, a computed or a
  template row that reads `raw`).
- **Cause:** `Selector<TKey>` does not override `MarkCheck`, so it reads its source again while the change is still being marked
  (`SourceNode.NotifyCheck`). That recomputes the computed, and `NotifyChanged` then makes dirty only the observers already in
  "check". An observer that comes later in the computed's observer list is still clean at that moment; when its own `MarkCheck`
  arrives the computed is clean again, so `ResolveCheck` finds nothing new and the observer does not run. A computation that runs
  links again at the end of the list, which is why the observer and the selector swap places and every second change is lost.
  A computed that is linked to the changed signal more than once (its function reads the signal, another source, then the signal
  again) is marked dirty a second time and recovers, at the cost of computing twice.
- **Impact on the port:** `DnetPillTabs` kept two selectors on `selectedIndex` and `focusableIndex`, both computed from `items`. The
  tab rows, the panels and the effect that selects the first enabled tab read `items` as well, so a new `Items` list (a changed
  `Count`, `Label` or `Disabled`) was rendered every second time. Seen in the trace viewer sample (a count that stayed at 0) and
  on the showcase's /PillTabs page, where the settings tabs kept their labels after a language switch. No other component had it:
  their selectors sit on a `Signal`, or on a `Computed` that only the selector reads and that reads signals and props.
- **Workaround:** `DnetPillTabs` has no selector; each row compares its index with the computed index (a tab list is short). Covered
  by `PillTabsTests.A_tab_that_stays_renders_the_count_and_label_of_its_new_item` and
  `Every_change_of_the_items_reaches_the_tabs_the_panels_and_the_selection` (unit) and by
  `Batch3Tests.PillTabs_render_every_change_of_their_items` (browser).
- **Rule until it is fixed upstream:** give a `Selector` a `Signal`, or a `Computed` that nothing else reads and that reads only
  signals and props. An app has the same exposure when it passes a computed of its own to one (directly or through a prop getter).
- **Owner:** NetWasm.UI (upstream): `Selector` should wait for its turn like an effect, or `NotifyChanged` should also reach clean
  observers that have not been marked yet. **Status:** open; worked around in `DnetPillTabs` on 2026-12-10.

## Risks

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| NwUi 0.x minor releases change public API | high | medium | Exact pins, library range `[0.22.0, 0.23.0)`, upgrades in their own change with the full validation. |
| NetWasm Community License does not fit the owner's organisation size | unknown | high | Owner confirms before production (environment.md). |
| Overlay positioning needs browser APIs the framework lacks (scroll parents, scroll lock) | resolved | — | Phase 4: placement uses `GetRect`/`OnResize`; focus trap and scroll lock are custom elements in `dnet.mjs` (ADR-0004, ADR-0008). Outside presses are hit-tested by rectangle; revisit for Select/Autocomplete lists in Phase 5. |
| Forms: DataAnnotations rely on reflection | resolved | — | Phase 5: inputs bind to NwUi `Field<T>`, rules are explicit `DnetValidators` with the DataAnnotations messages, asynchronous checks through `DnetFieldValidation` (ADR-0009). |
| Grid: reflection-generated columns, expression trees, dynamic filters | high | high | Typed column descriptors with accessors; optional source generator (Phase 7). |
| ImageEditor: Photon WASM + RxJS beside NetWasm | resolved | — | Dnet.Image uses C# with lazy workers for large reductions and a page fallback (ADR-0019). |
| Culture data drifts with the build machine's ICU | low | low | Generated files are committed; regenerating shows the diff. |
| Showcase sample catalog adds ~100 KiB to the demo's wasm | certain | low | Demo only; the package cost is measured with `samples/Dnet.NetWasm.Minimal`. |
