# Instructions for AI coding agents

This repository ports Dnet.Blazor to **NetWasm.UI** (signals, AOT WebAssembly). It is not Blazor: no
`ComponentBase`, `RenderFragment`, `EventCallback`, `IJSRuntime`, `StateHasChanged`, render tree or
reflection. NetWasm.UI docs: https://matengo.github.io/NetWasm.UI/llms-full.txt (pinned to 0.19.x).

## Before porting a component

1. In the DnetBlazor checkout run `node tools/component-info.mjs <Family>` and read its WARNINGS; read the
   `.razor`/`.cs`, the stylesheet, the sample page and its tests.
2. Check docs/migration/component-matrix.md and status.json: dependencies validated, nobody else on it.
3. Write the acceptance cases first (states, ARIA, keyboard, programmatic vs user changes, disposal).

## Rules

- Render the **same classes, attributes and ARIA** as the Razor markup: the stylesheets are vendored
  byte for byte (ADR-0002) and must not be edited here. `npm run check:upstream-css` enforces it.
- `Build()` runs once. Parent-changeable parameters are `Prop<T>`; read them inside lambdas
  (`Class(() => …)`, `Attr(name, () => …)`, `Text(() => …)`, `When`, `Each`). Two-way state: `Signal<T>?
  Value` + `DefaultValue` + `Action<T>? OnValueChange` (once per user change, never for programmatic writes).
- Caller attributes: `DnetAttributes.OwnFirst`/`CallerFirst` (keep Dnet.Blazor's class order).
- Enums → class names with explicit `switch` (no `ToString()`, no `Enum.IsDefined`); undefined values throw.
- Control text: `DnetLocalization.Resolve()` while building, `localizer["Key"]` inside a lambda. New keys go
  to DnetBlazor's `.resx` first, then re-sync and run the localization generator.
- Timers and async callbacks write signals inside `Scheduler.Batch`; clean up in `OnCleanup`.
- `TreatWarningsAsErrors` is on. Do not suppress warnings without an ADR.

## Done means

Unit tests (`NwUi.Testing`) for markup, states, ARIA, events and programmatic changes; a showcase page
with the Blazor sample's ids; browser tests against the AOT publish; `BlazorParityTests` green for the
page in all themes; matrix (`status.json` → `build-matrix.mjs`) and progress.md updated; one commit per
component. Never mark a family `verified` only because it compiles.
