# Instructions for AI coding agents

This repository ports Dnet.Blazor to **NetWasm.UI** (signals, AOT WebAssembly). It is not Blazor: no
`ComponentBase`, `RenderFragment`, `EventCallback`, `IJSRuntime`, `StateHasChanged`, render tree or
reflection. NetWasm.UI docs: https://matengo.github.io/NetWasm.UI/llms-full.txt (pinned to 0.19.x).

Writing an app with the library rather than changing it? Read [docs/llms.txt](docs/llms.txt) and the guides in
[docs/guide](docs/guide/README.md); the rest of this file is for work on the library itself.

## Layout

- `src/Dnet.NetWasm`: components (`Components/<Family>`), services, localization, the vendored stylesheet (`assets`).
- `src/Dnet.NetWasm.Themes`: the themes. `src/Dnet.NetWasm.ImageEditor`: the editor's `[JSImport]` side and Photon (ADR-0014).
- `samples/Dnet.NetWasm.Showcase`: the Blazor sample's pages. `samples/Dnet.NetWasm.Minimal`: the size budget's consumer.
  `samples/Dnet.NetWasm.Examples`: the guides' code, built outside the repository by `tools/check-external-consumer.sh`.
  `samples/Dnet.NetWasm.TraceViewer`: an application built with the library (a viewer for .NET `.nettrace` files); its C# engine,
  `samples/TraceViewer.Engine`, runs in a worker, and `tools/Dnet.NetWasm.TraceSample` records its sample trace.
- `docs/migration`: matrix, status, compatibility, performance, blockers, ADRs. `docs/api`, `docs/guide/*` code blocks and
  `docs/llms*.txt` are generated: regenerate them, never edit them by hand.

## Before porting a component

1. In the DnetBlazor checkout run `node tools/component-info.mjs <Family>` and read its WARNINGS; read the
   `.razor`/`.cs`, the stylesheet, the sample page and its tests.
2. Check docs/migration/component-matrix.md and status.json: dependencies validated, nobody else on it.
3. Write the acceptance cases first (states, ARIA, keyboard, programmatic vs user changes, disposal).

## Rules

- Render the **same classes, attributes and ARIA** as the Razor markup: the stylesheets are vendored
  byte for byte (ADR-0002) and must not be edited here. `npm run check:upstream-css` enforces it.
- Components are a `.nwui` template plus a code-behind partial (ADR-0010). `X.nwui` holds the markup and
  opens with a `@*` comment naming the Dnet.Blazor component. `X.cs` declares `public sealed partial class X`
  with the API and XML docs, the fields, `partial void OnInit()` (localizer, signals, effects,
  `Use`/`Provide`, `OnCleanup`) and the helpers the template calls. There is no `Build()` override and no
  custom base class: share behaviour by composition (see `DnetInputCore<TValue>`). Template literals are
  strings, so pass enums, bools and numbers with `@`.
- `Build()` runs once. Parent-changeable parameters are `Prop<T>`. Read them in template expressions
  (`class="@…"`, `@(…)`, `@if`, `@foreach`) or, in C#, inside lambdas. Two-way state is `Signal<T>? Value` +
  `DefaultValue` + `Action<T>? ValueChanged`, raised once per user change and never for programmatic writes.
- Caller attributes go through `@attributes`, keeping Dnet.Blazor's class order and precedence with
  `DnetAttributes`: `CallerFirstSet`, `ClassBeforeAttributes`, `ClassAfterAttributes`, `WithOwnStyle`.
  Per-row elements use `OnElement`.
- Enums → class names with explicit `switch` (no `ToString()`, no `Enum.IsDefined`); undefined values throw.
- Control text: `DnetLocalization.Resolve()` while building, `localizer["Key"]` inside a lambda. New keys go
  to DnetBlazor's `.resx` first, then re-sync and run the localization generator.
- Timers and async callbacks write signals inside `Scheduler.Batch`; clean up in `OnCleanup`.
- `TreatWarningsAsErrors` is on. Do not suppress warnings without an ADR.
- No Blazor types, reflection, `dynamic` or expression compilation in `src`: `npm run check:forbidden-apis` enforces it.
  Third-party files are listed with their hashes in `third-party.json` (`npm run check:third-party`).

## Done means

Unit tests (`NwUi.Testing`) for markup, states, ARIA, events and programmatic changes; a showcase page
with the Blazor sample's ids; browser tests against the AOT publish; `BlazorParityTests` green for the
page in all themes; matrix (`status.json` → `build-matrix.mjs`) and progress.md updated; one commit per
component. A public API change regenerates `docs/api` (`dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release`); a
change to the guides' examples or to compatibility.md reruns `node tools/docs-snippets.mjs` and `node tools/build-llms.mjs`. The CI
workflow checks all of them. Never mark a family `verified` only because it compiles.
