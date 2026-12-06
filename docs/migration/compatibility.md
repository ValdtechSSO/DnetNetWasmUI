# Compatibility: Dnet.Blazor → Dnet.NetWasm

How the Blazor API maps to the NetWasm.UI port, what changed on purpose and what is limited. One section
per ported component; families not yet ported are listed in component-matrix.md.

## General mapping

| Dnet.Blazor | Dnet.NetWasm | Notes |
|---|---|---|
| `Dnet.Blazor.Components.<Family>` | `Dnet.NetWasm.Components.<Family>` | Same type names (`DnetButton`, `DnetBadge`, …) and enums. |
| `[Parameter] T X` | `Prop<T> X` (a value, a signal/computed, or `new(() => …)`) | Reactive: the component follows the parent's signals without rebuilding. Plain properties only where Blazor never re-reads them. |
| `@bind-Value` / `Value` + `ValueChanged` | `Signal<T>? Value` (controlled, `@bind-Value` in `.nwui`), `DefaultValue` (uncontrolled), `Action<T>? OnValueChange` | `OnValueChange` fires once per user change, never for programmatic writes. |
| `EventCallback` / `EventCallback<T>` | `Action` / `Action<T>` | Names unchanged (`OnClick`). |
| `RenderFragment ChildContent` / named fragments | `Slot? ChildContent` / `Slot? IconContent` | In `.nwui`: content between the tags and `<template slot="IconContent">`. |
| `AdditionalAttributes` (`CaptureUnmatchedValues`) | `Attributes` (`Content[]`), applied with `Splat` | Lowercase attributes and `@on…` handlers on a component tag. `class`/`style` are joined; each component keeps Dnet.Blazor's class order. |
| `AddDnetBlazor()` | `new Services().AddDnet()` passed to `BrowserApp.Start(root, services)` | Registers `DnetLocalizer` and `ISpinnerService`. |
| `IDnetLocalizer` (scoped) | `DnetLocalizer` (one per app) | `Culture` is a `DnetCulture` (not `CultureInfo`, see ADR-0003); `this[key]`, `Format`, `SetCulture`, `Changed` keep their meaning. |
| `DnetLocalizationObserver` + `StateHasChanged` | nothing | Text bound with `Text(() => localizer[...])` updates in place. |
| `_content/Dnet.Blazor/dnet-blazor-styles.css` | `_content/Dnet.NetWasm/assets/dnet-styles.css` (linked automatically) | Byte-identical content. |
| `_content/Dnet.Blazor/styles/theme/<name>.css` | `_content/Dnet.NetWasm.Themes/styles/theme/<name>.css` (package `Dnet.NetWasm.Themes`) | Activate with `data-dnet-theme` exactly as before. |

Every enum maps to its CSS class through an explicit switch (no reflection); an undefined value throws
`ArgumentOutOfRangeException` like Dnet.Blazor's `Enum.IsDefined` checks.

## DnetButton

- Same markup: `<button class="dnet-button dnet-button-size-* dnet-button-variant-* [dnet-button-initial-focus] [caller]">`
  with `.dnet-button-wrapper`, optional decorative `.dnet-button-icon` and `.dnet-button-focus-overlay`.
- A caller `type` attribute is ignored in favour of `ButtonType`, as in Dnet.Blazor.
- **Upstream behaviour kept:** `InitialFocus` only adds `dnet-button-initial-focus`. Its doc comment in
  Dnet.Blazor says the button "receives focus after it is rendered", but 6.2.1 has no code that moves
  focus (`_focusElement` is captured and never used). The port keeps the observable behaviour; fixing it
  is a DnetBlazor decision (blockers.md, B-05).

## DnetBadge

- `Content` is `Prop<object?>`, formatted with the selected `DnetCulture` as Dnet.Blazor's
  `Convert.ToString(Content, culture)` does (numbers without grouping, culture decimal separator).
  C# cannot convert a literal to `Prop<object?>` implicitly, so write `Content = new(5)`,
  `Content = new("NEW")` or `Content = new(() => count.Value)`; in `.nwui`, `Content="@count.Value"`.
- `aria-disabled` set by the component wins over a caller's, as in Dnet.Blazor.

## DnetSkeleton

- Same markup and attributes (`data-visible`, `data-animate`, `aria-hidden` standalone, `aria-busy` with
  content, `inert` + `aria-hidden` on `.dnet-skeleton-content`). `Width`/`Height` become the
  `--_width`/`--_height` custom properties after the caller's `style`; the separator is `;` without the
  extra space Dnet.Blazor writes (no effect on computed styles).
- Content stays mounted while `Visible` toggles; its state (typed text, counters) is preserved.

## DnetSpinner

- Driven by `ISpinnerService` (`Show`, `Hide`, `UpdateCounter`) with the same debounce and counter rules.
  The obsolete `UdateCounter` misspelling is not carried over.
- Dnet.Blazor renders nothing, or a mask and the spinner as siblings. A NetWasm.UI component has one root,
  so both live in `<div style="display: contents" data-dnet-host="spinner">`, which creates no box:
  positioning against the parent is unchanged.
- `Service` lets a caller pass a service explicitly; by default the app's registered one is injected.

## DnetSlideToggle

- No `EditContext` yet (forms are Phase 5): the value is a `Signal<bool>` (controlled) or
  `DefaultValue`, with `OnValueChange`. When the forms adapter lands, the field CSS classes
  (`modified`/`valid`/`invalid`) will be added like `DnetInputBase` does.
- Caller attributes go to the native `<input>` (id, name, aria-*, class, events). Dnet.Blazor also mirrors a
  caller `class`/`style` onto the visual host; NetWasm.UI cannot split a component's attributes, so use
  `HostClass`/`HostStyle` for that (ADR-0005).

## Localization

- Same catalog keys and texts (generated from the vendored `.resx`), same fallback (English → Spanish →
  key), same supported languages. 15 cultures carry their own formats; other `es-*`/`en-*` names use
  their language's formats and report `IsApproximation` (ADR-0003).
- `Culture` is `DnetCulture`. Code that passed `IDnetLocalizer.Culture` to `string.Format` uses
  `DnetLocalizer.Format` or `DnetCulture.FormatNumber`/`FormatDate` instead.

## Showcase differences (demo application, not the library)

- The shell is a simple header (navigation, language, theme) instead of the AdminLayout dashboard, which
  is Phase 6; the content area reuses the sample's `.dnet-desktop-content` styling.
- Dynamic status messages that the Blazor sample translates through regular-expression patterns
  (`SampleLocalizer.Message`) are shown in their source language in Spanish mode; static copy uses the
  same catalog and keys.
