# Progress

Newest first. Every claim links to evidence produced in the same session; nothing is marked done
because it compiles.

## 2026-12-18 — NetWasm.UI 0.22.0 and NetWasm.Sdk 0.17.0

- Updated the [central packages](../../Directory.Packages.props) (library range `[0.22.0, 0.23.0)`), the
  [SDK](../../global.json) and the [standalone examples](../../samples/Dnet.NetWasm.Examples/Dnet.NetWasm.Examples.csproj),
  as the 0.22.0 release notes ask. No source change was needed.
- The image runtime notices ([NETWASM-NOTICES.txt](../../src/Dnet.Image.Worker/NETWASM-NOTICES.txt)) name SDK 0.17.0 and
  commit `6323b136`. The runtime pack's `LICENSE.txt` and the app runtime's zlib-ng and OpenSSL texts are byte-identical to 0.16.1.
  Between the two upstream commits only `LICENSE-MAP.md` changed, adding a `samples/**` row.
- The Release build had no warnings or errors. The [unit suite](../../tests/Dnet.NetWasm.UnitTests) passed all 2,091 tests.
  The generated API reference, guides and llms files were current after the version text changed.
- The [Showcase browser suite](../../tests/Dnet.NetWasm.BrowserTests/run.sh) passed 306 cases in Chromium and WebKit; suites
  gated to their own scripts were skipped. Firefox did not launch on this Mac (Playwright launch timeout), so CI covers it.
  The [external app](../../tools/check-external-consumer.sh) passed in both browsers and
  [DnetPdfLab](../../samples/DnetPdfLab/test.sh) passed 46 tests.
- The [minimal package consumer](../../tools/check-package.sh) measured 184.3 KiB Brotli against 185 KiB, 2.3 KiB more
  than with 0.21.0. The release notes attribute about 2.2 KiB Brotli to the SDK's larger runtime JavaScript.
- B-14 is still open: a probe app built against the packages still fails with CS0305 for `DnetPillTabs` and `DnetSelect`
  in its templates ([blockers](blockers.md)).

## 2026-12-18 — Typed values for a grid column

- Not in Dnet.Blazor ([ADR-0031](decisions/ADR-0031-grid-typed-column-values.md)), and off unless set: `GridColumn.IntegerDataFn`, `DecimalDataFn`, `DateDataFn` and `BooleanDataFn` return the row's value with its type. A column with one sorts, groups and aggregates by it, without the object `CellDataFn` makes per row; `CellDataFn` stays what the cells show and the filters read. No reflection: the app hands over the function.
- Such a column sorts by the value itself, which is not always Dnet.Blazor's order ([compatibility](compatibility.md)). Its groups are those of the same values read through `CellDataFn`. Updates place changed rows by the same keys.
- Unit: [GridTypedDataTests](../../tests/Dnet.NetWasm.UnitTests/GridTypedDataTests.cs) (10: the same order and groups as `CellDataFn` where the two agree, the value's order where they do not, updates in both merges, no object per row), and a case each in `GridOptionsBeyondBlazorTests` (rows without a value) and `GridTotalsAndDetailTests` (the aggregates).
- Measured in the AOT build, 1,000,000 × 20, the same build with and without the functions ([performance](performance.md#typed-column-values-2026-12-18)): sorting by an integer or a decimal column and grouping by an integer one take about 30% less and leave a quarter to a third in the heap; the collector runs 3 times instead of 6 in 21 cycles.
- The performance fixture has a typed variant, `/BlGrid/performance/1000000x20-typed`.
- Not changed: the filters still read `CellDataFn`.

## 2026-12-18 — The grid keeps what a sort and a grouping made

- No API change and the same results as before. The sorting service keeps the keys, positions, values and list of its previous sort for the next one; the grouping service counts each group before it makes its list, and finds an integer's group by its value instead of by a text per row ([Services.cs](../../src/Dnet.NetWasm/Components/Grid/Infrastructure/Services.cs)).
- Unit: [GridBufferReuseTests](../../tests/Dnet.NetWasm.UnitTests/GridBufferReuseTests.cs) — a service that has worked before orders and groups as a new one, in two cultures and over every sort path; a list in a tree is not written again; a later sort and grouping allocate less than a byte and ten bytes per row. The grid's 174 unit tests pass, `GridAlgorithmEquivalenceTests` among them.
- Measured in the AOT build, 1,000,000 × 20, with a new benchmark that repeats sorts and groupings in one page ([performance](performance.md#sorting-and-grouping-again-in-one-page-2026-12-18)): an operation leaves 19% to 44% less in the heap and the collector runs 6 times instead of 10 in 21 cycles. **The times do not change**, except grouping by an integer column, about 14% faster. The buffers cost 11.7 MiB of linear memory.
- The wide performance fixture has a button that reads the heap and a second column that groups (the ages); the tests that click the grouping button name its column.
- Browser, against the AOT publish, Chromium: `GridPagesTests`, `GridVirtualScrollTests` and the smoke tests, 92 of 92. Not run: WebKit, Firefox (B-06), `BlazorParityTests`, `tools/check-package.sh`.

## 2026-12-18 — A fixed height for the List

- Not in Dnet.Blazor ([ADR-0030](decisions/ADR-0030-list-fixed-height.md)), and off unless set: `DnetList.Height`, with the PickList's meaning. The sample pages' lists already kept their box, because their containers have a height and the list's stylesheet fills them; `Height` gives the same to a list in a container without one. It adds a style and the `dnet-list-fixed-height` class to the box; no stylesheet rule. The check of the value is shared with the PickList (`DnetCssLength`).
- A page of its own, [/List/fixed-height](../../samples/Dnet.NetWasm.Showcase/Pages/ListHeightPage.cs): a list with a height beside one without. `/List` and `/DoubleList` are unchanged.
- Unit: [ListHeightTests](../../tests/Dnet.NetWasm.UnitTests/ListHeightTests.cs). Browser, against the AOT publish served locally: a new case of [ListTests](../../tests/Dnet.NetWasm.BrowserTests/ListTests.cs) in light and liquid-glass in Chromium and modern in WebKit.
- Not run: `BlazorParityTests` (the Blazor sample was not running), `tools/check-package.sh`, Firefox (B-06).

## 2026-12-18 — A fixed height for the PickList

- Not in Dnet.Blazor ([ADR-0029](decisions/ADR-0029-pick-list-fixed-height.md)), and off unless set: `PickList.Height`, DnetAngular's `height`. With it the box keeps its height when a search, the selection filter or a last page shows fewer items; the items fill it and scroll, and a status is centred. It adds a style and the `dnet-pick-list-fixed-height` class to the box, and two rules to `dnet-styles-netwasm.css`.
- The showcase's PickLists set it (456 px for lists of four, 400 px for lists of three), on `/PickList`, `/PickList/selection-filter` and `/Localization`.
- Unit: [PickListHeightTests](../../tests/Dnet.NetWasm.UnitTests/PickListHeightTests.cs). Browser, against the AOT publish served locally: a new case of [PickListTests](../../tests/Dnet.NetWasm.BrowserTests/PickListTests.cs) in light, liquid-glass and compact in Chromium and modern in WebKit.
- Size: the stylesheet is 2.5 KiB Brotli (+0.1); Minimal, published against the packed library, is 182.2 KiB, within its 185 KiB budget. Its wasm is unchanged.
- Not run: `BlazorParityTests` (the Blazor sample was not running), the whole of `tools/check-package.sh`, Firefox (B-06).

## 2026-12-18 — The List's paging footer is the PickList's

- [ADR-0028](decisions/ADR-0028-list-paging-footer.md): the footer rules of [dnet-styles-netwasm.css](../../src/Dnet.NetWasm/assets/dnet-styles-netwasm.css) now select a `DnetList`'s footer too, with the paging tokens set on the footer so that nothing else in a list changes. One line: the range on the left, a pill page field and the buttons in a pill; `DnetDoubleList` follows. No markup or API change.
- **A deliberate difference from Dnet.Blazor:** `BlazorParityTests` now skips a List's footer when it pages. Not run here: the Blazor sample was not running.
- Browser, against the AOT publish served locally: a new case of [ListTests](../../tests/Dnet.NetWasm.BrowserTests/ListTests.cs) checks the footer on `/List` and `/DoubleList` in the seven themes in Chromium and in light, liquid-glass-dark and modern in WebKit, and pages with it.
- Size: the stylesheet is 2.4 KiB Brotli (+0.1); Minimal is 182.1 KiB, within its 185 KiB budget.

## 2026-12-17 — DnetAngular's PickList look in every theme

- [ADR-0027](decisions/ADR-0027-pick-list-look-in-every-theme.md): the look of ADR-0025 leaves the modern theme's scope. Its rules move to [dnet-styles-netwasm.css](../../src/Dnet.NetWasm/assets/dnet-styles-netwasm.css), a stylesheet of the port's own in the base package, linked after `dnet-styles.css`; `modern-pick-list.css` is removed. The vendored bundle and themes are untouched.
- Made theme-neutral: the actions take the theme's outlined-button colour (the forced accent was unreadable on dark glass), the footer's band is a tint of the text colour, the items reach the box's edge through the box's own padding, and high contrast keeps borders on the page field and the pill.
- **A deliberate difference from Dnet.Blazor:** `BlazorParityTests` now skips the PickList on its pages. Not run here: the Blazor sample was not running, so the rest of those pages was not compared again.
- Browser, against the AOT publish served locally: [PickListTests](../../tests/Dnet.NetWasm.BrowserTests/PickListTests.cs) checks the look in the seven themes in Chromium and in light, liquid-glass-dark and modern in WebKit.
- Size: Minimal, published against the packed library, links the new stylesheet after `dnet-styles.css` and is 182.0 KiB Brotli (2.3 KiB of it the stylesheet). The owner raised its budget from 180 to 185 KiB ([performance.md](performance.md), note 13).

## 2026-12-17 — PickList selection filter

- Not in Dnet.Blazor ([ADR-0026](decisions/ADR-0026-pick-list-selection-filter.md)), and off unless set: `ShowSelectionFilter` adds a third action that cycles the list through every item, the selected ones and the others, as DnetAngular's does. The filter is two-way (`SelectionFilter`, `DefaultSelectionFilter`, `SelectionFilterChanged`) and a provider gets it in its request. No new control texts: the three labels are `PickListStrings` properties whose defaults are built from existing entries.
- Unit: the 7 cases of [PickListSelectionFilterTests](../../tests/Dnet.NetWasm.UnitTests/PickListSelectionFilterTests.cs) and the other 17 PickList cases pass.
- Browser, against the AOT publish served locally, in Chromium and WebKit: a new case of [PickListTests](../../tests/Dnet.NetWasm.BrowserTests/PickListTests.cs) on [/PickList/selection-filter](../../samples/Dnet.NetWasm.Showcase/Pages/PickListSelectionFilterPage.cs), a page of its own so that `/PickList` stays the Blazor sample's. The modern theme draws the button's three states as icons.
- Not run: `tools/check-package.sh`, Firefox (B-06). No Blazor parity applies: the sample has no such filter.

## 2026-12-17 — The modern theme's PickList takes DnetAngular's look

- [ADR-0025](decisions/ADR-0025-modern-theme-pick-list.md): `modern-pick-list.css` (since moved to the base package, ADR-0027) draws the PickList of the modern theme as DnetAngular's: an outlined search, the counter and two round icon actions on one line, items whose highlight reaches the box's edge and a one-line footer with pill controls, in the theme's colours for both schemes. `modern.css` and the other themes are untouched.
- The two actions carry their text as `title` in every theme, the one markup change; DnetAngular's selection filter and numbered pages are not part of the look and were not added.
- Compared on screen with the built DnetAngular showcase at 1400 px, light and dark. The unit case for the title and a browser case in Chromium and WebKit (modern look, a real pointer over the actions, default theme unchanged) cover it.
- Not run: `tools/check-package.sh`, Firefox (B-06). Blazor parity does not compare the modern theme.

## 2026-12-17 — Pinned row zones no longer grow

- In a wide grid whose centre rows are narrower than their room (collapsed groups at 2100 px on [/TotalsAndDetailExample](../../samples/Dnet.NetWasm.Showcase/Pages/GridTotalsDetailPage.cs)), the pinned-left zone of the rows was 380 px for a 260 px column and the centre's cells were out of line with the header, in every theme: the vendored stylesheet lets the rows' pinned zones grow and the header's cannot. [dnet-blgrid.js](../../src/Dnet.NetWasm/Components/Grid/dnet-blgrid.js) adds a rule to its style sheet that keeps them at their columns' width in the desktop layout.
- [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs) checks it at 2100 px with the groups collapsed, in Chromium and WebKit.

## 2026-12-17 — No maximize button on two showcase grids

- `/BlGrid` and `/TotalsAndDetailExample` no longer set `GridOptions.EnableMaximize`, so their grids have no maximize button in any theme. The Blazor sample's complex grid has it: `/BlGrid` differs from it there. The million-rows, live and trading demos keep it.
- The two-way state (ADR-0023) is covered by its unit cases; in the browser, [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs) now checks the button and Escape on `/MillionRowsExample` in Chromium and WebKit, and the totals example only reads the search model's groups.

## 2026-12-17 — The modern theme's grid takes DnetAngular's look

- [ADR-0024](decisions/ADR-0024-modern-theme-grid.md): a stylesheet of the port's own, [modern-grid.css](../../src/Dnet.NetWasm.Themes/styles/netwasm/modern-grid.css), draws the grid of the modern theme as DnetAngular's showcase does: header, filter row, rows, totals and detail panels as separate rounded cards, pill controls in the paginator, in the theme's own colours for both schemes. `modern.css` and the other themes are untouched, and `check:upstream-css` passes.
- Compared on screen with the built DnetAngular showcase (complex example and base grid) at 1500 px, light and dark, and at 700 px. A hover shadow that mixed a colour with itself hung WebKit under a real pointer; it is two plain layers now and the browser test hovers a row.
- A group row with summaries closed its card after the grouping cell in any theme with row cards (Liquid Glass too): its first and last cells now carry the row-end classes. The 3 cases of [GridGroupRowEndsTests](../../tests/Dnet.NetWasm.UnitTests/GridGroupRowEndsTests.cs) cover it; 427 of 427 unit cases pass outside the PDF, Docling and image suites.
- Not run: `tools/check-package.sh`, Firefox (B-06). Blazor parity does not compare the modern theme.

## 2026-12-17 — Two grid defects of Dnet.Blazor not ported

- The header's select-all checkbox no longer replaces the grid's rows with the tree's selected nodes ([BlgGrid.Operations.cs](../../src/Dnet.NetWasm/Components/Grid/BlgGrid.Operations.cs)): the pages after it were cut a row off and lost the rows that cannot be selected. The 2 cases of [GridSelectAllPagingTests](../../tests/Dnet.NetWasm.UnitTests/GridSelectAllPagingTests.cs) fail with the old list and pass now; 424 of 424 unit cases pass outside the PDF, Docling and image suites.
- WebKit does not reserve the rows' vertical scrollbar in the header, the totals and the horizontal scrollbar's row: columns that grow were up to 6 px out of line with their header and the horizontal scrollbar ended 6 px before the last column's edge. [dnet-blgrid.js](../../src/Dnet.NetWasm/Components/Grid/dnet-blgrid.js) measures the missing room and gives it to those boxes. Chromium reserves it itself and is unchanged.
- Browser, against the AOT publish served locally, in Chromium and WebKit: two new cases of [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs). Not run: `tools/check-package.sh`, Firefox (B-06).

## 2026-12-17 — Grid two-way maximized state and groups in the search model

- [ADR-0023](decisions/ADR-0023-grid-two-way-maximized-and-groups-in-the-search-model.md): `BlgGrid.Maximized`, `DefaultMaximized` and `MaximizedChanged` make the maximized state two-way (the button and Escape write the signal and raise the action; the app's writes and `SetMaximized` do not), and `SearchModel.GroupByColumns` lists the grouped columns for server-side events, with `GetSearchModel()` to read the model at any time.
- Unit: the 6 cases of [GridMaximizedAndSearchModelTests](../../tests/Dnet.NetWasm.UnitTests/GridMaximizedAndSearchModelTests.cs) and the other 151 grid cases pass.
- Browser, against the AOT publish served locally, in Chromium and WebKit: a new case of [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs) on [/TotalsAndDetailExample](../../samples/Dnet.NetWasm.Showcase/Pages/GridTotalsDetailPage.cs), whose toolbar then maximized the grid and read the groups (the maximize part moved to `/MillionRowsExample` in the entry above).
- Not run: `tools/check-package.sh` and the Minimal budget, Firefox (B-06). No Blazor parity applies.

## 2026-12-17 — Grid options without effect, localized booleans and partly selected groups

- [ADR-0022](decisions/ADR-0022-grid-unused-options-booleans-and-partial-groups.md): `GridOptions.ColumnWidth` gives a width to the columns declared without one, `NullValueSortedToEnd` puts the rows without a value last when ascending too (its default is now `false`, which is what Dnet.Blazor does), and `FilterDebounceMilliseconds` is the filter fields' pause. `LocalizeBooleans` shows `Grid.True` / `Grid.False` in the cells and in the filter field. A group's checkbox is indeterminate while only some of its rows are selected ([BlgGrid.GroupSelection.cs](../../src/Dnet.NetWasm/Components/Grid/BlgGrid.GroupSelection.cs)), with an inline style: the vendored stylesheet has no rule for that state.
- Unit: the 8 cases of [GridOptionsBeyondBlazorTests](../../tests/Dnet.NetWasm.UnitTests/GridOptionsBeyondBlazorTests.cs) and the other 143 grid cases pass; 416 of 416 outside the PDF, Docling and image suites.
- Browser, against the AOT publish served locally, in Chromium and WebKit: a new case of [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs) on [/TotalsAndDetailExample](../../samples/Dnet.NetWasm.Showcase/Pages/GridTotalsDetailPage.cs), which gains a boolean column, and on /BlGrid for the partial group.
- Not run: `tools/check-package.sh` and the Minimal budget, Firefox (B-06), Blazor parity (the compared pages' markup changes only where a group is partly selected).

## 2026-12-17 — Grid column resizing and keyboard navigation

- Beyond Dnet.Blazor ([ADR-0021](decisions/ADR-0021-grid-column-resize-and-keyboard-navigation.md)), with its markup: the resize handles follow a mouse, a pen or a finger until the release and take the arrow keys ([dnet-blgrid.js](../../src/Dnet.NetWasm/Components/Grid/dnet-blgrid.js), [BlgGrid.Resize.cs](../../src/Dnet.NetWasm/Components/Grid/BlgGrid.Resize.cs)). `GridColumn.Resizable` and `GridOptions.EnableColResize` add handles to pinned and fixed columns, a resized column keeps its width within `MinWidth`/`MaxWidth` or the grid's bounds, and `OnColumnResized` reports it.
- The arrow keys, Home/End and PageUp/PageDown now cross the pinned zones, the selection checkboxes and the group rows, and scroll to rows and centre columns that are not mounted; Ctrl+Home and Ctrl+End go to the first and the last row.
- Unit: the 8 cases of [GridColumnResizeTests](../../tests/Dnet.NetWasm.UnitTests/GridColumnResizeTests.cs) and the other 135 grid cases pass. The keys and the pointer are the behaviour element's: they are covered in the browser.
- Browser, against the AOT publish served locally, in Chromium and WebKit: three new cases of [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs) (resizing on [/TotalsAndDetailExample](../../samples/Dnet.NetWasm.Showcase/Pages/GridTotalsDetailPage.cs), the keys across its zones and groups, and the keys in the grid of a million rows and twenty columns).
- Not run: `tools/check-package.sh` and the Minimal budget, Firefox (B-06). No Blazor parity applies to the new behaviour; the markup of the seven compared pages is unchanged except the handle's new attributes.

## 2026-12-17 — Grid aggregates, totals row, row detail, loading state and page sizes

- Not in Dnet.Blazor ([ADR-0020](decisions/ADR-0020-grid-totals-and-row-detail.md)), and off unless set: column aggregates in a totals row and in group rows ([BlgGrid.Aggregates.cs](../../src/Dnet.NetWasm/Components/Grid/BlgGrid.Aggregates.cs)), and a detail panel under a row ([BlgGrid.Details.cs](../../src/Dnet.NetWasm/Components/Grid/BlgGrid.Details.cs)). The vendored stylesheet and text catalog are unchanged (`npm run check:upstream-css` ok, 98 files); `check:forbidden-apis` ok.
- Unit: the 19 cases of [GridTotalsAndDetailTests](../../tests/Dnet.NetWasm.UnitTests/GridTotalsAndDetailTests.cs) and the other 89 grid cases pass; 393 of 393 outside the PDF, Docling and image suites, which another change in progress was editing and were not run.
- Browser, against the AOT publish served locally: [GridPagesTests](../../tests/Dnet.NetWasm.BrowserTests/GridPagesTests.cs) pass, with the new case for [/TotalsAndDetailExample](../../samples/Dnet.NetWasm.Showcase/Pages/GridTotalsDetailPage.cs) in Chromium and WebKit (panel geometry across the zones, the button's click and the arrow keys, the totals' horizontal offset, totals after a filter), the route's smoke run in both, and `GridVirtualScrollTests` in both. Firefox does not start here (B-06).
- Also from that ADR: `BlgGrid.Loading` shows a loading status, marks the grid busy and disables the paginator, and `GridOptions.PaginationPageSizeOptions` adds page-size buttons to [DnetPaginator](../../src/Dnet.NetWasm/Components/Paginator/DnetPaginator.cs), with `SetPageSizeAsync` and `GoToPageAsync`. The 6 cases of [GridLoadingAndPageSizeTests](../../tests/Dnet.NetWasm.UnitTests/GridLoadingAndPageSizeTests.cs) and the paginator's new case pass (400 of 400 outside the suites named above). In the browser, a second case on the same page passes in Chromium and WebKit (sizes, the buttons' place beside the range and the controls, the status on reload), with `GridPagesTests`, `GridVirtualScrollTests` and `ListTests`: 27 of 27.
- Not run: `tools/check-package.sh` and the Minimal budget (it packs every package, the ones being edited included). `dnet-blgrid.js` grew by 78 bytes of Brotli. No Blazor parity applies: the sample has neither feature.

## 2026-12-14 — Photon SIMD comparison

- [DnetImageLab](../../samples/DnetImageLab/README.md) now serves the measured SIMD rebuild. The [browser tests](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) check the binary hash, both languages of the methodology, engine badges and the CSV build label.
- The [12 DnetImageLab captures](../../samples/DnetImageLab/SIMD.md) used the original npm module and [two locked Rust rebuilds](../../tools/e2e/image/lab/build_simd.sh) against one NetWasm binary. Each completed all 148 functions with 144 byte-exact results, one valid oil tie and three separate checks.
- The [alternating Rust probe](../../tools/e2e/image/lab/rust_pair.mjs) checked 142 comparable functions in Chromium and WebKit on both inputs. All output pairs matched. The [paired analysis](../../tools/e2e/image/lab/compare_simd.py) found a zero median time change with transfers, with substantial differences in individual operations.

## 2026-12-14 — Native desktop compute

- The optional [native GPU package](../../src/Dnet.Image.Gpu.Native/README.md) shares WGSL with the browser engine. The [desktop harness](../../tools/e2e/image-native/Program.cs) passed all 37 RGBA8 comparisons against the managed path on Apple M5 Pro Metal and Linux ARM64 Vulkan via Mesa llvmpipe, including runs from the local NuGet feed. With the Vulkan driver disabled, explicit selection failed and Auto reported its CPU fallback.
- The [4K measurements](../image-extensions.md#native-gpu-checks) include full readback and exclude startup. Windows x64 and ARM64 cross-published successfully. Direct3D 12 still needs execution on Windows via the [manual workflow](../../.github/workflows/image-native.yml) or the desktop harness.
- [Package checks](../../tools/check-image-extensions.sh) passed. Browser AOT validation passed all 13 [DnetImageLab tests](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) and both [add-on tests](../../tests/Dnet.NetWasm.BrowserTests/ImageAddonBrowserTests.cs).

## 2026-12-14 — Web fonts, Lottie layers, SVG distances and PDF navigation

- All 703 filtered image unit cases passed, including [19 new cases](../../tests/Dnet.NetWasm.UnitTests/ImageMediumTests.cs) for compressed fonts, COLR v1 graphs, OpenType substitutions and stacking, mask composition, gradients, text timing, precompositions, dashed geometry, ICC and bookmarks. The [nine desktop extensions](../../tools/check-image-extensions.sh) passed isolated package checks.
- Both [AOT add-on cases](../../tests/Dnet.NetWasm.BrowserTests/ImageAddonBrowserTests.cs) passed with Chromium and WebKit, including real WOFF and transformed WOFF2 input. The [independent PDF check](../../tools/e2e/image-addons/check-pdf.py) verified both browsers' navigation, embedded RGB profiles, alpha masks and rendered colours. The [package and browser notice check](../../tools/check-image-licenses.py) now checks the graphics site's Brotli notice.
- The [Lab](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) passed 13 browser cases and five benchmark-rule checks. The graphics page can load TTF, WOFF and WOFF2 locally. All 29 [editor cases](../../tests/Dnet.NetWasm.BrowserTests/ImageEditorTests.cs) passed. The [Release size table](../image-extensions.md#web-fonts-animation-svg-and-pdf-checks) records separate optional module growth. Core, Lab entry and editor export sizes remained unchanged.

## 2026-12-14 — Resident GPU filters, raster precision, editable projects and decoder limits

- The [4K harness](../../tools/e2e/image-addons/measure-graphics.mjs) ran on Chromium with Apple Metal 3. Reusing clipping and coverage buffers and accelerating opaque spans reduced the full redraw median from 105.9 to 7.4 ms for the moving overlay scene. WASM capacity fell from 178.2 to 87.1 MiB. The [measurement protocol](../image-extensions.md#reproduce-the-4k-graphics-check) separates scene redraw from filter timing. The resident filter pipeline with full readback took 9.8 ms versus 158.5 ms on the CPU. All filter paths agreed on the final frame.
- The [image regression suite](../../tests/Dnet.NetWasm.UnitTests/ImagePriorityTests.cs) covers subpixel coverage, masks, compositing, layer archives, scratch limits and 3,584 deterministic mutations and truncations across 14 formats. The Release image suite passed 684 cases.
- All 29 [editor browser tests](../../tests/Dnet.NetWasm.BrowserTests/ImageEditorTests.cs) passed, including project save, reopen, recovery from malformed input and reverting photo adjustments. Warm, Blur and Edges also matched the managed RGBA output after each step on the [1,672 × 941 photograph](../../samples/DnetImageLab/wwwroot/dolomitas.jpg) with physical WebGPU. Eight editor parity cases, two [add-on checks](../../tests/Dnet.NetWasm.BrowserTests/ImageAddonBrowserTests.cs) and thirteen [Lab cases](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) passed.
- The [editor](../../src/Dnet.NetWasm.ImageEditor/README.md) retained the 159,355-byte export Wasm and the core DLL remained at 262,656 bytes. The separately loaded layers Wasm grew from 1,891,205 to 1,901,601 bytes and the GPU script from 22,945 to 26,899 bytes. All sizes are raw Release files.

## 2026-12-14 — Curved outlines, variable fonts, animation and GPU adjustments

- [Graphics tests](../../tests/Dnet.NetWasm.UnitTests/ImageNextTests.cs) exercise strokeable Boolean boundaries, TrueType variation and colour tables, timed scene tracks and Lottie shape interpolation. The filtered Release suite for image, drawing and typography passed 664 cases. The new [Animation package](../../src/Dnet.Image.Animation/README.md) depends on Scene and the core. The core assembly stayed at 262,656 bytes.
- [AOT checks](../../tests/Dnet.NetWasm.BrowserTests/ImageAddonBrowserTests.cs) loaded the local packages in Chromium and WebKit. They compared a synthetic variable colour glyph with .NET, sampled an animation, checked curved geometry and compared RGB lookup and morphology against CPU results. The [Lab documentation](../../samples/DnetImageLab/wwwroot/docs.mjs) now lists eleven packages.
- All 27 [editor browser cases](../../tests/Dnet.NetWasm.BrowserTests/ImageEditorTests.cs) passed. Under Chromium with SwiftShader, the opt-in Warm adjustment sent a 1,024-byte ramp to the worker instead of a 1,024,000-byte image. Its reduced PNG matched the managed reference byte for byte. Simulating an unavailable adapter produced the same file. These checks measure worker input and output correctness. They do not measure physical GPU speed.
- The [editor](../../src/Dnet.NetWasm.ImageEditor/README.md) keeps the 159,355-byte export Wasm. The optional layers Wasm grew from 1,880,184 to 1,891,205 bytes. The separately loaded GPU script is 22,945 bytes. Sizes are raw Release files.

## 2026-12-14 — Optional layers in the image editor

- The [Showcase](../../samples/Dnet.NetWasm.Showcase/Pages/ImageEditorPage.cs) offers SVG stamps and text on uploaded images in English and Spanish. The [layer module](../../src/Dnet.Image.EditorLayers/EditorLayers.cs) loads on the first addition. Its Wasm is 1,880,184 bytes before compression. The separate export worker remains 159,355 bytes. The [editor guide](../../src/Dnet.NetWasm.ImageEditor/README.md#layers) documents history, flattening and memory limits.
- All [27 unit cases](../../tests/Dnet.NetWasm.UnitTests/ImageEditorTests.cs) and 37 browser cases filtered by `DisplayName~ImageEditor` passed with Chromium and WebKit, including eight [Blazor style comparisons](../../tests/Dnet.NetWasm.BrowserTests/BlazorParityTests.cs). Both [external consumer checks](../../tools/check-external-consumer.sh) passed. Local Firefox startup stalled before verification.
- The [AOT layer tests](../../tests/Dnet.NetWasm.BrowserTests/ImageEditorTests.cs) compare the reduced PNG with Lanczos3 applied to the displayed composite. Dragging the arrow in five steps on a 3840 × 2160 canvas repainted 380,952 pixels per step (4.59%). Each step restored the photo and composited the overlay in the same rectangle. The final Chromium run averaged 3.72 ms per animation callback. This short measurement excludes display latency and thumbnail refresh on release.

## 2026-12-14 — DnetSelect keyboard navigation

- [DnetSelect](../../src/Dnet.NetWasm/Components/Select/DnetSelect.cs) keeps focus on the combobox and distinguishes the active option from the selected value. The panel registers each mounted row and clears the active descendant when virtualization removes it. C# specifies which keys need browser defaults cancelled. The shared [browser adapter](../../src/Dnet.NetWasm/assets/dnet.mjs) cancels them synchronously so Tab still moves focus.
- All [15 unit cases](../../tests/Dnet.NetWasm.UnitTests/SelectTests.cs) passed, including a key press before the first viewport measurement. [DnetVirtualize](../../src/Dnet.NetWasm/Components/Virtualize/DnetVirtualize.cs) now fills the initial window even when its start index remains zero.
- [Showcase interactions](../../tests/Dnet.NetWasm.BrowserTests/SelectTests.cs) passed in Chromium and WebKit. All eight [page and panel style comparisons](../../tests/Dnet.NetWasm.BrowserTests/BlazorParityTests.cs) passed for /Select across the four themes. Firefox could not start locally (B-06). Linux pixel comparisons remain pending (B-04).
- The [DnetDocLab](../../tests/Dnet.NetWasm.BrowserTests/DnetDocLabTests.cs) browser suite passed without its custom keyboard handler, including the jump to heading 350 in DnetDocLab.

## 2026-12-13 — Dnet.Image packages and public API

- The [core quick start](../../src/Dnet.Image/README.md#quick-start) and [five extensions](../image-extensions.md) now use the Dnet.Image assembly and namespace prefix. Consumers must rebuild. Use `ImageEditorEngine.DnetImage` to select the managed editor engine explicitly.
- Use [RgbaImage and ImageDocument](../api/Dnet.Image/Dnet.Image.md) for pixels and documents. The [precision API](../api/Dnet.Image.ModernFormats/Dnet.Image.ModernFormats.md) exposes ImageDocument16 and ImageDocumentFloat. The parallel module exports [openImagePool](../../src/Dnet.Image.Parallel/README.md).
- All [18 extension browser tests](../../tests/Dnet.NetWasm.BrowserTests/ImageExtensionBrowserTests.cs) passed. The [independent ICC check](../../tools/e2e/image-extensions/check-icc16.mjs) found zero differences in 368,475 samples per browser with the updated profile attribution and IDs.
- The [isolated package checks](../../tools/check-image-extensions.sh) passed for all five extensions. The [DnetImageLab browser tests](../../tests/Dnet.NetWasm.BrowserTests/DnetImageLabTests.cs) checked both engine labels, the 148 operations and the separate precision module in Chromium and WebKit.

## 2026-12-13 — On-demand photo processing and DnetImageLab

- The [worker startup probe](../../tools/e2e/image-memory/cold.mjs) compares the first reply and the full edit-to-export interval in fresh browser contexts. The [memory probe](../../tools/e2e/image-memory/large.mjs) checks the file and preview against earlier exports for both single-worker and 4K multi-worker reductions. The bundled launch script uses the SDK's own build tools.

- [ImageEditor](../../src/Dnet.NetWasm.ImageEditor/README.md) loads the RGBA8 processor for optional presets and reduced exports. The [browser tests](../../tests/Dnet.NetWasm.BrowserTests/ImageEditorTests.cs) cover the worker and fallback against C# output. The [four-theme comparison](../../tests/Dnet.NetWasm.BrowserTests/BlazorParityTests.cs) passed all eight ImageEditor page and dialog cases. The [external example](../../tools/check-external-consumer.sh) passed in Chromium and WebKit.
- [DnetImageLab results](../../samples/DnetImageLab/RESULTS.md) cover the latest 148-function comparison. The [independent audit](../../tools/e2e/image/lab/analyze.py) validated 48,370 checks across two inputs and two browsers. The [codec probe](../../tools/e2e/image/lab/encoders.mjs) also checks JPEG and WebP files and decoded pixels against Photon 0.3.3.

## 2026-12-12 — NetWasm.UI 0.21.0 and NetWasm.Sdk 0.16.1

- Updated the [central packages](../../Directory.Packages.props), [SDK](../../global.json) and
  [standalone examples](../../samples/Dnet.NetWasm.Examples/Dnet.NetWasm.Examples.csproj). DnetImageLab
  declares the host-supplied Canvas module. ImageBench also declares its editor module.
- [MenuTreeLink](../../src/Dnet.NetWasm/Components/AdminLayout/Menu/MenuTreeLink.cs) binds the class
  separately from template class merging to retain the empty class on inactive links without icons.
  The [unit suite](../../tests/Dnet.NetWasm.UnitTests) passed all 446 tests. The Release build had
  no warnings or errors. [DnetImageLab](../../samples/DnetImageLab/test.sh) passed three tests.
- The [Showcase browser suite](../../tests/Dnet.NetWasm.BrowserTests/run.sh) passed 134 selected cases
  covering route loads in Chromium and WebKit, navigation, selectors, pill tabs, the editor and security.
  The [external app](../../tools/check-external-consumer.sh) passed in both browsers. The
  [minimal package consumer](../../tools/check-package.sh) measured 175.6 KiB Brotli against 180 KiB.
- The [dashboard comparison](../../tests/Dnet.NetWasm.BrowserTests/BlazorParityTests.cs) with Dnet.Blazor
  failed in five states across four themes. The [Showcase menu](../../samples/Dnet.NetWasm.Showcase/App.cs)
  has 54 entries where Blazor has 45, including two extra grid links and the Demos group with six children.
  A separate Chromium comparison of the 0.19.0 and 0.21.0 AOT builds found matching link text, classes,
  URLs, aria-current and computed styles for all 44 shell selectors in all 20 cases.

## 2026-12-11 — Dnet.Image is the default editor engine

- [ADR-0019](decisions/ADR-0019-managed-image-editor.md) moves the original 0.3.3 files to the benchmark.
  The editor package pulls in Dnet.Image and runs reduced exports inside the application.
- [Browser tests](../../tests/Dnet.NetWasm.BrowserTests/ImageEditorTests.cs) compare capped downloads against the
  separately supplied reference. The default makes no request for that module. Tests also cover a subpath and strict CSP.
- [Release measurements](performance.md#default-image-editor-size-and-startup-2026-12-11) compare three Showcase builds.
  The [external consumer](../../tools/check-external-consumer.sh) checks a fresh publish and runs in Chromium and WebKit.

## Pill tabs render every change of their items

- `DnetPillTabs` rendered a new `Items` list (a changed `Count`, `Label` or `Disabled`) only every second time when the caller's
  getter read its signal once: the tabs, the panels and the selection of the first enabled tab all lagged. The cause is in
  NetWasm.UI 0.19.0, a `Selector` on a `Computed` ([B-20](blockers.md)); the component no longer uses one.
- The showcase's request tabs did not show it, because their getter reads the requests signal three times. Its settings tabs did:
  they kept their English labels after a switch to Spanish.
- Evidence, 2026-12-10:
  - [Unit cases](../../tests/Dnet.NetWasm.UnitTests/PillTabsTests.cs) `A_tab_that_stays_renders_the_count_and_label_of_its_new_item`
    and `Every_change_of_the_items_reaches_the_tabs_the_panels_and_the_selection` fail before the change (`Expected: "328"`,
    `Actual: "0"`) and pass after it; the unit suite passes (382).
  - [Browser case](../../tests/Dnet.NetWasm.BrowserTests/Batch3Tests.cs) `PillTabs_render_every_change_of_their_items` fails against
    the previous AOT publish (the settings tabs stay `Notifications`, `Restricted`, `History` in Spanish) and passes against the
    new one. On /PillTabs the keyboard case, the smoke test in Chromium and WebKit, the Content Security Policy case and the
    Blazor parity comparison in the four themes pass. Firefox does not start in this session (B-06).
- Not changed: a new `Items` list still builds every tab button and the selected panel again, so a focused tab loses the focus
  when a count changes. Dnet.Blazor keeps the button and the focus (checked on both /PillTabs pages).

## Client-side grid group totals and keyed updates

The [grouped benchmark adapter](../../tools/e2e/infinite-grid/README.md) uses the grid's salary sum and
checks the ten collapsed departments after updates. The [unit cases](../../tests/Dnet.NetWasm.UnitTests/GridTests.cs)
cover nested totals, replacing rows by key and moving a row between groups.

## Showcase on datalnet.com/netwasm/

- The showcase can now be served under a sub-path, next to the Dnet.Blazor sample on datalnet.com, which keeps the root.
- In the showcase:
  - index.html has `<base href="/">`, and its local URLs, app.mjs's import and the sample data's URL are relative to it.
  - The demos' plain links to `/PillTabs` and `/theming` go through the router's base path; at the root they are still the
    Blazor sample's.
  - `-p:ShowcaseBasePath=/netwasm/` writes the base path at publish. A publish without it goes back to `/`, and a value
    without both slashes fails.
- Deployment, with the same flow as DnetBlazor's:
  - Dockerfile.showcase serves the site with nginx (tools/deploy).
  - The `deploy-showcase` workflow (manual) deploys dnetnetwasmui-docker-compose.yaml.
  - DnetWebProxy's `route-dnetnetwasmui-showcase` forwards `/netwasm/` to `192.168.0.79`. That change is in the DnetWebProxy
    checkout, not committed.
- Evidence, 2026-12-08:
  - `docker build -f Dockerfile.showcase` passes. curl shows:
    - the MIME types;
    - gzip, with the Wasm at 6,485,870 bytes raw and 1,515,926 bytes gzip;
    - `immutable` only on the runtime chunks;
    - the Content Security Policy;
    - `/netwasm` → `/netwasm/`, the route fallback, and 404 for missing files and paths outside `/netwasm/`.
  - `SubPathHostingTests` pass against the test server under `/netwasm/` (13) and against the container (12).
  - The 43 smoke routes pass against the container under `/netwasm/` with its Content Security Policy, in Chromium and WebKit
    (86 tests).
  - DnetWebProxy's `docker build --target smoke-test` passes, with the new datalnet.com checks.
  - Not deployed: the workflow has not run.

## Grid decimal filters, sorts and updates

- A rerun of the Infinite Table benchmark on `130de60` still failed the filtered scenarios. Dnet.Blazor's advanced number filter
  parses cells as `int`, so the decimal salary `133805.55` never matched `>= 115000`.
- Changes:
  - The advanced number filter compares decimal numbers ([compatibility](compatibility.md)).
  - A decimal column of doubles sorts by the doubles, with Dnet.Blazor's comparisons and order of equal rows.
  - Number, date, boolean and ascending text sorts run `Array.Sort` on keys with positions. A descending sort reverses the keys.
  - Rebuilt rows are listed as they are built. A row node keeps the state that only groups, spans and the app set in an object
    made on first use.
- On the AOT 1,000,000 × 20 page, compared with `130de60`, median ms:
  - sort by sales (decimal `double`): 636.4 to 150.3;
  - update 1,000 rows in that sorted view: 643.3 to 161.7;
  - update 1,000 rows: 79.8 to 68.7;
  - sort by rank: 195.7 to 136.5.

  See [performance](performance.md#decimal-salaries-sorts-and-updates-2026-12-08).
- The grouped scenarios need group aggregates, which Dnet.Blazor does not have. Not ported.
- Evidence:
  - [GridAlgorithmEquivalenceTests](../../tests/Dnet.NetWasm.UnitTests/GridAlgorithmEquivalenceTests.cs), 4 new cases. Sorts now
    compare the rows' positions, so equal rows in another order fail; a stable sort in their place fails 12 cases. Other cases:
    - the number filter's rule, on doubles and floats at the edges of decimal's range, NaN, infinities, longs and texts;
    - the benchmark's salary filter;
    - a decimal column of 20,000 doubles with many equal values;
    - every sort type in both directions on random, sorted, reversed and organ-pipe orders.
  - [GridServicesTests](../../tests/Dnet.NetWasm.UnitTests/GridServicesTests.cs): a row node's group and span state keeps its
    values and resets with the node.
  - The unit suite passes, 345 tests. The solution builds with no warnings.
  - The grid's browser tests pass in Chromium and WebKit, 295 of 296. Firefox does not launch in this session's sandbox.

## Grid filtering while typing

- Timings in the AOT build showed the filter's costs: a call per row for walking the tree, `IndexOf(…, OrdinalIgnoreCase)`, and,
  when narrowing, reaching sparse rows through their nodes.
- Changes:
  - Filters, resets and flattening walk the rows in loops.
  - ASCII texts are searched with ASCII case folding, which gives `IndexOf`'s result.
  - The default filter narrows a stricter filter to the rows that passed, and searches their kept texts with one text filter.
- On the AOT 1,000,000 × 20 page, compared with `914af8d`, median ms including the 300 ms debounce:
  - filter: 424.6 to 370.4;
  - refine "Match" to "Match 9": 417.9 to 355.7;
  - update 1,000 rows: 90.8 to 78.7.

  See [performance](performance.md#filtering-while-typing-2026-12-08).
- Evidence:
  - [GridAlgorithmEquivalenceTests](../../tests/Dnet.NetWasm.UnitTests/GridAlgorithmEquivalenceTests.cs), 3 new cases:
    - 20,000 random text/filter pairs give the same result as `IndexOf(…, OrdinalIgnoreCase)`, with ASCII neighbours of letters and
      `ı`, `ſ`, Kelvin, `İ` and `ß`;
    - each narrowing step equals a full pass; with one text filter no row is read again, and less text tests every row;
    - grouped trees and other trees test every row.
  - The unit suite passes, 335 tests.
  - The grid browser tests pass in Chromium and WebKit. Firefox does not launch in this session's sandbox.

## Grid filtering, sorting and grouping

- Less work per row in the grid's update of the rows and in its services, with Dnet.Blazor's results. One flattened list replaces a
  list per node. The id index and selection keys are built only when needed. Advanced filters are prepared once per operation.
  Integers and ASCII text are compared without new strings. Grouping no longer uses a cache keyed by a string per row.
- On the AOT showcase with 1,000,000 × 20 rows, compared with `17f7497`, median ms:
  - update 1,000 rows: 282.2 to 89.6;
  - group: 409.7 to 222.5;
  - sort: 364.9 to 214.8;
  - filter: 465.7 to 423.9, including a 300 ms debounce.

  Scrolling is unchanged ([performance](performance.md#filtering-sorting-and-grouping-with-less-work-per-row-2026-12-08)).
- Evidence:
  - [GridAlgorithmEquivalenceTests](../../tests/Dnet.NetWasm.UnitTests/GridAlgorithmEquivalenceTests.cs), 5 cases in four cultures,
    compare the services with Dnet.Blazor's algorithm.
    - Two deliberate faults were caught: the negative-number shortcut in `sv-SE` (filters and sorts), and the ASCII text comparison
      on non-ASCII cells.
    - A collision case shows the grouping fix: rows whose hash codes collide get their own group.
  - The unit suite passes, 332 tests.
  - The grid browser tests pass in Chromium and WebKit (12). The Firefox case could not launch Firefox in this session's sandbox.

## Grid without rows, one signal per mounted cell

- As in Dnet.Blazor, the grid has no row element. Each zone's header grid and cell grid is the root of its `BlgHeader` or
  `BlgBody`, and the cells are its children; `BlgRow` and the `display: contents` hosts are gone
  ([ADR-0018](decisions/ADR-0018-grid-flat-cells.md)).
- On the published AOT showcase and the running Dnet.Blazor sample, the zones' DOM matches cell by cell on `/SortingExample`,
  `/MultipleRowSelectionExample`, `/GroupingExample`, `/RowSelectionExample`, `/CellTemplatesExample` and `/FilteringExample`. The
  comparison sorts attributes, maps boolean ARIA (ADR-0007) and leaves out Blazor's `_bl_` reference attributes. No zone has a child
  that is not a cell.
- Each mounted cell has its own signal; a refresh writes only the cells whose values changed. Plain zones compile to the template
  compiler's cloned cells with one binding function and delegated listeners each. Horizontal scrolling, column resizing and maximize
  no longer refresh cells. `SetRowDataAsync` keeps the nodes and mounted cells of rows whose stable key remains.
- Evidence:
  - [GridTests](../../tests/Dnet.NetWasm.UnitTests/GridTests.cs), 4 new cases, through `GridDiagnostics.CellUpdateCount`:
    - replacing 3 of 100 mounted rows' names writes 3 cells and keeps every other cell's element;
    - a click writes the 3 cells of the row it marks, and the next click 6;
    - horizontal scrolling writes none;
    - sliding a virtual window by two rows writes the 6 new cells and the cell that takes the initial focus.
  - The full unit suite passes, 318 tests.
  - Grid browser tests: 11 passed in Chromium and WebKit. The Firefox case could not launch Firefox in this session's sandbox
    (`sandbox_extension_issue_file_to_process … Operation not permitted`) and did not reach the page.
  - `BlazorParityTests`: the grid pages and the advanced filter panel in 4 themes, 32 cases, all passed.

## Large virtual grid scroll

- Measured the client-side AOT grid with 1 million rows and 20 columns. The
  [benchmark](performance.md#bounded-scroll-surface) records viewport coverage in each direction and checks
  the final cell by hit testing. [ADR-0017](decisions/ADR-0017-grid-scroll-surface.md) documents the physical
  surface and logical row mapping. The [browser regressions](../../tests/Dnet.NetWasm.BrowserTests/GridVirtualScrollTests.cs)
  exercise wheel and keyboard input, node identity across a page transition, ARIA and filtering from the end.

## 2026-12-07 (night) — CI passes on Linux, Firefox smoke run

- CI run [47886348196](https://github.com/ValdtechSSO/DnetNetWasmUI/actions/runs/47886348196) (push, `2f76f43`, Linux) passed every step:
  - styles, vendored files, forbidden APIs and localization catalogs;
  - build, and the API reference and guides being current;
  - 311 unit tests;
  - packages and the Minimal consumer, 177.1 KiB against the 180 KiB budget;
  - reproducible packages and dependency review;
  - browser tests: 225 passed and 284 skipped, the parity cases, which have no Blazor sample in CI;
  - the external consumer in Chromium and WebKit, and the size report.
- Firefox ran for the first time. `ShowcaseSmokeTests` loads all 43 routes in Firefox, Chromium and WebKit without errors, so B-06 is
  resolved for the smoke run. The interaction suites have not run in Firefox.
- The pull_request run of the same commit failed once: the NetWasm compiler threw a `NullReferenceException` while loading metadata
  (B-19). Its rerun built and passed the unit tests.
- Status notes now say what Firefox covered, instead of "not run".
- The push run of `03c1b52` passed as well. Its pull_request run lost 1 of 509 browser tests to `ENOSPC` while Chromium created its
  profile in `/tmp`: the runner had run out of disk. Each isolated restore brings the whole NetWasm toolchain (about 1.1 GB), on top of
  the NuGet cache, the three browsers and the AOT builds. The workflow now removes the runner's preinstalled toolchains that this job
  does not use, deletes Minimal's own package folder once it has been measured, and reports disk usage at the end.
- With that change, both runs of `c9d5e5f` (push [47898339366](https://github.com/ValdtechSSO/DnetNetWasmUI/actions/runs/47898339366)
  and pull_request [47898362115](https://github.com/ValdtechSSO/DnetNetWasmUI/actions/runs/47898362115)) passed every step: 311 unit tests,
  225 browser tests passed and 284 skipped, and the external consumer. Free disk on the runner went from 13 GB to 32 GB after the
  cleanup, and 28 GB were still free at the end.
- CI runs less often:
  - A push to the PR branch runs once, from `pull_request`; pushes trigger runs only on `main`.
  - Changes to `docs/migration` (except `compatibility.md`, which feeds `docs/llms-full.txt`), the README or `.vscode` start no run.
  - A new push cancels the run still going for the same PR.
  - `workflow_dispatch` runs any branch on demand.
- CI runs in parallel jobs:
  - checks: styles, generated files, the build, unit tests and dependency review;
  - packages: the Minimal budget, reproducible packs and the external consumer;
  - browser tests in three groups, balanced on local per-class times:
    1. the smoke test in Firefox and WebKit;
    2. the smoke test in Chromium, with overlays, the image editor and security;
    3. every other class, plus the size report.

  The third group takes every class the first two do not name, so a new test class needs no edit. Locally, the three filters split
  the suite exactly: 464 tests with no duplicate, the two left out being the external consumer's, which run in the packages job. Each
  job uses far less disk than the single job did, so the cleanup step was dropped; each still reports disk usage.
- First parallel run ([47912448232](https://github.com/ValdtechSSO/DnetNetWasmUI/actions/runs/47912448232)): all green in 13.2 minutes, down
  from 19.
  - The groups' tests took 3m32s, 3m39s and 2m37s.
  - The second group was the slowest job only because its runner downloaded WebKit's system packages at 473 kB/s (4m52s).
  - The image editor's tests, the only ones in that group that use WebKit, moved to the third group, so the second group installs
    Chromium alone.
- PR #1 was merged into `main` (`b376a9e`). Its last pull_request run took 10.5 minutes; the slowest jobs were the two that installed
  WebKit's system packages from the Ubuntu mirror.
- The browser groups and the external consumer now run in Playwright's image (`mcr.microsoft.com/playwright/dotnet:v1.61.0-noble`),
  which already holds the three browsers and their system packages, so no job downloads them any more.
  - `setup-dotnet` adds global.json's SDK, and `setup-python` adds the Python that serves the published apps.
  - The packages job stays on the runner: it uses `unzip`, which the image lacks. It no longer installs browsers.

## 2026-12-07 (night) — Branch pushed, PR opened, first CI run

- The branch was pushed to the private repository, with `main` as its default branch, and opened as
  [PR #1](https://github.com/ValdtechSSO/DnetNetWasmUI/pull/1).
- The first CI run (Linux) stopped at the localization check. From its own ICU, the runner generated a different
  `DnetCultureData.g.cs` from the committed one (B-17).
- By the owner's choice, the tables stay as committed. The generator gained `--strings-only`, which writes or checks only the string
  catalogs. CI uses it, and the full check runs locally. It was tested locally: both modes pass, and `--strings-only` still reports a
  stale catalog.
- The second run passed the build and the docs checks. 11 of 311 unit tests failed: `Date_formats_match_desktop_dotnet` compared the
  tables with the runner's own culture data. Its oracle is now .NET formatting with a culture clone that carries the table's patterns,
  names and designators. All 311 pass locally. When `f` is broken on purpose, all 15 cultures fail.

## 2026-12-07 (late evening) — FloatingDoubleList out of scope

- The owner decided that `DnetFloatingDoubleList` is not needed. The family is now `not-applicable` (it had been `pending`,
  deferred on 2026-12-06), and the implementation plan no longer lists it.
- Nothing is removed. The vendored stylesheet stays byte-identical (ADR-0002), and so do the localized strings and
  `ComponentType.FloatingDoubleList`, which come from Dnet.Blazor. The showcase menu keeps the sample's entry, so the shell's
  parity is unchanged; the entry opens the not-found page.
- Updated: status and matrix, prerelease.md (scope, gaps, next steps), compatibility.md, browser support, README and llms.

## 2026-12-07 (evening) — DnetVirtualize: virtualized Select, Autocomplete and List panels (B-13 resolved)

- `DnetVirtualize<TItem>` is public: a port of ASP.NET Core 11.0.0's `Virtualize<TItem>` (MIT) with the same parameters, types and
  algorithms. Its browser side is the `<dnet-virtualize>` element in `dnet.mjs`, which ports `Virtualize.ts` (ADR-0016). The MIT
  notice ships in the package (`THIRD-PARTY-NOTICES.md`).
- The Select, Autocomplete and List panels render through it with Dnet.Blazor's arguments, so B-13 is resolved. Their rows moved
  to `DnetSelectPanelItem`, `DnetAutocompletePanelItem` and `DnetListItem`, with the same markup.
- Compared with the running Dnet.Blazor sample (Playwright probes, Chromium 1280×900):
  - /Autocomplete: 14 of 217 rows at opening, and 14 after typing "an" with an after spacer for the other 60 matches. After
    scrolling 2000px and at the bottom: the same rows, fractional spacer heights, `scrollTop` and `scrollHeight`.
  - /List without pagination: 38 rows and an after spacer for 179.
  - /DoubleList: each move re-creates the lists, as the sample's `@key` does. Both apps show the new rows once the browser reports
    (570 and 522 ms in a throttled pane).
- Tests: [VirtualizeTests](../../tests/Dnet.NetWasm.UnitTests/VirtualizeTests.cs) (13), and the panels' unit tests through
  `VirtualizeHost`; all 311 unit tests pass.
- Browser tests: in the first full run against the AOT publish, 463 of 466 passed, every parity case included. The three failures
  expected every row in the DOM or read rows before the re-created list had reported. They now assert Dnet.Blazor's counts and
  wait for the rows. The second full run passed 466 of 466 (Chromium and WebKit).
- Parity: the overlay comparison no longer tolerates extra Autocomplete rows. All 92 overlay cases pass with equal row counts.
- External consumer: `/virtualize`, a new guide example with 10,000 rows, runs from the packages in Chromium and WebKit under the
  strict policy. It renders 41 rows (ASP.NET Core's 50px observer margin and 15 rows of overscan), and `ScrollToItemAsync(5000)`
  aligns the row with the top.
- Docs: compatibility.md (a new section; the panels' notes), blockers.md, the forms guide (with the example), browser support,
  prerelease.md, README, `docs/api` (new namespace page), llms files, status and matrix.
- Size: Minimal measures 177.1 KiB Brotli, up from 169.5. The extra 7.6 KiB is the new script, which Minimal publishes but never
  downloads. The owner raised the budget from 170 to 180 KiB, and the report still counts every published file
  (performance.md, note 11).

## 2026-12-07 — Select and grid parameter changes, parity reporting

- An open Select follows replacement options and header text. Multi-select refreshes its selection, and a single select with value-type items distinguishes an absent value from a matching zero.
- Replacing grid options updates the header, row cells, ARIA and selection handlers together. The public component signatures are preserved.
- Four regression cases failed on the previous implementation. All 298 unit tests passed after the fixes. [Select tests](../../tests/Dnet.NetWasm.UnitTests/SelectTests.cs) · [Grid tests](../../tests/Dnet.NetWasm.UnitTests/GridTests.cs)
- Release build passed with zero warnings. On the AOT publish, 9 Select and grid browser tests and 40 computed-style comparisons with the running Dnet.Blazor sample passed.
- xUnit records each unavailable parity comparison as skipped. In two separate runs (browser tests disabled, or enabled without the Blazor URL), the TRX contained 284 individually named skipped cases and their reasons. [Parity suite](../../tests/Dnet.NetWasm.BrowserTests/BlazorParityTests.cs)

## 2026-12-07 (night) — Phase 9: documentation, packages, external consumer, CI; prerelease 0.1.0-preview.1 (local)

The local, partial prerelease is ready: [prerelease.md](prerelease.md) lists what it holds, the evidence and every open gap. Nothing
is published. The decisions are in ADR-0015.

- Showcase: every page of the Blazor sample except `/FloatingDoubleList` (family pending, deferred) and
  `/ServerSideOperationsExample` (needs an API); all themes from the header; the code examples where the sample has them.
- Documentation:
  - guides in `docs/guide`: getting started, styling and themes, overlays, forms, localization, grid, image editor, and browsers,
    deployment and limitations;
  - their 18 code blocks come from `samples/Dnet.NetWasm.Examples` through `tools/docs-snippets.mjs`, so they compile and run;
  - `docs/api` generated from the assemblies and XML docs: 2,334 members on 100 pages;
  - `docs/llms.txt` and `docs/llms-full.txt` for agents;
  - `AGENTS.md` updated with the layout, the generated files and the new checks;
  - README, environment.md and the risk table updated.
- Packages:
  - metadata, READMEs, Photon's notices, symbols with SourceLink (checked in the PDB), deterministic contents;
  - `tools/check-reproducible-pack.sh`: 53 files in 6 packages identical across two clean builds.
- External consumer: `tools/check-external-consumer.sh` builds the examples outside the repository from the three packages. They
  pass in Chromium and WebKit under the strict Content Security Policy (`ExternalConsumerTests`), without console errors, failed
  requests or violations.
- Security: `SecurityTests` runs 10 showcase pages, with their overlays, the grid and the image editor with Photon, under the
  strict policy and Trusted Types. It found that the policy needs `img-src 'self' data: blob:`: Dnet's stylesheet draws 86 icons
  as `data:` SVGs. That policy is now the documented one.
- Guards: `check:forbidden-apis` (no Blazor, reflection, `dynamic` or expression compilation in `src`; probe-tested), `check:third-party`,
  `size-report.mjs --budget 170` in `tools/check-package.sh`.
- CI (`.github/workflows/build-test.yml`) runs every gate:
  - styles, third-party files, forbidden APIs, localization tables;
  - build, API reference, guides, llms;
  - unit tests;
  - packages with the Minimal budget, reproducibility, dependency review;
  - browsers with Firefox, the external consumer, sizes;
  - an optional parity job against DnetBlazor at the vendored commit.

  The workflow file is valid YAML. It has not run, because nothing is pushed, and its dependency review queries nuget.org and npm,
  so it was not run locally.
- Final runs:
  - `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings.
  - Unit tests: **294/294**.
  - Every static check passes: 98 vendored styles, Photon, forbidden APIs, `lint:css` with 0 violations, contrast, localization
    tables, API reference, guides and llms.
  - Packages: Minimal 169.5 KiB, under its 170 KiB budget; reproducible; the external consumer passes 2/2.
  - Full browser suite: **466/466** in 16 min 41 s (with the 10 `SecurityTests`; `ExternalConsumerTests` only runs through `tools/check-external-consumer.sh`, which passed separately).
- Still open (prerelease.md): Firefox (B-06), Linux goldens (B-04), `DnetFloatingDoubleList`, B-13/B-14/B-15/B-17/B-18, the
  repeated-run performance protocol, and the owner's decisions on publishing and the NetWasm licence.

## 2026-12-07 (night) — Phase 8: ImageEditor implemented; Photon in its own package, loaded on demand

`DnetImageEditor`, its dialog `ImageEditorContent` and `ImageEditorTooltipText` are ported. ImageEditor is `implemented-unverified`.

- Components, models and services in `Dnet.NetWasm`, in `.nwui` with Dnet.Blazor's markup, for both targets.
- The browser side is a new `net10.0-netwasm` package, `Dnet.NetWasm.ImageEditor` (ADR-0014):
  - `ImageEditorBrowser` implements the new `IImageEditorBrowser` with `[JSImport]`;
  - `dnet-image-editor.mjs` is generated from Dnet.Blazor's `dnet-image-editor.js`; the editor functions are unchanged, only the
    interop differs. The image enters as a view of the stream's buffer and leaves as a byte array: no base64, one copy each way.
  - Photon 0.3.3 is vendored unchanged from its npm package and served only. The module imports it when an editor opens a
    picture, as Dnet.Blazor does.
  - Apps register it with `AddDnetImageEditor()`. Without it the dialog shows its initialization error.
- Comparison with the running sample, with the same steps in both apps, in English and Spanish:
  - Dialog DOM: identical except the empty `style=""`/`id=""` Blazor writes on chips and number fields (Chip and InputNumber ports).
  - Behaviour, step by step: open, ratios, fields, drag, two resizes, zoom out/in, rotate, flip, crop, ratio after crop, reset,
    tooltip, rotate and ratio, apply. Every step gives the same canvas sizes, pixel checksums, crop geometry, fields, badge,
    preview, caption and the same applied image.
  - The one difference found (clicking the selected Free chip unselected it) is fixed: the port now sets the chips after each
    ratio change, as Blazor's re-render does.
- The sample's `/ImageEditor` page is ported. The file input and the logo fetch use two functions of `showcase.mjs`; the page's
  stylesheet and the logo are vendored by the sync tool.
- Tests:
  - unit: `ImageEditorTests` (20), against a recorded browser;
  - browser: `ImageEditorTests`. Dnet.Blazor's showcase test runs in 5 combinations, including WebKit. The other tests cover
    gestures and tools in Chromium and WebKit, Photon's lazy download and resample output, and 50 edit cycles;
  - computed-style parity of the page and of the dialog, in four themes;
  - smoke tests in Chromium and WebKit.
- Phase 8 gate:
  - Real function and checked output: applied results decode with the expected sizes; unchanged images return their own
    bytes; a quarter turn's pixels are checked; Photon's PNG, JPEG and WebP resamples decode.
  - Lazy loading shown on the network: no Photon request before an editor opens a picture.
  - Memory over 50 edit cycles: nodes and listeners constant, JS heap 4.3 → 4.8 → 4.9 MiB (performance.md).
- Final runs:
  - `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings.
  - Unit tests: **294/294**.
  - Styles: 98 vendored files match; `lint:css` reports 0 violations.
  - Full browser suite, Chromium with WebKit smoke, Blazor sample at `127.0.0.1:5101`: **454/454** in 16 min 38 s; after the last change (signal writes after `await` batched), the editor's 19 browser tests again on the new publish: 19/19.
- Sizes:
  - Minimal unchanged: 169.5 KiB (wasm 64.0 KiB). The editor's script and Photon are not in its packages.
  - Showcase 1818.2 KiB Brotli published, of which 524.1 KiB is Photon, downloaded on demand. Its start-up download is 1294.1 KiB
    (+54.5 KiB; wasm 894.5 KiB).
  - `tools/check-package.sh` packs the three packages and the Minimal consumer works.
- Not done:
  - Two editors open at the same time: the sample cannot show it. Each dialog keys its browser state by its own id, as in
    Dnet.Blazor.
  - The export cap through the editor (`MaxOutputDimension`): the sample never sets it. Photon's resample is tested directly
    from the served files.
  - Firefox (B-06) and the Linux goldens (B-04).

## 2026-12-07 (night) — Phase 7: Grid implemented, with its eight client-side sample pages

`BlgGrid` and its header, body, rows and advanced filter are ported. Grid and Paginator are `implemented-unverified`. Virtualize is
`not-applicable`: Dnet.Blazor marks that copy obsolete and does not use it (see the matrix).

- Model and algorithms first, unchanged (no reflection upstream): columns, options, rows, the row tree, simple and advanced
  filters, sorting, grouping, the layout snapshot.
- Components in `.nwui` (ADR-0013):
  - `display: contents` hosts for the header, body and row cells, which Dnet.Blazor renders straight into the zones' CSS grids;
  - one version signal for `ActiveRender`/`StateHasChanged`;
  - rows keyed by Dnet.Blazor's `RenderKey`.
- `<dnet-blgrid-behaviors>` in `dnet.mjs` ports `blg-interop.js`:
  - row hover and keyboard navigation;
  - Escape on a maximized grid;
  - touch and wheel horizontal scrolling;
  - header measurement;
  - the virtualization observers.

  It reports to the grid with `change` events, the ADR-0012 pattern.
- The components are net10.0 only: their date filters use `DnetDatePicker` (ADR-0011). The model builds for both targets.
- Sample pages:
  - Ported: `/BlGrid`, `/FilteringExample`, `/RowSelectionExample`, `/MultipleRowSelectionExample`, `/AdvancedFilteringExample`,
    `/GroupingExample`, `/CellTemplatesExample` and `/SortingExample`, with the sample's custom cell components.
  - The home page now sends the browser to `/BlGrid`, as the sample's Index does.
  - `/ServerSideOperationsExample` is not ported: it needs an API the client sample does not host.
- Comparison with the running sample:
  - DOM of the seven deterministic pages: identical except ADR-0007 ARIA tokens and the paginator's text-node split. The filter
    fields now carry `valid`/`modified valid` as Dnet.Blazor's EditForm gives them.
  - Behaviour, step by step: selection, select-all, the advanced filter and its reset, sorting, simple filters, grouping,
    collapse-all, click selection, virtual scrolling and paging, maximize with Escape, horizontal scrolling and hover. Every step is
    identical.
- Tests:
  - unit: `GridServicesTests` (9) and `GridTests` (24), Dnet.Blazor's grid unit tests adapted;
  - browser: `GridPagesTests`;
  - computed-style parity of the seven pages and of the advanced filter panel, in four themes;
  - smoke tests of the eight pages.
- Final runs:
  - `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings.
  - Unit tests: **274/274**.
  - Styles: 96 vendored files match; `lint:css` reports 0 violations.
  - Full browser suite, Chromium with WebKit smoke, Blazor sample at `127.0.0.1:5101`: **435/435** in 15 min 31 s.
- Sizes:
  - Showcase 1239.6 KiB Brotli (+80.3 KiB; wasm 850.0 KiB).
  - Minimal 169.5 KiB, 0.5 KiB under the budget. Its wasm is unchanged; the served-but-unloaded `dnet-blgrid.js` adds 3.4 KiB to the
    report.
  - `tools/check-package.sh`: the package carries the script, and the Minimal consumer works in the browser.
- Not done:
  - Benchmarks of 1k/10k/100k rows against the same scenario in Dnet.Blazor (Phase 7 step 7). The Blazor sample has no such page,
    and the original must not be changed.
  - Firefox (B-06) and the Linux goldens (B-04).

## 2026-12-07 (night) — Phase 6: AdminLayout implemented; the showcase shell is the sample's MainLayout

AdminLayout is ported, and the showcase's shell is now the sample's MainLayout on it. AdminLayout is
`implemented-unverified`; Phase 6 has no family left.

- Components:
  - `DesktopLayout`, `DesktopHeader`, `DesktopContent`, `DesktopFooter`, `DesktopLeftColumn`, `DesktopRightColumn`;
  - `DesktopNavigation`, `DesktopNavigationMenu`, `DesktopMinifyMenu`;
  - `MenuTree`, `MenuTreeLink`, `MenuTreeLinkHelper`, `NavigationMenu`;
  - the message service `IThemeMessageService<ThemeConfigData>`, registered by `AddDnet()`.
- The minified state is kept in `localStorage["DnetBlazor"]` in Dnet.Blazor's format, through a
  `<dnet-local-storage>` element in `dnet.mjs` (ADR-0012).
- The showcase shell ports MainLayout:
  - the same menu;
  - the header's language and theme buttons with their connected panels (`HeaderPreferencePanel`, `HeaderThemeIcon`);
  - the footer, the spinner and the overlay container in the same places;
  - the preferences written back into the address after each navigation (`syncPreferencesUrl`);
  - `dnet.theme`/`dnet.language` stored as JSON, as the sample's `dnetinterop` does.
- Step-by-step DOM comparison with the running sample. Every step is identical except the product name and version:
  - load;
  - open the BlGrid group;
  - minify;
  - click a group while minified;
  - the flyout on hover, with its position;
  - reload with the stored state;
  - unminify;
  - navigate;
  - a 500px window with the header's menu button, the close button and a link.
- Upstream behaviour kept and documented: a layout message closes every group's toggle, while on desktop-wide windows
  the group's children stay open.
- Sample styles now cascade with Razor's scope weight: `tools/sync-upstream-css.mjs` puts `:not([b-scope])` where
  Razor puts `[b-xxxx]` (ADR-0012). This made the header panel's check mark 16px, as in the sample. The same tool now
  unescapes `@@media` in the Badge and Slider inline styles, whose narrow-screen rules were dropped before.
- Tests:
  - unit: `AdminLayoutTests`, 9 cases;
  - browser: `AdminLayoutTests` (Chromium and WebKit, narrow window);
  - browser: `HeaderPreferencesTests`, ported from Dnet.Blazor (header at 1440/390 px in light and dark, first visit,
    preferences in the address);
  - shell parity in five states × four themes;
  - the header panels' parity in four themes.
  - Badge, Localization and Theming tests now use the header panels.
- Final runs:
  - `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings.
  - Unit tests: **241/241**.
  - Styles: 96 vendored files match the manifest (the sample's `MainLayout.razor.css` and
    `HeaderPreferencePanel.razor.css` added, the page stylesheets rewritten with the scope weight); `lint:css` reports
    0 violations.
  - Full browser suite, Chromium with WebKit smoke, Blazor sample at `127.0.0.1:5101`: **379/380** in 14 min 12 s,
    with the scope rewrite in place and no other parity difference.
    - The one failure was `DynamicStepperTests` at a 700px window. Beside the dashboard's column, three stages fit
      there, in the Blazor sample as in the showcase (checked); the old shell had no column.
    - The test now uses a 1200px window, where both show five, and passes. Smoke, AdminLayout, header and
      DynamicStepper tests rerun on the final publish: **80/80**.
- Sizes:
  - Showcase 1159.3 KiB Brotli, wasm 773.3 KiB.
  - Minimal 166.1 KiB (+0.8 KiB for `dnet-admin-layout.js`), under the 170 KiB budget.
  - `tools/check-package.sh`: the package carries the new script, and the Minimal consumer works in the browser
    (2 clicks → "2", no console errors).
- Debugging note: after a repack with the same version, a reused MSBuild node kept the previous package's generated
  asset list, so Minimal published `dnet.mjs` without the new script. `tools/check-package.sh` now shuts the build
  servers down before publishing.

## 2026-12-07 (night) — Phase 6: /theming, Theme implemented

The sample's /theming page, the theme studio, is ported. Theme is `implemented-unverified`.

- The studio's browser functions come from the sample's `theming-playground.js` and are in the showcase's
  `showcase.mjs`: reading the document's theme settings, overriding `--dnet-sys-primary`, `--dnet-sys-space-unit`
  and `--dnet-btn-radius` on `<html>`, and the clipboard.
- The header and the studio share `ShowcaseTheme`, where the sample watches `data-dnet-theme`.
- Step-by-step comparison with the running sample: the same studio state, CSS, buttons and statuses through:
  - the theme select;
  - a preset;
  - density;
  - shape;
  - copy (which fails the same way in both headless browsers, without clipboard permission);
  - the preview's Save and Cancel;
  - reset.

  The markup is identical except for the router's heading `tabindex` and a Razor text-node split.
- Browser tests: **11/11**:
  - the flow (studio select, overrides, reset, the header's selector, the nested dark scope);
  - smoke in Chromium and WebKit;
  - page parity in four themes;
  - parity of the theme select's panel in four themes.
- Styles: 94 files identical (the sample's `Theming.razor.css` added).
- Full browser suite, Chromium with WebKit smoke, Blazor sample at `127.0.0.1:5101`: **343/343** in 11 min 11 s.

## 2026-12-07 (night) — B-18 resolved for the showcase: local dates

NetWasm apps compute dates in UTC unless they ship time zone data and pass `TZ`. The user chose a selection of
zones over all of them, after these measurements:

- all 598 zones: 1.84 MiB Brotli, 12.1 MiB gzip, 38.8 MiB raw;
- ten zones: 177.6 KiB Brotli, 1.0 MiB gzip, 3.2 MiB raw.

Changes:

- `samples/Dnet.NetWasm.Showcase` lists ten `NetWasmTimeZone` items: Madrid, London, New York, Los Angeles,
  Mexico City, Bogotá, Lima, Santiago, Buenos Aires, and Kiritimati for the test.
- `wwwroot/app.mjs` opens the program with `environment: { TZ }`, taken from
  `Intl.DateTimeFormat().resolvedOptions().timeZone`. A zone outside the data falls back to UTC with a console
  warning.

Evidence:

- Checked by hand on the AOT publish at 00:47 UTC: Los Angeles shows 6/12 (local; it showed UTC's 7/12 before),
  Kiritimati and UTC show 7/12, and Honolulu (not shipped) falls back to UTC. A UTC browser downloads no zone data.
- `TimeZoneTests` (browser): 3 cases, Los Angeles, Kiritimati, and Honolulu's fallback, with the zone emulated so
  they run at any hour. 3/3 with the fix; without it the Los Angeles case fails.
- Showcase 1124.2 KiB Brotli, 177.6 KiB of it the zone data. The library and the Minimal sample are unchanged.
- Full browser suite with the zone data, Chromium with WebKit smoke, Blazor sample at `127.0.0.1:5101`: **332/332** in 10 min 39 s.

## 2026-12-07 (01:15) — Full runs after UTC midnight

- The 19 date cases that failed inside the B-18 window, rerun at 01:01 CET (after UTC midnight): **21/21**. The
  filter also matched the two /DatePicker smoke cases. Their only cause was B-18.
- Full browser suite on the latest publish (31 sample pages), Chromium with WebKit smoke, Blazor sample at
  `127.0.0.1:5101`: **328/329** in 10 min 45 s.
  - The failure was the /DoubleList drag: the four new navigation links make the header taller, and Playwright's
    `DragToAsync` scrolled the page between pressing on the row and moving it, so the drag started on the next row.
  - With a taller viewport for that test it passes 3/3, which makes it **329/329**. DnetList itself did not change.
- Unit tests: **232/232**. `dotnet build DnetNetWasm.slnx`: 0 warnings. Vendored styles: 93 files identical.
  CSS lint: 0 violations. Showcase 936.3 KiB Brotli.

## 2026-12-07 (night, later still) — Sample: /Localization

The sample's /Localization page is ported: PickLists, the date and time pickers, a spoiler, a notification and
custom wording, all following the language chosen in the header.

- Step-by-step comparison with the running sample, in English and Spanish: the same DOM and texts on the page,
  in the date panel, the touch time dialog and the notification. Only Razor text-node splits differ.
- Browser tests: **15/15**:
  - the flow (switching language with the calendar open, then the time dialog and a notification);
  - smoke in Chromium and WebKit;
  - page parity in four themes;
  - parity of the date panel and the touch time dialog in four themes.

## 2026-12-07 (night, later still) — Phase 6: DnetThemeScope (in progress)

`DnetThemeScope` is ported, and the six ported components that open overlays now give their panes the scope's
theme, as Dnet.Blazor does. Unit test: the scope's markup, an overlay opened inside it, and a later theme change.
Theme stays `in-progress`: the sample's /theming page needs the sample's theming script in the showcase.

## 2026-12-07 (night, later still) — Phase 6: Tree and /Tree

`DnetTree<TNode>`, `DnetTreeNode<TNode>` and `TreeNodeModel<TNode>` are ported in `.nwui`, with unit tests, the sample's
/Tree page, a step-by-step probe against the running sample, browser tests and computed-style parity. Tree is
`implemented-unverified`.

- Unit tests: 4 new. Dnet.Blazor has no tree tests; the cases come from its source and the sample:
  - expansion by chevron and arrows;
  - the active node;
  - branch selection with the reported items;
  - rebuilds.
- Step-by-step comparison: **9 of 9 observed states identical** in items, active node, checked boxes and
  statuses. Only the ARIA tokens differ, per ADR-0007.
- Browser tests: the /Tree flow, smoke in Chromium and WebKit, and parity in four themes, **7/7**.
- Styles: 93 files identical (the sample's `Tree.razor.css` added).
- The node renders its children with its own generic tag (`<DnetTreeNode TNode="TNode">`). The template generator
  finds generic components in the library's own compilation (unlike consuming apps, B-14).

## 2026-12-07 (night, later still) — Phase 5 sample: /Forms

The sample's /Forms page is ported. With the date and time pickers in place, every control it uses exists:
- contact details (text, autocomplete, a dependent email, a select);
- dates and values (date picker, native date, numbers);
- an address text area;
- the field appearance switch;
- the reference gallery.

Its Person rules are explicit validators (ADR-0009).

Runs:

- Step-by-step comparison with the running sample: the same DOM, field classes and messages through:
  - the appearance switch;
  - clearing the last name (email disabled, required message);
  - an invalid email;
  - choosing a gender;
  - an age out of range;
  - clearing the address.

  The only differences are documented ones:
  - the heading's router `tabindex`;
  - Razor text nodes in the character counters;
  - Blazor's virtualization spacers in the select list (B-13);
  - `aria-expanded="false"` on the autocomplete (ADR-0007);
  - the departure day, a day behind inside the B-18 window.
- Browser tests: the /Forms flow, smoke in Chromium and WebKit, and parity with the form selectors in four themes,
  **7/7**.
- Styles: 92 files identical (the sample's `Forms.razor.css` added).

## 2026-12-07 (night, later) — Phase 6: DynamicStepper and /DynamicStepper

`DnetDynamicStepper` and `DnetDynamicStep` are ported in `.nwui` with unit tests, the sample's /DynamicStepper page,
a step-by-step probe against the running sample, browser tests and computed-style parity. DynamicStepper is
`implemented-unverified`.

Runs:

- Unit tests: **227/227** (3 new). Dnet.Blazor has no DynamicStepper tests; the cases come from its source and
  the sample:
  - the window and its sliding;
  - the buttons and locking;
  - the narrow step width;
  - linear navigation and a header template.
- Browser tests against the AOT publish: the /DynamicStepper flow, smoke in Chromium and WebKit, and parity in
  four themes, **7/7**.
- Step-by-step comparison with the running sample at 1280 and 700 px: **14 of 14 observed states identical**
  (6 and 5 visible steps). The only difference is Razor's whitespace between grid and flex items.
- Styles: 91 files identical (the sample's `DynamicStepper.razor.css` added). CSS lint: 0 violations. Showcase
  916.2 KiB Brotli (29 pages).

Finding: measuring the window inside a resize observer callback and applying it there made WebKit report a
ResizeObserver loop (caught by the smoke test). The window is now applied on the next task, as Dnet.Blazor
applies it after its interop call.

## 2026-12-07 (night) — Phase 5: TimePicker and /TimePicker

`DnetTimePicker`, `DnetTimePickerPanel` and `DnetTimePickerDial` are ported in `.nwui` (net10.0 build, ADR-0011),
with unit tests, the sample's /TimePicker page, a step-by-step probe against the running sample, browser tests
and computed-style parity. TimePicker is `implemented-unverified`.

Runs:

- Unit tests: **224/224** (12 new). They port Dnet.Blazor's TimePickerTests and the time cases of its
  DateTimeLocalizationTests, and add list keyboard navigation.
- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **274/293** in 9 min 54 s. All 20 TimePicker tests pass. The 19 failures are the date cases of /DatePicker and /InputText, run inside the B-18 window (00:14–00:24 CET); the next entry reruns them. The 20
  new tests are:
  - the dials flow and the lists, typing and clearing flow (2);
  - smoke in Chromium and WebKit (2);
  - page parity in four themes (4);
  - parity of the 24-hour dial, the 12-hour dial and the list in four themes (12).
- Step-by-step comparison with the running sample, in English and Spanish:
  - both dials, with the arc and the keyboard;
  - the list opened on focus, at the same scroll position (672 px), and chosen with the keyboard;
  - a time outside business hours kept as text;
  - curated departures;
  - the 12-hour list;
  - backdrop close;
  - clear.

  All give the same DOM and texts. The only differences are Razor's whitespace between the dial's flex items,
  and the space inside the Spanish AM/PM designators (B-17).
- `dotnet build`: 0 warnings for both targets. Showcase 909.0 KiB Brotli (28 pages).

Findings and decisions:

- **B-17.** The culture tables come from the build machine's ICU. Blazor WebAssembly's older ICU writes
  `a.\u00A0m.` where the tables have `a.\u202Fm.`.
- **B-18.** NetWasm apps compute dates in UTC unless they ship time zone data, so between local and UTC
  midnight "today" in the port is a day behind Dnet.Blazor. The /DatePicker overlay parity cases fail inside that
  window; this run started inside it.
- **Overlay parity runner:** it now parks the pointer after a click. Otherwise each app's trigger position left a
  different dial number hovered.
- **Connected panes:** Dnet.Blazor also leaves `PanelStyle` off connected panes; the dialogs get it.

## 2026-12-06 (night) — Phase 5: date pickers, week pickers and /DatePicker

Ported in `.nwui` with unit tests, the sample's /DatePicker page, a step-by-step probe against the running sample,
browser tests and computed-style parity:

- `DnetCalendar`, `DnetDatePicker`, `DnetDatePickerPanel`, `DnetDateRangePicker` and their models (net10.0 build,
  ADR-0011);
- `DnetDatePickerWeek`, `DnetDatePickerWeekPanel` and `DnetDatePickerWeekRaw` (both builds).

DatePicker, DatePickerWeek and DatePickerWeekRaw are `implemented-unverified`.

Runs:

- Unit tests: **212/212** (25 new cases): calendar (5), date picker (6), range picker (3), week picker and panel (7),
  week raw calendar (3).
- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **273/273** in 8 min 46 s. The 20
  new tests are:
  - the date and range pickers flow and the week pickers flow (2);
  - smoke in Chromium and WebKit (2);
  - page parity in four themes (4);
  - parity of the date, range and week panels in four themes (12).
- Step-by-step comparison with the running sample, in English and Spanish: the same DOM and texts through
  typing, a date after the maximum, a pick, the format buttons, clear, a range with Apply, the inline calendar,
  and the week panel's filter, hover, months, years, Reset and backdrop close. The only differences are the
  sample shell's generated card ids, a `tabindex` its router adds to the heading, and Razor splitting
  `DEC 2026` into two text nodes.
- `dotnet build`: 0 warnings for both targets. Styles: 90 files identical (the sample's `DatePicker.razor.css`
  added). CSS lint: 0 violations. Showcase 878.8 KiB Brotli (27 pages).

Findings and decisions:

- The sample's format buttons change `DnetDatePicker.Format` while the page is open, so `Format` is now a
  reactive prop. A new format applies to the next date written or typed, as in Dnet.Blazor.
- `IOverlayService.RequestConfigurationUpdate` now refreshes the pane's ARIA names. The week picker relies on
  this to translate its open panel, as Dnet.Blazor re-renders the pane.
- Dnet.Blazor's week grid numbers the leading days of the previous month backwards, so the sample's
  `DayIndex == 0` filter disables the last day before the 1st. The port keeps it; both apps behave alike.
- The week picker writes the current week into an empty value while it is built, and `UpdateValue` writes a
  week, as in Dnet.Blazor. They come from code, so they raise no `ValueChanged`. Dnet.Blazor raises it, and
  twice per pick; the port raises it once per pick.
- `DnetDatePickerWeekRaw` regains the public helpers Dnet.Blazor exposes (`Days`, `GetWeekDays`,
  `SelectWeekDays`, `GetWeekInterval`).

## 2026-12-06 (night) — Decision: the library also targets net10.0 (ADR-0011)

The user decided on B-16: `Dnet.NetWasm` multi-targets `netstandard2.1;net10.0`, so the date and time pickers
keep Dnet.Blazor's `DateOnly`/`TimeOnly` API. The pickers will exist in the `net10.0` build only.

Why not `net11.0`: NetWasm.Sdk 0.16 apps are `net10.0-netwasm` and NwUi 0.19 ships no `net11.0` build, so NwUi
apps could not reference a `net11.0` library. A `net11.0` target waits for `net11.0-netwasm`.

Verification of the change, before any picker was added:

- The package carries `lib/netstandard2.1` and `lib/net10.0`. `samples/Dnet.NetWasm.Minimal` resolves
  `lib/net10.0` and stays at 165.3 KiB Brotli.
- Unit tests: 187/187.
- Browser tests with Blazor parity (Chromium, WebKit smoke): 253/253 in 8 min 14 s.
- `dotnet build`: 0 warnings for both targets.

DatePicker and TimePicker are `pending` again; B-16 is resolved.

## 2026-12-06 (night) — FloatingDoubleList deferred, date/time pickers blocked (B-16), Stepper ported

At the user's request FloatingDoubleList is deferred. The remaining Phase 5 pickers (`DnetDatePicker`,
`DnetDateRangePicker`, `DnetCalendar`, `DnetTimePicker`) take `DateOnly`/`TimeOnly`, which the `netstandard2.1`
library lacks. They are `blocked` until the target framework is decided (B-16: multi-target `net10.0`, or adapt
to `DateTime`/`TimeSpan`). Work continued with Phase 6, which does not depend on that decision.

`DnetStepper` and `DnetStep` are ported in `.nwui` with unit tests, the sample's /Stepper page, browser tests and
computed-style parity. Stepper is `implemented-unverified`.

Runs:

- Unit tests: **187/187** (4 new). Dnet.Blazor has no stepper tests; the cases come from its source:
  - headers, lines and content;
  - vertical layout;
  - linear rules and `GoToStep`;
  - header templates, order, the initial step and a reactive label.
- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **253/253** in 8 min
  9 s. The 7 new tests are the /Stepper flow (1), which also passes in WebKit; smoke in Chromium and WebKit
  (2); and parity in four themes (4).
- Step-by-step comparison with the running sample: **21 of 21 observed states identical**. The only
  difference is Razor's whitespace between elements, which is invisible in the flex headers.
- `dotnet build`: 0 warnings. Styles: 89 files identical (the sample's `Stepper.razor.css` added). CSS lint:
  0 violations. Showcase 814.6 KiB Brotli.

Findings and decisions:

- Dnet.Blazor renders the steps as a sibling after the stepper, and inserts the selected content without a
  wrapper. The port uses `display: contents` hosts for both, which create no box.

## 2026-12-06 (night) — Phase 5: PickList

Ported with unit tests, the sample's /PickList page and its controlled-input probe
(/PickList/controlled-rejection), browser tests and computed-style parity: `PickList<TItem, TKey>`, its items
provider types and `PickListStrings`, authored in `.nwui`. PickList is `implemented-unverified`.

Runs:

- Unit tests: **183/183**. The 15 new tests are Dnet.Blazor's PickListTests cases on the port: search,
  toggles that report a new set, rejected changes, "Select page", "Clear", the provider's counts, a stale
  request, page size, duplicate keys, empty versus no results, strings and configuration errors.
- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **246/246** in 7 min
  57 s. The 12 new tests are:
  - the PickList and probe flows (2), which also pass in WebKit;
  - smoke for /PickList in Chromium and WebKit (2);
  - parity for /PickList and the probe in four themes (8).
- Step-by-step comparison with the running sample: **61 of 61 observed states identical**.
  - The steps covered three PickLists (local, provider, localized), plus the rejected, accepted and
    internal controlled inputs of the probe.
  - One difference was fixed before that run: the cards' summaries lacked the whitespace between spans that
    Razor leaves.
- `dotnet build`: 0 warnings. Styles: 88 files identical (the sample's `PickList.razor.css` added). CSS lint:
  0 violations. Showcase 805.1 KiB Brotli (26 routes).

Findings and decisions:

- **Selection.** Dnet.Blazor's selection is parent-owned and requires `SelectedKeysChanged`, with rejected
  changes recreating the switches. The port keeps that shape (`Prop<ISet<TKey>>` + required callback)
  rather than the library's `Signal` + `ValueChanged` convention, so a parent can reject a change, as the
  probe page does.
- **Keys type.** `IReadOnlySet<T>` does not exist in netstandard2.1, so keys are an `ISet<TKey>`; the
  component never changes the set it is given.
- **Provider errors.** They are rethrown instead of being lost in a discarded task. A provider that answers
  synchronously fails during the build, as Dnet.Blazor's render does.
- **Showcase localizer.** The showcase's `SampleLocalizer` gained the sample's `Message`: composed messages
  such as "2 teams selected" are matched against the catalog's templates and formatted in the selected
  language, without `System.Text.RegularExpressions`. `Display` of a text now uses it, as in the sample.

## 2026-12-06 (night) — Decision: Minimal size budget 170 KiB

The proposed 165 KiB budget for `samples/Dnet.NetWasm.Minimal` is replaced by an approved **170 KiB**. The
`.nwui` rewrite added NetWasm.UI's template runtime (+3.9 KiB of wasm) and brought Minimal to 165.3 KiB
(performance.md, note 4). The 5 %/10 KiB alert threshold still applies to every scenario.

## 2026-12-06 (night, later still) — Phase 5: /DoubleList, List family complete

The sample's second List page is ported: two connected `DnetList`s that build a project team (assign, return,
click-to-move with the fade, drag and drop between the lists, options, reset). With /List and /DoubleList
both ported, List is `implemented-unverified`.

Runs:

- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **234/234** in 7 min
  38 s. The 7 new tests are the /DoubleList flow (1), smoke in Chromium and WebKit (2), and parity in four
  themes (4). The List and DoubleList interaction tests also pass in WebKit.
- Step-by-step comparison with the running sample: **42 of 42 observed states identical**, drag and drop
  included.
  - One difference was found and fixed before that run: the footer's metrics lacked the whitespace that
    Razor leaves between the spans. It is invisible in the flex layout but part of the accessible text.
- Styles: 87 files identical (the sample's `DoubleList.razor.css` added). Unit tests: 168/168 (unchanged).

## 2026-12-06 (night, later) — Phase 5, batch 3: DnetList and DnetPaginator

Ported with unit tests, the sample's /List page, browser tests and computed-style parity:

- `DnetList<TItem>`, with `ListOptions<TItem>`, `RowNode<TItem>` and `DnetListDragAndDropService<TItem>`;
- `DnetPaginator`, with `IPaginator`/`Paginator` and the search models.

Both are authored in `.nwui` (ADR-0010). List is `in-progress`: its second sample, /DoubleList, comes next.
Paginator is `in-progress`: its own sample is the Grid's (Phase 7).

Runs:

- Unit tests: **168/168** (11 new: 7 List, 4 Paginator).
- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **227/227** in 7 min
  18 s. The 8 new tests are /List interactions (2), smoke in Chromium and WebKit (2), and parity in four
  themes (4).
- Step-by-step comparison with the running sample through Playwright: **60 of 60 observed states identical**.
  The steps covered selection, select-all, paging, the sort cycle, searching "ar" (42 results), clearing,
  item-content clicks and option changes.
  - The only difference: with pagination off, the sample virtualizes its 217 rows (38–39 in the DOM), while
    the port renders all of them (B-13).
- `dotnet build`: 0 warnings. Styles: 86 files identical (the sample's `List.razor.css` added). CSS lint: 0
  violations. Showcase 758.8 KiB Brotli (24 pages).

Findings and decisions:

- Dnet.Blazor's sort comparer is descending only for `Descending`, so the third header click ("unsorted")
  sorts ascending again. The port keeps that, and both apps show the same order.
- Dnet.Blazor registers `DnetListDragAndDropService<>` as an open generic. NetWasm.UI's AOT container has
  none, so lists use the app's registered instance, or one shared per item type.
- The sample's contacts now carry `isActive`, which /List disables.

## 2026-12-06 (late night, later) — Components rewritten as `.nwui` templates (ADR-0010)

On request, every library component moved from hand-written `Build()` markup to a `.nwui` template with a
code-behind partial. There is one commit per family:

- Button, Badge, Skeleton, Spinner, SlideToggle, Timeline, Chips, Spoiler, ExpansionPanel, Tabs, PillTabs,
  Checkbox, Radio and Slider;
- the dialog, tooltip and panel containers, Toast, and the Overlay container;
- FormField, the inputs and PropertyDisplay;
- Select and Autocomplete.

`DnetOverlay`'s host row stays a C# builder, because each row owns per-row state. Statuses are unchanged.

Runs:

- Unit tests: **157/157**: the 156 existing tests pass unchanged, plus `ConsumerTemplateTests`, an app
  template that uses Dnet components as tags.
- Browser tests against the AOT publish, with the Blazor sample at `127.0.0.1:5101`: **219/219** in 7 min
  12 s (Chromium, plus WebKit for smoke). Firefox was excluded with `DNET_NETWASM_SMOKE_BROWSERS`, as before
  (B-06).
- `dotnet build` of the solution: 0 warnings. Upstream styles check: 85 files identical. CSS lint: 0
  violations.
- `check-package.sh`: Minimal **165.3 KiB** Brotli, up from 161.4 KiB (measured at `ed4ac13` with the same
  script). That is +3.9 KiB of wasm for NetWasm.UI's template runtime, 0.3 KiB over the proposed 165 KiB
  budget (performance.md, note 4). The showcase is 737.6 KiB.

Findings and decisions:

- **Inheritance.** A NetWasm.UI 0.19 template always derives from `Component`, and the generator emits
  public classes only. So `DnetInputBase<TValue>` became the internal `DnetInputCore<TValue>`, which the
  inputs compose. The inputs keep all their members; the base class is no longer public (B-15).
- **Class precedence.** `@attributes` joins `class`/`style`, whereas Razor keeps the later attribute.
  Helpers keep Dnet.Blazor's precedence where Razor differs:
  - `ClassBeforeAttributes`: accordion and tab group;
  - `ClassAfterAttributes`: radio input;
  - `WithOwnStyle`: the chip's colours, removed when unset instead of `style=""`.

  Per-row elements use `OnElement` where `@ref` cannot.
- **Generic components in apps.** An app's `.nwui` cannot use generic Dnet components with NetWasm.UI
  0.19 (B-14). Non-generic components work as tags (compatibility.md, "Using Dnet components from an app's
  `.nwui` templates").
- `AGENTS.md` describes the template convention for new components.

## 2026-12-06 (late night) — Phase 5, batch 2: Select, Autocomplete and the form validation page

Ported with unit tests, the sample's pages, browser tests and computed-style parity of pages and open panels:
`DnetSelect`/`DnetSelectPanel` (/Select, and the pickers of the Toast, FloatingPanel and contact-filter demos,
which no longer use native stand-ins) and `DnetAutocomplete`/`DnetAutocompletePanel` with typed
`CustomFilter`/`CustomSort` (/Autocomplete with the sample's 217 contacts, copied by the sync tool). /FormValidation
is ported too (all its controls exist now). `Select` and `Autocomplete` are `implemented-unverified`.

Runs:

- Unit tests: **156/156** (11 new).
- Browser tests (Chromium + WebKit smoke, Blazor sample at `127.0.0.1:5101`): **219/219** in 7 min 9 s — 48
  smoke, 92 page parity (23 pages × 4 themes), 40 overlay parity (10 open panels × 4 themes), 31 interaction
  tests (6 new: dependent and numeric selects, autocomplete ordering/shared value/clear/panel search/Tab,
  the FormValidation flow). The new interaction tests also pass in WebKit.
- Step-by-step comparisons with the running sample through Playwright, same observations: the autocomplete
  (suggestions and their order after typing, value, classes), /FormValidation (initial validation, typing,
  clearing, issue link focus, save, reset), dependent selects (cleared type and its required error).
- `dotnet build`: 0 warnings; styles unchanged (85 files with the new page stylesheets and sample data);
  lint 0 violations; `check-package.sh` ok (Minimal still 161.4 KiB Brotli). Showcase wasm 535.3 KiB Brotli.

Findings and decisions:

- Dnet.Blazor virtualizes the select and autocomplete lists; NetWasm.UI exposes no scroll position, so the
  port renders every option (B-13). Parity compares the rows both render.
- `ValueConverter`, `CustomFilter` and `CustomSort` take functions instead of expression trees (Dnet.Blazor
  reads them by reflection); text order is culture-free (B-01).
- The select's display follows values written from code (Dnet.Blazor refreshes it only with new items or a
  language change), consistent with 6.2.1's rule for the text inputs.
- Tab from one autocomplete to the next closes the first panel and opens the second, in both apps.
- In-page links of /FormValidation would reload the document without Blazor's router; the demo handles the
  plain click and focuses the field (the URL fragment is not updated).

## 2026-12-06 (night) — Phase 5, batch 1: the form family

Ported with unit tests, the /InputText page (three FormFieldTest forms, same markup as the sample), browser
tests and computed-style parity: `DnetFormField`, `DnetInputText`, `DnetInputTextArea`,
`DnetInputNumber<T>`, `DnetInputDate<T>`, `PropertyDisplay`, and the forms layer (ADR-0009): inputs bound to
NetWasm.UI `Field<T>` with Dnet.Blazor's modified/validation moments, `DnetValidators` (DataAnnotations
rules and messages), `DnetFieldValidation` (asynchronous checks with cancellation and stale answers
ignored, pending/faulted state). The profile editor in the dialog and floating panel demos now uses the
ported fields instead of native stand-ins. `Form` is `implemented-unverified`; /Forms and /FormValidation
come with Select, Autocomplete and DatePicker.

Runs:

- Unit tests: **145/145** (17 new).
- Browser tests (Chromium + WebKit smoke, Blazor sample at `127.0.0.1:5101`): **184/184** in 6 min 22 s,
  including /InputText parity in 4 themes with the form-field selectors, and the dialog and floating-panel
  overlays with the profile editor's fields compared too (no height exclusions left for them). The form and
  profile-editor interaction tests also pass in WebKit (6/6).
- `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings; styles unchanged (82 files); `check-package.sh`
  ok (Minimal unchanged at 161.4 KiB Brotli).
- Showcase wasm 359.3 → 487.0 KiB Brotli. Measured: 64.8 KiB of it is `System.Text.RegularExpressions`,
  pulled in by the sample's `[RegularExpression]` email rule (422.2 KiB with `EmailAddress` instead); the
  rest is the form components and the new page. Apps that do not use `DnetValidators.RegularExpression` do
  not pay for Regex.

Findings:

- Verified in the Blazor sample (/InputText): a text area without `MaxCharacters` renders `maxlength="0"`
  and cannot be typed in. Fixed deliberately (B-12).
- Found while testing: number and date inputs resolved the localizer when parsing, outside the component's
  build, which returned the Spanish fallback instead of the app's localizer. They now capture it while
  building; the culture-change test covers it.

## 2026-12-06 (evening) — Phase 4: overlays

Ported, each with unit tests, a showcase page that mirrors the Blazor sample (same ids), browser tests and
computed-style parity of both the page and the open overlay in four themes: `DnetOverlay` with
`IOverlayService`/`OverlayReference` (global and flexible connected placement), `IDialogService`/`DnetDialog`,
`IToastService`/`DnetToastStack`/`DnetToast`, `ITooltipService`/`DnetTooltipPanel`,
`IConnectedPanelService` and `IFloatingPanelService`. The six families are `implemented-unverified`
(Firefox and Linux pixel goldens pending, B-04/B-06).

Runs:

- Unit tests: **128/128**, eight consecutive runs green after serialising the test classes (see below).
- Browser tests (`DNET_NETWASM_SMOKE_BROWSERS=chromium,webkit`, Blazor sample at `127.0.0.1:5101`):
  **175/175** in 5 min 46 s:
  - 40 smoke tests (19 routes × 2 engines, plus deep link/reload and route round trips);
  - 76 page parity comparisons (19 pages × 4 themes);
  - **28 overlay parity comparisons** (dialog, toast stack, toast with actions, text tooltip, component
    tooltip, connected panel and floating panel, each open, × 4 themes);
  - 8 new overlay interaction tests and the 23 earlier component tests.

  The 8 overlay interaction tests also pass in WebKit (`DNET_NETWASM_BROWSER=webkit`, 8/8; the cycle gate
  always uses Chromium for its DevTools metrics).
- Phase 4 gate (`OverlayTests.One_hundred_open_close_cycles_leave_no_nodes_or_listeners_behind`, Chromium,
  forced GC through DevTools): after one warm-up cycle, 100 and then 200 open/close cycles leave the
  attached node count, the live node count and `JSEventListeners` unchanged for the dialog (296/343/34),
  connected panel (310/360/33), tooltip (286/333/45) and floating panel (292/363/34).
  `artifacts/e2e/overlay-cycles.txt`. Stacked overlays: a dialog over a toast stack gets the higher
  z-index and Escape closes only the dialog.
- `dotnet build DnetNetWasm.slnx -c Release`: 0 warnings. Styles: 82 vendored files (9 new page
  stylesheets) unchanged; lint 0 violations; contrast pass; bundle byte-identical. Generator check current.
  `tools/check-package.sh` ok: Minimal 161.4 KiB Brotli, under the 165 KiB budget (performance.md).

Decisions and findings:

- ADR-0004 accepted with what was built (container component instead of a body portal, CDK markup kept
  instead of `<dialog>`, no `[JSImport]` project); ADR-0008: focus trap and scroll block as custom elements
  in `dnet.mjs`, outside presses by rectangle hit-test.
- Found by the parity run and fixed: a connected pane was measured inside the 1 px bounding box before
  being placed, so a tooltip near the left edge went to the wrong side and wrapped. Dnet.Blazor's host
  has no class until after its first render, so the pane is measured at its natural size; the port now
  does the same, ignores 0×0 measurements and keeps the pane hidden until placed.
- Verified in the running Blazor sample: the toast progress bar's `@onanimationend` is rendered as a literal
  attribute and never runs; toasts close on their timer only. The port keeps that behaviour (B-10).
- Verified in the Blazor sample with WebKit: Tab from the dialog's last text field leaves the modal (WebKit
  skips buttons, and the trap only wraps at the end of its own list). Fixed deliberately in
  `<dnet-focus-trap>` (B-11).
- Unit tests: NetWasm.UI has one renderer per process and the overlay components run real timers; test
  classes now run serially (`AssemblyInfo.cs`) and timing assertions poll instead of sleeping a fixed
  80 ms. Before, 3 of 7 runs failed, with a timer of one test landing while another rendered.
- The overlay demos use `EditForm`/`DnetFormField`/`DnetInputText`/`DnetSelect` (Phase 5): the showcase uses
  native stand-ins with the same ids and texts, and the parity test skips the heights they drive.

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

Phase 3 remainder and Phase 4 — done in the later entries above. Phase 5 is in progress (forms, Select and
Autocomplete done; List, PickList, DoubleList, FloatingDoubleList and the pickers remain); phases 6–9 remain.
