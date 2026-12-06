# ADR-0006: Dnet's custom elements load from an entry script, as in Dnet.Blazor

- **Status:** accepted (2026-12-06)

## Context

Spoiler and PillTabs rely on two light-DOM custom elements written in plain JavaScript,
`<dnet-spoiler>` (measures the content, shows the toggle only when it overflows, makes off-screen
controls inert while collapsed, restores them) and `<dnet-pill-tabs-viewport>` (keeps the selection in
view, overflow fades, and a document-level handler for Arrow/Home/End that focuses and clicks the next
tab). They observe their own size and content with `ResizeObserver`/`MutationObserver` and do not
depend on the Blazor renderer. Blazor apps load them through `_content/Dnet.Blazor/dnet-blazor.js`.

Measured with NetWasm.Sdk 0.16: a library module declared as `NwUiAsset Module="…"` is only bundled
into the app when a `[JSImport]` references it, and `[JSImport]` needs a `net10.0-netwasm` library (it is
not available to the `netstandard2.1` component library). Re-implementing the elements in C# would need
per-descendant rects and mutation observation that the framework does not expose.

## Decision

- The two scripts are vendored unchanged (`styles.upstream.json`) and served as plain `NwUiAsset`s.
- `src/Dnet.NetWasm/assets/dnet.mjs` imports them; an app that uses Spoiler or PillTabs adds
  `<script type="module" src="/_content/Dnet.NetWasm/assets/dnet.mjs"></script>`, the counterpart of the
  `<script src="_content/Dnet.Blazor/dnet-blazor.js">` line Blazor apps already have.
- The components render the custom element tags with the same attributes; the elements write only
  attributes the components do not bind (`data-overflow`, `--_height`, `inert` on descendants), so the
  renderer and the scripts never fight over the same value. Keyboard events from the pill-tabs handler
  are native `click()`s, which NetWasm.UI's delegated listeners handle like any click.

## Consequences

- Without the script, Spoiler shows its full content and PillTabs works without keyboard arrows or
  overflow fades — the same degradation as a Blazor app without `dnet-blazor.js`.
- When a component needs a typed browser API (overlays, Phase 4), a `net10.0-netwasm`
  `Dnet.NetWasm.Browser` package with `[JSImport]` becomes necessary (ADR-0004).
