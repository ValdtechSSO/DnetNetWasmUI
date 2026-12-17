# ADR-0027: DnetAngular's PickList look in every theme

- **Status:** accepted (2026-12-17). Replaces the scope of [ADR-0025](ADR-0025-modern-theme-pick-list.md), whose look it keeps.

## Context

ADR-0025 gave the PickList of the modern theme DnetAngular's look, from `styles/netwasm/modern-pick-list.css` in the themes
package, scoped to `[data-dnet-theme="modern"]`. The same look is now wanted in every theme, the default one included.

Two things stand in the way of only removing the scope:

- The default (light) theme is no theme file: an app without `Dnet.NetWasm.Themes` would not get the rules.
- The project's rule is the same computed styles as Dnet.Blazor, checked by `BlazorParityTests` on `/PickList`,
  `/PickList/controlled-rejection` and `/Localization` in four themes. With this look they differ by design.

## Decision

1. **A stylesheet of the port's own in the base package:** `_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css`, a
   `NwUiAsset` declared after `dnet-styles.css`, so `NwUi.Browser` links it right after the bundle and before the themes. It
   holds what this library draws differently from Dnet.Blazor in every theme; today, the PickList. `dnet-styles.css` and the
   theme files stay Dnet.Blazor's, byte for byte (ADR-0002). `modern-pick-list.css` is removed.
2. **Theme-neutral rules.** The selectors are `.dnet-pick-list …`, with no theme attribute, and every colour is a
   `--dnet-sys-*` token or the colour the theme gives the part:
   - the actions' icon and outline are the theme's outlined button's (ADR-0025 forced the accent colour, unreadable on dark
     glass); the filter's active tint is a tint of that colour;
   - the search field is outlined on the box's own background, and the footer's band is a tint of the text colour, so both
     read on glass and on dark surfaces;
   - the items' highlight reaches the box's edge through the box's own padding (`--_content-padding`), whatever the theme's is;
   - the high-contrast theme keeps a border on the page field and on the controls' pill.
3. **The PickList leaves the Blazor comparison.** `BlazorParityTests` skips `.dnet-pick-list` and what it holds; the rest of
   those pages is still compared. `PickListTests` checks the look in the seven themes instead (Chromium; light, dark glass and
   modern in WebKit): icon actions, outlined search, one-line toolbar and footer, pill controls, and every part inside the box.
4. **No opt-out switch.** An app that wants Dnet.Blazor's PickList does not link the file (`NetWasmUIInjectAssets=false` and
   its own links). Markup, classes, ARIA and the `--dnet-picklist-*` tokens are unchanged.

## Consequences

- The PickList no longer looks like Dnet.Blazor's in any theme. It is a deliberate difference, listed in compatibility.md.
- In the modern theme the actions' colour changes slightly, from the accent to the theme's outlined-button colour.
- Every app gets one more stylesheet request (2.3 KiB Brotli), whether it uses a PickList or not. With it the Minimal sample
  is 182.0 KiB, over its 180 KiB budget; the owner raised the budget to 185 KiB (performance.md, note 13).
- An app that writes its own links must add the file after `dnet-styles.css`; without it the PickList is Dnet.Blazor's.
- The modern theme's grid stays in the themes package (ADR-0024): it is one theme's look.
