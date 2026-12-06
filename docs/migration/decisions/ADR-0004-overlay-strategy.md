# ADR-0004: Overlay strategy (validated by the Phase 1 spike, implementation pending Phase 4)

- **Status:** proposed — spike passed, components not ported yet

## Context

Dnet.Blazor renders dialogs, tooltips, toasts and connected panels into a global host
(`DnetOverlayHost` in `MainLayout`) and positions them with `dnet-overlay.js` /
`dnet-connected-panel.js`. Themes do not cross that portal on their own (`OverlayConfig.ThemeScope`).

## Evidence (spike, Chromium, Release AOT)

- `Html.Portal("body", …)` inside a `When` branch renders the panel at the end of `<body>` in a
  `data-nwui-portal` wrapper and removes it with the branch; context, listeners and cleanup stay with
  the owning component.
- `OnDocument("pointerdown", …, within: panel)` closes on outside clicks; `OnDocument("keydown")` closes
  on Escape and `Element.Focus()` restores focus to the trigger; `FocusFirst()` in `OnMount` moves focus in.
- `Element.GetRect()` returns the trigger rect for connected positioning (123×45 measured exactly).

## Proposed decision

- One overlay service per app (`Services`), owning a stack of layers with ids, `BaseZindex`, close
  policy and a single set of document listeners, rendered through `Portal`.
- Measure with the framework's `GetRect`/`Viewport`/`OnResize`; add a small `[JSImport]` module in a
  `net10.0-netwasm` `Dnet.NetWasm.Browser` project only for what the framework lacks (scroll ancestors,
  scroll lock), and keep it out of apps that do not open overlays.
- Modal dialogs on `<dialog>.showModal()` (native focus trap and top layer) where the Dnet look allows;
  tooltips never take focus; toasts in a live region.
- Theme scope: the service writes the effective `data-dnet-theme` of the origin on the portal wrapper.

To be confirmed with the Phase 4 gate (nested overlays, 100 open/close cycles, keyboard and ARIA).
