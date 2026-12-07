# ADR-0012: AdminLayout keeps its state through a storage element; sample styles keep Razor's scope weight

- **Status:** accepted (2026-12-07)

## Context

Dnet.Blazor's `DesktopLayout` and `DesktopMinifyMenu` keep the minified menu in `localStorage["DnetBlazor"]`
through `admindashboardinterop.get/set` (`dnet-admin-dashboard-interop.js`, called with `IJSRuntime`). The layout
reads it after its first render: the stored state applies when the minifier shows; otherwise the `IsMinified`
parameter is stored. Every toggle stores the new state.

The component library targets `netstandard2.1` and cannot declare `[JSImport]`. Library modules only reach the app
when a `[JSImport]` uses them (B-09). NetWasm.UI 0.19 has no storage API. ADR-0006 and ADR-0008 already load Dnet's
renderer-independent browser behaviour from `dnet.mjs` as light-DOM custom elements.

`MenuTree` also reads `getBoundingClientRect` (top-level entries) and the offset box (child entries) to place the
minified menu's flyout. `Element.GetRect()` gives the first; the framework does not expose `offsetParent`.

The Blazor sample's shell styles (`MainLayout.razor.css`, `HeaderPreferencePanel.razor.css`) are Razor-isolated, like
every page stylesheet the showcase vendors. Razor adds the component's scope attribute (`[b-xxxxxxxxxx]`) to each
selector, which raises the rule by one attribute's specificity. Without it, a library rule of the same or higher
weight wins where the sample's rule wins in Blazor. For example, `.dnet-button-wrapper > :is(svg, img)` is (0,1,1). It
gave the header panel's check mark 20px instead of the sample's `.header-preference-selected` 16px.

## Decision

1. **`<dnet-local-storage hidden data-key="DnetBlazor" data-value="…">`** in
   `Components/AdminLayout/dnet-admin-layout.js`, imported by `assets/dnet.mjs`.
   - `DesktopLayout` renders the element inside its grid. It is `hidden`, so it is not a grid item.
   - Once connected, the element reports the stored text with a bubbling `change` event. The event's target `value`
     is that text, or `""` when the key is absent. The layout's `@onchange` receives it through NetWasm.UI's
     ordinary event payload.
   - When the layout sets `data-value`, the element stores that text under `data-key`.
   - The renderer never writes `value`, and the element never writes attributes.
   - The JSON format is Dnet.Blazor's (`{"currentUser":null,"rights":null,"isMinified":false}`). It is read and
     written without a serializer.
   - The layout keeps the last stored text, which `DesktopMinifyMenu` toggles, where Dnet.Blazor reads the storage
     again after each render.
2. A child entry's flyout is placed by its offset from the parent entry's flyout. That is the entry's offset parent
   while the parent's flyout is `position: absolute`, which is how the minified menu shows it. A group left open
   inline when the menu is minified (Dnet.Blazor keeps it open) has a static flyout, so the offset parent is a
   further ancestor and the port's position can differ there.
3. The menu's links are `<a href>` elements routed through `Router.Navigate` on a plain click
   (`ListenerFlags.PreventDefaultPlainClick`). Their `active` class and `aria-current="page"` follow Blazor's `NavLink`:
   - case-insensitive;
   - the query and fragment are ignored;
   - `Match="All"` for the menu's own links and `Prefix` for the flyout's (where `/` matches every path).
4. `tools/sync-upstream-css.mjs` rewrites Razor-isolated sample stylesheets the way Razor does, with `:not([b-scope])`
   in place of the scope attribute. `:not([b-scope])` matches every element and weighs one attribute. It goes:
   - before `::deep`, which is removed;
   - otherwise at the end of the selector's last compound, before its pseudo-element.

   The rewrite enters `@media`, `@supports`, `@container` and `@layer`, and leaves `@keyframes` and comments as
   they are. The inline `<style>` blocks of Badge, Slider and FloatingPanel are not scoped in Blazor and stay as they
   are, except that `@@` (Razor's escaped `@`) becomes `@`.

## Consequences

- **`dnet.mjs` is required** for the minified state to persist. Without it, the layout follows `IsMinified` and
  stores nothing, as a Blazor app without `dnet-blazor.js` would fail to.
- One extra hidden element inside `.dnet-grid-container`. No AdminLayout rule selects by child position.
- Storage errors (private mode, quota) are ignored. The layout keeps its in-memory state.
- **Sample page rules cascade as in Blazor.** Library stylesheets stay byte-identical (ADR-0002). Only the demo's
  vendored copies change, and `styles.upstream.json` records them as rewritten.
- The `@@media` fix applies the Badge and Slider pages' narrow-screen rules, which the earlier copies dropped.
- **Verified by:**
  - `AdminLayoutTests` (unit and browser);
  - `HeaderPreferencesTests` (ported from Dnet.Blazor);
  - the shell parity test in five states × four themes;
  - the full parity suite after the scope rewrite.
