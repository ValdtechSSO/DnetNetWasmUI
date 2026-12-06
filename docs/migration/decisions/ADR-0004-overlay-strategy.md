# ADR-0004: Overlay strategy

- **Status:** accepted (2026-12-06). Proposed after the Phase 1 spike; amended here with what Phase 4 built
  and measured. The changes from the proposal are listed under "Changes from the proposal".

## Context

Dnet.Blazor renders dialogs, tooltips, toasts and connected and floating panels into one global container,
`<DnetOverlay BaseZindex="1100">` in `MainLayout`. The markup is CDK-style: a `.cdk-overlay-container`
with backdrops, `#cdk-overlay-host-{id}` hosts and `#cdk-overlay-pane-{id}` panes. Panes are positioned
either globally (flex alignment on the host) or flexibly next to an origin element
(`DnetOverlayPane.GetFlexibleStyles`). The vendored stylesheets (ADR-0002) style exactly that markup.

## Evidence

- Phase 1 spike (Chromium, Release AOT). `Html.Portal` renders and removes content with its branch. It also
  showed that `OnDocument(…, within:)`, `Element.Focus()` and `GetRect()` give outside clicks, focus return
  and exact measurements.
- Phase 4, same toolchain. The port renders the same container, host and pane markup and styles as the
  running Dnet.Blazor sample:
  - Textual comparison of `outerHTML` for a dialog and a toast stack.
  - Computed-style parity of 7 overlay scenarios in 4 themes (`BlazorParityTests.Overlays_compute_the_same_styles_as_Dnet_Blazor`).

## Decision

- **Overlay container.** `DnetOverlay` is a component the app places once, like Dnet.Blazor's
  `<DnetOverlay>`, with `BaseZindex`. `IOverlayService` holds the entries; `AddDnet()` registers it with
  the dialog, toast, tooltip, connected-panel and floating-panel services.
- **Markup and z-index.** Same container, backdrop, host and pane markup, class names, ARIA attributes,
  inline style strings and z-index scheme as Dnet.Blazor: backdrop at base + n, host +1, pane +2.
- **Content.** Content is a factory `Func<OverlayReference, Content>` instead of a component `Type` plus a
  parameter dictionary, because NetWasm has no reflection. Components inside the content get the reference
  from `DnetOverlay.CurrentReference`, which replaces Blazor's cascading `OverlayReferenceId`.
- **Placement.**
  - Global placement uses the same host/pane style builders.
  - Connected placement ports `GetFlexibleStyles` and `SetBoundingBoxStyles` as pure functions
    (`ConnectedLayout`), unit-tested against fixed rectangles.
  - Measurements use the framework's `GetRect`, with `OnResize` on the pane and the window. There is no
    `[JSImport]` module.
- **Measurement order.** Faithful to Dnet.Blazor, the connected host has no class until the pane has been
  measured once. The pane's first measurement is therefore its natural size against the container, not
  squeezed into the 1 px bounding box.
  - Two safeguards on top of that: a 0×0 measurement (row not laid out yet) is ignored, and the pane stays
    `visibility:hidden` until it is placed.
  - Without this, a tooltip near the left edge was placed on the wrong side and wrapped. The Phase 4
    parity run found it.
- **Device switch.** Below 1024 px, panels open centred with a dark backdrop, as in Dnet.Blazor
  (`ApplyDeviceStrategy`).
- **Focus trap, scroll block and outside pointer.** These follow ADR-0008.

## Changes from the proposal

- **No `Portal` to `<body>`.** A container component placed in the layout reproduces Dnet.Blazor's DOM
  position and keeps the global theme cascade. `ThemeScope` is honoured with `data-dnet-theme` on the host,
  as in Dnet.Blazor.
- **No native `<dialog>.showModal()`.** The top layer and the `::backdrop` would change stacking and the
  vendored CSS, which styles `.cdk-overlay-*`. Focus trapping is done by `<dnet-focus-trap>` instead (ADR-0008).
- **No `Dnet.NetWasm.Browser` `[JSImport]` project.** The two behaviours the framework lacks (Tab
  trapping with focus restore, and the scroll lock) are renderer-independent custom elements loaded by
  `dnet.mjs` (ADR-0006, ADR-0008).

## Gate (Phase 4)

| Check | Result |
|---|---|
| Keyboard and ARIA | Tab and Shift+Tab stay in a dialog, Escape closes and focus returns to the opener, tooltips never take focus and set `aria-describedby`, toasts sit in polite and assertive live regions. |
| Stacked overlays | A dialog opened over a toast stack gets the higher z-index, and Escape closes only the dialog. |
| 100 open/close cycles × dialog, connected panel, tooltip and floating panel | Attached nodes, live nodes after GC and `JSEventListeners` are identical after the warm-up cycle and after 100 and 200 cycles (`artifacts/e2e/overlay-cycles.txt`). |
